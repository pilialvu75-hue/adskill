"""Fail-closed checks for the one approved ADS Kill 0.1.17-beta1 promotion."""
import hashlib
import json
from pathlib import Path
import shutil
import sys
import zipfile

REPO = "pilialvu75-hue/adskill"
SHA = "36edc47953c8f6ff68d9da9e7a504c35f403dd62"
RUN = 48168416541
VERSION = "0.1.17-beta1"
CODE = 19
ARTIFACT = "adskill-signed-ota-beta"
ARTIFACT_ID = 16222185515
ARTIFACT_SIZE = 82910
ARTIFACT_DIGEST = "sha256:18a5a3c7e6123eecb92234e696251d8b2ab69fd6ca9f0700107f9dee5f68e6dd"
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
                "publish": True, "sourceSha": SHA, "sourceRunId": RUN}
    if type(data) is not dict or set(expected) != set(data) or any(type(data[k]) is not type(v) or data[k] != v
                                         for k, v in expected.items()):
        raise ValueError("Approval does not match the one permitted promotion")


def source(data):
    expected = {"id": RUN, "name": "ADS Kill - signed Android beta", "path": WORKFLOW,
                "head_sha": SHA, "head_branch": "main", "status": "completed",
                "conclusion": "success", "event": "push", "workflow_id": 445790210}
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
    if (item.get("expired") is not False
            or item.get("id") != ARTIFACT_ID or item.get("size_in_bytes") != ARTIFACT_SIZE
            or item.get("digest") != ARTIFACT_DIGEST
            or run.get("id") != RUN or run.get("head_sha") != SHA or run.get("head_branch") != "main"):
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


def main():
    task, *args = sys.argv[1:]
    if task == "marker":
        marker(load(args[0]))
    elif task == "source":
        source(load(args[0]))
        print(select_artifact(load(args[1]))["id"])
    elif task == "extract":
        extract_checked(args[0], select_artifact(load(args[1])), args[2])
    elif task == "absent":
        reject_existing(load(args[0]))
    else:
        raise ValueError("Unknown one-shot promotion task")


if __name__ == "__main__":
    main()
