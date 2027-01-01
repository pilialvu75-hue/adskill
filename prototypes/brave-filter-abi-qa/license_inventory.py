"""Review-only file receipts for the exact Cargo dependency graph.
No binary distribution, no license inference from filenames; record declaration
and actual packaged notice/license texts, flag missing material."""
import hashlib,json,pathlib,re,sys

metadata=pathlib.Path(sys.argv[1])
output=pathlib.Path(sys.argv[2])
output.mkdir(parents=True,exist_ok=True)
evidence=output/"license-evidence"
evidence.mkdir(exist_ok=True)
data=json.loads(metadata.read_text(encoding="utf-8"))
packages=data["packages"]
assert len(packages)<=100
assert len({(p["name"],p["version"],p["source"]) for p in packages})==len(packages)
name_pattern=re.compile(r"^(?:LICENSE|LICENCE|COPYING|COPYRIGHT|NOTICE|UNLICENSE)(?:[-_.].*)?$",re.I)
receipts=[]
for p in sorted(packages,key=lambda x:(x["name"],x["version"])):
    if p["source"] is None:
        assert p["name"]=="aivexus-brave-filter-prototype"
        continue
    root=pathlib.Path(p["manifest_path"]).resolve().parent
    found=set()
    for path in root.rglob("*"):
        rel=path.relative_to(root)
        if len(rel.parts)>3 or not path.is_file():continue
        if name_pattern.fullmatch(path.name) or (rel.parts[0].lower()=="licenses"):
            try: path.resolve().relative_to(root)
            except ValueError: continue
            found.add(rel.as_posix())
    declared_file=p.get("license_file")
    if declared_file:
        path=(root/declared_file).resolve()
        try:
            rel=path.relative_to(root)
            if path.is_file():found.add(rel.as_posix())
        except ValueError:pass
    if len(found)>128:raise ValueError("unexpected license file count")
    reviewed=[]
    for rel in sorted(found):
        path=(root/rel).resolve()
        size=path.stat().st_size
        if size>1024*1024:continue
        text=path.read_bytes()
        dest=evidence/(p["name"]+"-"+p["version"])/rel
        dest.parent.mkdir(parents=True,exist_ok=True)
        dest.write_bytes(text)
        reviewed.append({"file":rel,"bytes":size,"sha256":hashlib.sha256(text).hexdigest()})
    vcs={}
    vcs_file=root/".cargo_vcs_info.json"
    if vcs_file.is_file() and vcs_file.stat().st_size<=4096:
        raw=json.loads(vcs_file.read_text(encoding="utf-8"))
        sha=raw.get("git",{}).get("sha1","")
        if re.fullmatch(r"[a-f0-9]{40}",sha):
            vcs={"commit":sha,"path_in_vcs":raw.get("path_in_vcs",""),"dirty":raw.get("git",{}).get("dirty",False)}
    receipt={"name":p["name"],"version":p["version"],"source":p["source"],"repository":p.get("repository"),"vcs":vcs,
             "declared":p["license"],"declared_file":declared_file,"files":reviewed}
    receipts.append(receipt)
    print("LICENSE_RECEIPT",json.dumps(receipt,separators=(",",":")))
missing=[r["name"]+"@"+r["version"] for r in receipts if not r["files"] or not (r["declared"] or r["declared_file"])]
print("LICENSE_FILE_COVERAGE",len(receipts)-len(missing),"of",len(receipts))
print("LICENSE_REVIEW_GAPS",json.dumps(missing))
(output/"license-inventory.json").write_text(json.dumps({"packages":receipts,"review_gaps":missing},indent=2)+"\n",encoding="utf-8")
# The retained upstream MPL file must match the verified exact Git checkout.
brave=next(r for r in receipts if r["name"]=="adblock")
assert brave["version"]=="0.14.0" and brave["declared"]=="MPL-2.0"
assert brave["source"].endswith("#e164df59a751c48e598aad5dd55f31dc5235c144")
reference=pathlib.Path(sys.argv[3]).read_bytes()
assert any(x["sha256"]==hashlib.sha256(reference).hexdigest() for x in brave["files"])
assert len(receipts)==61
print("PASS: exact upstream MPL text and 61 dependency source receipts; review gaps reported separately, no distribution.")
