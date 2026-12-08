import hashlib
from pathlib import Path
import tempfile
import unittest
import zipfile

from promote_0_1_17 import (
    APK, ARTIFACT, ARTIFACT_DIGEST, ARTIFACT_ID, ARTIFACT_SIZE, CODE, RECEIPT,
    REPO, RUN, SHA, TAG, VERSION, WORKFLOW, extract_checked, marker,
    reject_existing, select_artifact, source, unique,
)


class OneShotPromotionTest(unittest.TestCase):
    def test_exact_approval_and_single_target(self):
        expected = dict(schema=1, version=VERSION, versionCode=CODE, publish=True,
                        sourceSha=SHA, sourceRunId=RUN)
        marker(expected)
        for bad in (dict(expected, publish=False), dict(expected, schema=True),
                    dict(expected, sourceRunId=RUN + 1), dict(expected, target="other"),
                    dict(expected, versionCode=CODE + 1), dict(expected, publish=1), []):
            with self.assertRaises(ValueError):
                marker(bad)
        with self.assertRaises(ValueError):
            unique([("publish", False), ("publish", True)])
        reject_existing([[{"tag_name": "other"}]])
        for draft in (True, False):
            with self.assertRaises(ValueError):
                reject_existing([[{"tag_name": TAG, "draft": draft}]])

    def test_only_exact_completed_signing_run_and_immutable_artifact(self):
        run = dict(id=RUN, name="ADS Kill - signed Android beta", path=WORKFLOW, head_sha=SHA,
                   head_branch="main", status="completed", conclusion="success",
                   event="push", workflow_id=445790210, repository={"full_name": REPO},
                   head_repository={"full_name": REPO})
        source(run)
        for bad in (dict(run, conclusion="failure"), dict(run, conclusion=None),
                    dict(run, head_branch="test"), dict(run, path="spoof"),
                    dict(run, head_repository={"full_name": "other/adskill"})):
            with self.assertRaises(ValueError):
                source(bad)
        item = dict(id=ARTIFACT_ID, name=ARTIFACT, expired=False,
                    size_in_bytes=ARTIFACT_SIZE, digest=ARTIFACT_DIGEST,
                    workflow_run=dict(id=RUN, head_sha=SHA, head_branch="main"))
        self.assertEqual(select_artifact(dict(artifacts=[item], total_count=1)), item)
        for entries in ([], [item, item], [dict(item, expired=True)],
                        [dict(item, digest="sha256:" + "a" * 64)], [dict(item, id=1)],
                        [dict(item, workflow_run=dict(id=RUN + 1, head_sha=SHA, head_branch="main"))]):
            with self.assertRaises(ValueError):
                select_artifact(dict(artifacts=entries, total_count=len(entries)))

    def test_archive_digest_and_exact_file_allowlist(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            archive = root / "signed.zip"
            def fixture(names):
                with zipfile.ZipFile(archive, "w") as out:
                    for name in names:
                        out.writestr(name, "fixture")
                return dict(digest="sha256:" + hashlib.sha256(archive.read_bytes()).hexdigest(),
                            size_in_bytes=archive.stat().st_size)
            valid = fixture([APK, RECEIPT])
            extract_checked(archive, valid, root / "out")
            self.assertEqual((root / "out" / APK).read_text(), "fixture")
            with self.assertRaises(ValueError):
                extract_checked(archive, dict(valid, digest="sha256:" + "0" * 64), root / "tampered")
            for names in ([APK, "../" + RECEIPT], [APK, RECEIPT, "extra"]):
                with self.assertRaises(ValueError):
                    extract_checked(archive, fixture(names), root / "bad")
