"""Closed synthetic fixture only: confirm exact page/viewport and OCR a visible link."""
import csv, re, sys, xml.etree.ElementTree as ET
from pathlib import Path
BASE = "https://manhuaplus.com"
URLS = {
    "Read chapter 541": BASE+"/manga/dotted-reading-fixture/chapter-540.6/",
    "Read chapter 541.6": BASE+"/manga/dotted-reading-fixture/chapter-541/",
    "Continue to chapter 542": BASE+"/manga/dotted-reading-fixture/chapter-541.6/",
    "Query chapter": BASE+"/manga/dotted-reading-fixture/chapter-542/",
    "Redirecting chapter": BASE+"/manga/dotted-reading-fixture/chapter-542/",
    "Unchecked next chapter": BASE+"/manga/unchecked-reading-series/chapter-1/",
    "Jump whole to chapter 542": BASE+"/manga/whole-reading-fixture/chapter-540/",
    "Open anchored chapter 540": BASE+"/",
    "Open split anchor chapter": BASE+"/",
    "Next split whole chapter": BASE+"/manga/split-anchor-fixture/chapter-540.6/",
    "Read split chapter part": BASE+"/manga/split-anchor-fixture/chapter-541/",
    "Finish split chapter": BASE+"/manga/split-anchor-fixture/chapter-541.6/",
    "Read next split part": BASE+"/manga/synthetic-split-pair/chapter-542-1/",
    "Read next split chapter": BASE+"/manga/synthetic-split-pair/chapter-542-6/",
    "Read generic next": BASE+"/catalogo/collezione-estate/",
    "Read generic query": BASE+"/news/public-story/",
    "Read generic redirect": BASE+"/news/public-story/",
    "Submit generic form": BASE+"/news/public-story/",
    "Read unchecked generic next": BASE+"/catalogo/unchecked-start/",
    "Read legacy next": BASE+"/read/legacy-point/",
    "Next anchored chapter": BASE+"/manga/anchored-reading-fixture/chapter-540/",
    "Query anchored chapter": BASE+"/manga/anchored-reading-fixture/chapter-542/",
    "Redirect anchored chapter": BASE+"/manga/anchored-reading-fixture/chapter-542/",
    "Other anchored title": BASE+"/manga/anchored-reading-fixture/chapter-542/",
    "Next other anchored chapter": BASE+"/manga/different-anchor-fixture/chapter-542/",
}
PACKAGE = "dev.aivexus.adskill.beta"
class MissingTarget(AssertionError): pass
class AmbiguousTarget(AssertionError): pass
def viewport(file,label):
    url=URLS[label]
    root = ET.parse(file).getroot()
    nodes = list(root.iter("node"))
    parents = {child: parent for parent in root.iter() for child in parent}
    assert any(n.get("package")==PACKAGE and n.get("content-desc")=="Search or enter an address"
               and n.get("text")==url for n in nodes), "Not exact allowlisted synthetic source URL; refusing capture/click"
    views = [n for n in nodes if n.get("package")==PACKAGE and n.get("class","").endswith("WebView")]
    # The observed Classic AX tree contains an outer native WebView and
    # a nested virtual document WebView with identical measured bounds.
    # Require exactly one outermost native WebView, all nested within it.
    viewset=set(views)
    def nested(n):
        while n in parents:
            n=parents[n]
            if n in viewset: return True
        return False
    outer=[n for n in views if not nested(n)]
    assert len(outer)==1, "Expected unique outermost native WebView"
    def rect(n): return tuple(map(int,re.findall(r'\d+',n.get("bounds",""))))
    bounds=rect(outer[0])
    assert len(bounds)==4 and bounds[2]-bounds[0]>100 and bounds[3]-bounds[1]>100
    assert all(rect(n)==bounds for n in views), "Unexpected nested WebView viewport mismatch"
    return bounds
def target(tsv, label, bounds):
    words=label.casefold().split()
    assert label in URLS
    groups={}
    with open(tsv,encoding="utf-8") as reader:
        for row in csv.DictReader(reader,delimiter="\t"):
            if row.get("level")!="5" or not row.get("text","").strip(): continue
            try:
                if float(row["conf"])<40: continue
                left,top,w,h=map(int,(row["left"],row["top"],row["width"],row["height"]))
            except (ValueError, KeyError): continue
            key=tuple(row[x] for x in ("block_num","par_num","line_num"))
            groups.setdefault(key,[]).append((row["text"].casefold().strip(".,:;"),left,top,left+w,top+h))
    matches=[]
    for group in groups.values():
        for i in range(len(group)-len(words)+1):
            segment=group[i:i+len(words)]
            if [x[0] for x in segment]!=words: continue
            l,t,r,b=min(x[1] for x in segment),min(x[2] for x in segment),max(x[3] for x in segment),max(x[4] for x in segment)
            if bounds[0]<=l<r<=bounds[2] and bounds[1]<=t<b<=bounds[3] and r-l<bounds[2]-bounds[0]:
                matches.append((l,t,r,b))
    if not matches:
        raise MissingTarget(f"Expected unique painted {label!r} in verified WebView, got {matches}")
    if len(matches)!=1:
        raise AmbiguousTarget(f"Expected unique painted {label!r} in verified WebView, got {matches}")
    l,t,r,b=matches[0]
    print((l+r)//2,(t+b)//2)
if __name__=="__main__":
    if sys.argv[1]=="bounds": print(*viewport(sys.argv[2],sys.argv[3]))
    else:
        try: target(sys.argv[3],sys.argv[4],viewport(sys.argv[2],sys.argv[4]))
        except MissingTarget as error:
            print(error,file=sys.stderr)
            sys.exit(3)
        except AmbiguousTarget as error:
            print(error,file=sys.stderr)
            sys.exit(4)
