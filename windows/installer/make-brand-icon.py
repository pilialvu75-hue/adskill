"""Regenerate the Win32 ICO from the canonical Android art (Python + CairoSVG)."""
from pathlib import Path
import struct
import cairosvg
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[2]
draw = root / 'android/app/src/main/res/drawable'
ns = '{http://schemas.android.com/apk/res/android}'
bg = ET.parse(draw / 'adskill_icon_background.xml').find('solid').attrib[ns + 'color']
fg = ET.parse(draw / 'adskill_icon_foreground.xml').getroot()
width, height = (fg.attrib[ns + attr] for attr in ('viewportWidth', 'viewportHeight'))
paths = []
for p in fg.findall('path'):
    attrs = {key: p.get(ns + value) for key, value in {
        'd': 'pathData', 'fill': 'fillColor', 'stroke': 'strokeColor',
        'stroke-width': 'strokeWidth', 'stroke-linecap': 'strokeLineCap',
    }.items()}
    attrs['fill'] = attrs['fill'] or 'none'
    paths.append(ET.tostring(ET.Element('path', {k: v for k, v in attrs.items() if v}), encoding='unicode'))
svg = (f'<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" '
       f'viewBox="0 0 {width} {height}"><rect x="3" y="3" width="{float(width)-6:g}" '
       f'height="{float(height)-6:g}" rx="22" fill="{bg}"/>{"".join(paths)}</svg>')
sizes = (16, 24, 32, 48, 64, 128, 256)
ico = bytearray(struct.pack('<HHH', 0, 1, len(sizes)))
offset = 6 + 16 * len(sizes)
data = bytearray()
for size in sizes:
    png = cairosvg.svg2png(bytestring=svg.encode(), output_width=size, output_height=size)
    ico.extend(struct.pack('<BBBBHHII', size % 256, size % 256, 0, 0, 1, 32, len(png), offset))
    offset += len(png)
    data.extend(png)
(root / 'windows/AdsKill.Windows/AdsKill.ico').write_bytes(ico + data)
