"""Scroll only the disposable Favorites picker to an exact closed fixture row."""
import re
import sys
import xml.etree.ElementTree as ET

PACKAGE = "dev.aivexus.adskill.beta"
# Database inserted once, in this ascending ID order. Picker orders newest first.
ROWS = ("Selected fixture", "Unchecked fixture", "Manual fixture", "Ineligible fixture",
        "Dotted fixture", "Whole fixture", "Origin fixture", "Split pair fixture",
        "Generic fixture", "Generic unchecked fixture", "Generic legacy fixture")

def coords(xml, title):
    if title not in ROWS:
        return None
    nodes=list(ET.fromstring(xml).iter("node"))
    owned=[n for n in nodes if n.get("package")==PACKAGE]
    if not any(n.get("text")=="Bookmarks" for n in owned):
        return None
    if not any(n.get("content-desc")=="Search by name or address" for n in owned):
        return None
    lists=[n for n in owned if n.get("class")=="android.widget.ListView" and n.get("scrollable")=="true"]
    if len(lists)!=1:
        return None
    view=lists[0]
    visible=[ROWS.index(n.get("text")) for n in view.iter("node") if n.get("text") in ROWS]
    # Do not infer a row outside observed fixture ordering from arbitrary pages.
    if not visible or visible!=sorted(set(visible),reverse=True):
        return None
    index=ROWS.index(title)
    if index<min(visible): direction=1
    elif index>max(visible): direction=-1
    else: return None
    bounds=re.fullmatch(r"\[(\d+),(\d+)\]\[(\d+),(\d+)\]",view.get("bounds",""))
    if not bounds:
        return None
    x1,y1,x2,y2=map(int,bounds.groups())
    if x2-x1<100 or y2-y1<200:
        return None
    x=(x1+x2)//2
    low=y1+(y2-y1)//5
    high=y2-(y2-y1)//5
    return (x,high,x,low) if direction==1 else (x,low,x,high)

if __name__=="__main__":
    try:
        result=coords(open(sys.argv[1],encoding="utf-8").read(),sys.argv[2])
    except (OSError,ValueError,ET.ParseError,IndexError):
        result=None
    if result is None: sys.exit(1)
    print(*result)
