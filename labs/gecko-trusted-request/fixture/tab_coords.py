"""Return the centre of an exact UIAutomator label; never guessed screen coordinates."""
import re
import sys
import xml.etree.ElementTree as ET

elements = list(ET.parse(sys.argv[1]).iter("node"))
def has(element, label):
    return element.get("text") == label or element.get("content-desc") == label
if len(sys.argv) > 3 and sys.argv[3]:
    assert not any(has(e, sys.argv[3]) for e in elements), sys.argv[3]
matches = [e for e in elements if has(e, sys.argv[2])]
assert len(matches) == 1, (sys.argv[2], len(matches))
left, top, right, bottom = map(int, re.findall(r"[0-9]+", matches[0].get("bounds", "")))
assert right > left and bottom > top
print((left + right) // 2, (top + bottom) // 2)
