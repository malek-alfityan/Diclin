"""Builds one SVG sprite from single Tabler outline icons.

Usage: python -I build_sprite.py <svg_dir> <output_file>

Each icon becomes <symbol id="i-NAME" viewBox="0 0 24 24"> with only its
drawing elements. Styling (stroke, width, caps) is left to CSS so every
icon follows --icon-stroke and currentColor. Anything other than plain
shape elements is rejected, so nothing executable can slip in.
"""
import os
import re
import sys
import xml.etree.ElementTree as ET

ALLOWED = {"path", "circle", "rect", "line", "polyline", "polygon", "ellipse"}
ALLOWED_ATTRS = {"d", "cx", "cy", "r", "rx", "ry", "x", "y", "x1", "y1", "x2", "y2",
                 "width", "height", "points"}
SVG_NS = "{http://www.w3.org/2000/svg}"

svg_dir, out_file = sys.argv[1], sys.argv[2]
symbols = []
for file_name in sorted(os.listdir(svg_dir)):
    if not file_name.endswith(".svg"):
        continue
    name = file_name[:-4]
    if not re.fullmatch(r"[a-z0-9-]+", name):
        sys.exit(f"bad icon name: {name}")
    root = ET.parse(os.path.join(svg_dir, file_name)).getroot()
    if root.tag != SVG_NS + "svg" or root.get("viewBox") != "0 0 24 24":
        sys.exit(f"{name}: not a 24x24 svg")
    parts = []
    for element in root:
        tag = element.tag.replace(SVG_NS, "")
        if tag not in ALLOWED or len(element):
            sys.exit(f"{name}: unexpected element <{tag}>")
        # Tabler starts every icon with an invisible 24x24 box; skip it.
        if element.get("stroke") == "none" and element.get("d", "").replace(" ", "") == "M00h24v24H0z":
            continue
        attrs = []
        for key, value in element.attrib.items():
            if key not in ALLOWED_ATTRS:
                continue  # presentation attributes come from CSS instead
            if not re.fullmatch(r"[0-9a-zA-Z .,\-]*", value):
                sys.exit(f"{name}: unexpected value in {key}")
            attrs.append(f'{key}="{value}"')
        parts.append(f"<{tag} {' '.join(attrs)}/>")
    if not parts:
        sys.exit(f"{name}: empty")
    symbols.append(f'  <symbol id="i-{name}" viewBox="0 0 24 24">{"".join(parts)}</symbol>')

header = (
    "<!-- Diclin icon sprite. Tabler Icons outline v3.55.0, MIT License (see LICENSE-tabler.txt).\n"
    "     Use: <svg class=\"icon\" aria-hidden=\"true\"><use href=\"icons/icons.svg#i-calendar\"></use></svg>\n"
    "     Stroke, width and color come from the .icon class in components.css (currentColor, icon-stroke token).\n"
    # Never write a double hyphen in this comment: it is illegal in XML and the browser would drop the whole file.
    "     To add an icon: download its outline SVG and run design/build_sprite.py again. -->\n"
)
with open(out_file, "w", encoding="utf-8", newline="\n") as f:
    f.write(header)
    # No display:none on the root: the file is referenced from outside
    # (<use href="icons.svg#...">), and a hidden root would hide every symbol.
    f.write('<svg xmlns="http://www.w3.org/2000/svg">\n')
    f.write("\n".join(symbols))
    f.write("\n</svg>\n")
print(f"{len(symbols)} icons -> {out_file} ({os.path.getsize(out_file)} bytes)")
