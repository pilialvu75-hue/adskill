"""Shared release policy for the independent, permanently signed beta channel."""
import hashlib
import json
from pathlib import Path
import re
import sys
from verify_apk import fingerprint

PACKAGE = "dev.aivexus.adskill.beta"
TAG = "adskill-android-beta-v"
RECEIPT = "ads-kill-ota-receipt.json"
VERSION = re.compile(r"(\d{1,3})\.(\d{1,3})\.(\d{1,3})-beta([1-9]\d{0,2})")


def version(value):
    match = VERSION.fullmatch(value)
    if not match:
        raise ValueError("Invalid Android beta version")
    return tuple(map(int, match.groups()))


def app_build(gradle):
    source = Path(gradle).read_text()
    name = re.findall(r"^\s*versionName '([^']+)'\s*$", source, re.M)
    code = re.findall(r"^\s*versionCode (\d+)\s*$", source, re.M)
    if len(name) != 1 or len(code) != 1 or not 1 <= int(code[0]) <= 2100000000:
        raise ValueError("Expected explicit application version fields")
    version(name[0])
    return name[0], int(code[0])


def _unique_request_object(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError("Duplicate signing request field")
        result[key] = value
    return result


def validate_sign_request(request_path, gradle):
    request = json.loads(Path(request_path).read_text(encoding="utf-8"),
                         object_pairs_hook=_unique_request_object)
    if type(request) is not dict or set(request) != {"schema", "version", "versionCode", "publish"}:
        raise ValueError("Signing request must contain only schema, version, versionCode and publish")
    if type(request["schema"]) is not int or request["schema"] != 1:
        raise ValueError("Unsupported signing request schema")
    if request["publish"] is not False:
        raise ValueError("Push requests must explicitly set publish to false")
    if type(request["version"]) is not str or type(request["versionCode"]) is not int:
        raise ValueError("Signing request version fields have invalid types")
    expected = app_build(gradle)
    if (request["version"], request["versionCode"]) != expected:
        raise ValueError("Signing request does not match the Gradle version and code")
    return expected


def previous_release(pages, current):
    current_order = version(current)
    seen = []
    for page in pages:
        for item in page:
            tag = item.get("tag_name", "")
            if not tag.startswith(TAG) or item.get("draft"):
                continue
            order = version(tag[len(TAG):])
            if order >= current_order:
                raise ValueError("Published beta version is already present or newer")
            names = {asset["name"] for asset in item.get("assets", [])}
            if RECEIPT not in names:
                raise ValueError("Previous beta has no trusted signing receipt")
            seen.append((order, tag))
    return max(seen)[1] if seen else ""


def validate_artifact(receipt, filename, code, cert, prior=None):
    if receipt.get("package_id") != PACKAGE or receipt.get("version_code") != code:
        raise ValueError("Wrong beta package or version code")
    if fingerprint(receipt["certificate_sha256"]) != fingerprint(cert):
        raise ValueError("Unexpected beta certificate")
    if prior is not None:
        if prior.get("package_id") != PACKAGE or type(prior.get("version_code")) is not int:
            raise ValueError("Invalid previous beta receipt")
        if fingerprint(prior["certificate_sha256"]) != fingerprint(cert):
            raise ValueError("Beta certificate rotation not supported")
        if not 0 < prior["version_code"] < code:
            raise ValueError("Beta version code must increase")
    path = Path(filename)
    with path.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
    if digest != receipt.get("apk_sha256") or path.stat().st_size != receipt.get("apk_size_bytes"):
        raise ValueError("Beta APK differs from the verified bytes")


def load(path):
    return json.loads(Path(path).read_text())


if __name__ == "__main__":
    task, *args = sys.argv[1:]
    if task == "read-build":
        print(*app_build(args[0]))
    elif task == "sign-request":
        app_version, app_code = validate_sign_request(*args)
        print(f"Sign only: validated Android beta {app_version} ({app_code}); publish=false")
    elif task == "previous-tag":
        print(previous_release(load(args[0]), args[1]))
    elif task == "verify":
        receipt, apk, code, cert, *prior = args
        validate_artifact(load(receipt), apk, int(code), cert, load(prior[0]) if prior else None)
    else:
        raise ValueError("Unknown task")
