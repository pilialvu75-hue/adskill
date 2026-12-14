"""Fail-closed checks for the one approved ADS Kill 0.1.19-beta1 promotion."""
import hashlib
import json
from pathlib import Path
import shutil
import sys
import zipfile

REPO = "pilialvu75-hue/adskill"
SHA = "e56130ad24b1a5c959cb176827b9e435840eaa6f"
RUN = 49377455908
VERSION = "0.1.19-beta1"
CODE = 21
ARTIFACT = "adskill-signed-ota-beta"
ARTIFACT_ID = 16802632296
ARTIFACT_SIZE = 90473
ARTIFACT_DIGEST = "sha256:e4f07730378490ff7002754e7499e740eee78ae4bc7c2a3cf4896586af63cb8b"
APK_SHA256 = "cfc69e8f296f1f6ae8f5130f26493bb407ad4a54978dbbb127bed04a311bcda5"
APK_SIZE = 181956
CERT = "9829fc7063c41fd108a2c908e40e783c4675cff91141cfd0cc80f81a7b43759b"
PACKAGE = "dev.aivexus.adskill.beta"
APK = f"AdsKill-Android-Beta-v{VERSION}-signed.apk"
RECEIPT = "ads-kill-ota-receipt.json"
TAG = f"adskill-android-beta-v{VERSION}"
WORKFLOW = ".github/workflows/ads-kill-beta-ota.yml"


def unique(pairs):
    out = {}
    for key, value in pairs:
        if key in out:
            raise ValueError("Duplicate approval field")
        out[key] = value
    return out


def load(path):
    return json.loads(Path(path).read_text(encoding="utf-8"), object_pairs_hook=unique)


def marker(data):
    expected = {"schema": 1, "version": VERSION, "versionCode": CODE,
                "publish": True, "sourceSha": SHA, "sourceRunId": RUN,
                "artifactId": ARTIFACT_ID, "artifactDigest": ARTIFACT_DIGEST,
                "tag": TAG, "package": PACKAGE,
                "apkSha256": APK_SHA256, "apkSize": APK_SIZE, "certificateSha256": CERT}
    if type(data) is not dict or set(expected) != set(data) or any(type(data[k]) is not type(v) or data[k] != v
                                         for k, v in expected.items()):
        raise ValueError("Approval does not match the one permitted promotion")


def source(data):
    expected = {"id": RUN,
                "name": "ADS Kill - signed Android beta", "path": WORKFLOW,
                "head_sha": SHA, "head_branch": "main",
                "status": "completed", "conclusion": "success",
                "event": "push", "workflow_id": 445790210}
    if any(data.get(k) != v for k, v in expected.items()):
        raise ValueError("Signing run is not the expected successful main run")
    if any(data.get(k, {}).get("full_name") != REPO for k in ("repository", "head_repository")):
        raise ValueError("Signing run did not originate from the expected repository")


def select_artifact(data):
    entries = [item for item in data["artifacts"] if item.get("name") == ARTIFACT]
    if len(entries) != 1 or data.get("total_count") != 1:
        raise ValueError("Expected exactly one signed artifact")
    item = entries[0]
    run = item.get("workflow_run") or {}
    expected = (ARTIFACT_ID, ARTIFACT_SIZE, ARTIFACT_DIGEST, RUN, SHA)
    actual = (item.get("id"), item.get("size_in_bytes"), item.get("digest"), run.get("id"), run.get("head_sha"))
    if item.get("expired") is not False or actual != expected or run.get("head_branch") != "main":
        raise ValueError("Artifact metadata does not attest the exact signing run")
    return item


def extract_checked(zip_path, metadata, out):
    with Path(zip_path).open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
    if "sha256:" + digest != metadata["digest"] or Path(zip_path).stat().st_size != metadata["size_in_bytes"]:
        raise ValueError("Signed Actions ZIP bytes do not match GitHub metadata")
    with zipfile.ZipFile(zip_path) as archive:
        files = archive.infolist()
        limits = {APK: 50_000_000, RECEIPT: 4096}
        if sorted(info.filename for info in files) != sorted(limits):
            raise ValueError("Unexpected filenames in signed archive")
        out = Path(out)
        out.mkdir()
        for item in files:
            if not 1 <= item.file_size <= limits[item.filename]:
                raise ValueError("Invalid signed archive file size")
            # No archive-provided path is ever extracted by ZipFile.extract().
            with archive.open(item) as src, (out / item.filename).open("xb") as dst:
                shutil.copyfileobj(src, dst)


def reject_existing(pages):
    if any(item.get("tag_name") == TAG for page in pages for item in page):
        raise ValueError("Target release already exists (including drafts); no replacement")


def release_assets(data, draft, apk, receipt):
    releases = [item for page in data for item in page] if isinstance(data, list) else [data]
    matches = [item for item in releases if item.get("tag_name") == TAG]
    if len(matches) != 1:
        raise ValueError("Expected exactly one target release")
    rel = matches[0]
    if rel.get("draft") is not draft or rel.get("prerelease") is not True or rel.get("target_commitish") != SHA:
        raise ValueError("Release status or source target mismatch")
    files = {APK: Path(apk), RECEIPT: Path(receipt)}
    assets = rel.get("assets", [])
    if sorted(x.get("name", "") for x in assets) != sorted(files):
        raise ValueError("Wrong published asset names")
    for item in assets:
        path = files[item["name"]]
        with path.open("rb") as stream:
            digest = "sha256:" + hashlib.file_digest(stream, "sha256").hexdigest()
        if (item.get("state") != "uploaded" or item.get("size") != path.stat().st_size
                or item.get("digest") != digest):
            raise ValueError("GitHub release asset metadata does not match verified bytes")


def main():
    task, *args = sys.argv[1:]
    if task == "marker":
        marker(load(args[0]))
    elif task == "source":
        source(load(args[0]))
        print(select_artifact(load(args[1]))["id"])
    elif task == "extract":
        extract_checked(args[0], select_artifact(load(args[1])), args[2])
        apk = Path(args[2], APK)
        if apk.stat().st_size != APK_SIZE or hashlib.sha256(apk.read_bytes()).hexdigest() != APK_SHA256:
            raise ValueError("APK does not match the independently pinned candidate")
        expected = {"package_id": PACKAGE, "version_code": CODE, "certificate_sha256": CERT,
                    "apk_size_bytes": APK_SIZE, "apk_sha256": APK_SHA256}
        if load(Path(args[2], RECEIPT)) != expected:
            raise ValueError("Signed release receipt does not match the pinned candidate")
    elif task in {"draft-assets", "public-assets"}:
        release_assets(load(args[0]), task == "draft-assets", args[1], args[2])
    elif task == "absent":
        reject_existing(load(args[0]))
    else:
        raise ValueError("Unknown one-shot promotion task")


if __name__ == "__main__":
    main()
