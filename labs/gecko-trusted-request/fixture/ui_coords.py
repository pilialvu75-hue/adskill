import re
import sys
import xml.etree.ElementTree as ET
root = ET.parse(sys.argv[1])
values = []
for label in ("Cerca o digita un URL", "Apri indirizzo"):
    node = next(n for n in root.iter("node") if n.get("content-desc") == label)
    assert node.get("enabled") == "true", label
    x, y, x2, y2 = map(int, re.findall(r"\d+", node.get("bounds")))
    values.extend(((x + x2) // 2, (y + y2) // 2))
print(*values)
