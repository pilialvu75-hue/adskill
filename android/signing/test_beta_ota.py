import hashlib
import json
from pathlib import Path
import tempfile
import unittest
from beta_ota import (PACKAGE, RECEIPT, TAG, previous_release, validate_artifact,
                      validate_sign_request, version)


class BetaOtaTests(unittest.TestCase):
    def item(self, tag, draft=False, assets=(RECEIPT,)):
        return {"tag_name": tag, "draft": draft, "assets": [{"name": n} for n in assets]}

    def test_sign_request_matches_gradle_and_never_enables_publication(self):
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp, "sign-beta-request.json")
            gradle = Path(temp, "build.gradle")
            gradle.write_text("versionName '0.1.16-beta1'\nversionCode 18\n")
            valid = {"schema": 1, "version": "0.1.16-beta1", "versionCode": 18, "publish": False}
            path.write_text(json.dumps(valid))
            self.assertEqual(validate_sign_request(path, gradle), ("0.1.16-beta1", 18))
            for invalid in (
                    dict(valid, publish=True), dict(valid, publish=0), dict(valid, publish="false"),
                    dict(valid, schema=True), dict(valid, schema=2), dict(valid, extra=None),
                    dict(valid, version="0.1.15-beta1"), dict(valid, versionCode=17),
                    dict(valid, versionCode="18"), {k: v for k, v in valid.items() if k != "publish"}, []):
                with self.subTest(invalid=invalid):
                    path.write_text(json.dumps(invalid))
                    with self.assertRaises(ValueError):
                        validate_sign_request(path, gradle)
            path.write_text(json.dumps(valid).replace('"publish": false', '"publish": true, "publish": false'))
            with self.assertRaises(ValueError):
                validate_sign_request(path, gradle)
            path.unlink()
            with self.assertRaises(FileNotFoundError):
                validate_sign_request(path, gradle)

    def test_only_dedicated_published_channel_counts(self):
        pages = [[self.item("adskill-android-v9.0.0-beta1", assets=[]),
                  self.item(TAG + "0.1.15-beta1", draft=True),
                  self.item(TAG + "0.1.9-beta1")],
                 [self.item(TAG + "0.1.10-beta1")]]
        self.assertEqual(previous_release(pages, "0.1.14-beta1"), TAG + "0.1.10-beta1")
        self.assertEqual(previous_release([], "0.1.14-beta1"), "")

    def test_version_collision_and_missing_receipt_are_rejected(self):
        for tag in (TAG + "0.1.14-beta1", TAG + "0.1.15-beta1"):
            with self.assertRaises(ValueError):
                previous_release([[self.item(tag)]], "0.1.14-beta1")
        with self.assertRaises(ValueError):
            previous_release([[self.item(TAG + "0.1.13-beta1", assets=[])]], "0.1.14-beta1")
        with self.assertRaises(ValueError):
            version("0.1.13-beta0")

    def test_signing_identity_downgrade_and_tampered_asset(self):
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp, "fixture.apk")
            path.write_bytes(b"synthetic APK receipt fixture")
            cert = "1" * 64
            current = {"package_id": PACKAGE, "version_code": 16, "certificate_sha256": cert,
                       "apk_size_bytes": path.stat().st_size,
                       "apk_sha256": hashlib.sha256(path.read_bytes()).hexdigest()}
            prior = dict(current, version_code=15)
            validate_artifact(current, path, 16, cert, prior)
            for wrong in (dict(prior, version_code=16),
                          dict(prior, package_id="dev.aivexus.adskill"),
                          dict(prior, certificate_sha256="2"*64)):
                with self.assertRaises(ValueError):
                    validate_artifact(current, path, 16, cert, wrong)
            path.write_bytes(b"tampered")
            with self.assertRaises(ValueError):
                validate_artifact(current, path, 16, cert, prior)
