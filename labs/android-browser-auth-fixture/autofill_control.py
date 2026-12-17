"""Diagnostic only: keep native Autofill enabled across navigation on the exact loopback test origin."""
from pathlib import Path
import sys

app = Path(sys.argv[1]).resolve(strict=True)
if not (app / ".ads-kill-ephemeral-fixture-copy").is_file() or (app / ".git").exists():
    raise SystemExit("Autofill diagnostic must modify only a disposable copy")
target = app / "app/src/main/java/dev/aivexus/adskill/ProtectedAutofillWebView.java"
s = target.read_text()
needle = "return pageIsEligible != null && isShown() && pageIsEligible.getAsBoolean();"
replacement = """String labUrl = getUrl();
        return isShown() && labUrl != null && labUrl.startsWith("https://127.0.0.1:18443/");"""
if s.count(needle) != 1:
    raise SystemExit("Qualification guard changed; inspect control before proceeding")
target.write_text(s.replace(needle, replacement))
