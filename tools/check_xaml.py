#!/usr/bin/env python3
"""
Static XAML sanity checks that run anywhere (including non-Windows CI):
  1. every .xaml file is well-formed XML;
  2. every {StaticResource X} / {DynamicResource X} key is defined somewhere
     (theme dictionaries, localization, or inline resources);
  3. both localization dictionaries define exactly the same keys.

Usage: python3 tools/check_xaml.py [path/to/src/AudioDeck.App]
Exit code 0 = OK. This does not replace a real WPF build on Windows.
"""
import pathlib
import re
import sys
import xml.etree.ElementTree as ET

root = pathlib.Path(sys.argv[1] if len(sys.argv) > 1 else "src/AudioDeck.App")
XKEY = "{http://schemas.microsoft.com/winfx/2006/xaml}Key"
errors = []
defined = set()
referenced = {}

# Keys that are created at runtime by ThemeService rather than declared in XAML.
RUNTIME_KEYS = set()

files = sorted(root.rglob("*.xaml"))
for f in files:
    if "obj" in f.parts or "bin" in f.parts:
        continue
    text = f.read_text(encoding="utf-8")
    try:
        tree = ET.fromstring(text)
    except ET.ParseError as e:
        errors.append(f"{f}: not well-formed: {e}")
        continue
    for el in tree.iter():
        k = el.attrib.get(XKEY)
        if k:
            defined.add(k)
        # MC3024: the same property set both as an attribute and as a property element.
        local = el.tag.split('}')[-1]
        for child in el:
            ctag = child.tag.split('}')[-1]
            if ctag.startswith(local + '.'):
                prop = ctag[len(local) + 1:]
                if prop in el.attrib:
                    errors.append(f"{f}: <{local}> sets '{prop}' twice (attribute and <{ctag}>)")
    for m in re.finditer(r"\{(StaticResource|DynamicResource)\s+([A-Za-z0-9_.\-]+)\}", text):
        referenced.setdefault(m.group(2), set()).add(f.relative_to(root).as_posix())

# Keys referenced from C# (Loc.Get / Loc.Format / FindResource / SetResourceReference).
for f in sorted(root.rglob("*.cs")):
    if "obj" in f.parts or "bin" in f.parts:
        continue
    text = f.read_text(encoding="utf-8")
    for m in re.finditer(r'(?:Loc\.Get|Loc\.Format|FindResource|SetResourceReference\([^,]+,)\(?\s*"([A-Za-z0-9_.\-]+)"', text):
        referenced.setdefault(m.group(1), set()).add(f.relative_to(root).as_posix())
    for m in re.finditer(r'"((?:Channel|Status|Caption|State|Mixer|Nav)\.[A-Za-z0-9_.]+)"', text):
        referenced.setdefault(m.group(1), set()).add(f.relative_to(root).as_posix())
    for m in re.finditer(r'res\["([A-Za-z0-9_.\-]+)"\]', text):
        RUNTIME_KEYS.add(m.group(1))

for key, where in sorted(referenced.items()):
    if key not in defined and key not in RUNTIME_KEYS:
        errors.append(f"missing resource key '{key}' (used in {', '.join(sorted(where))})")

def keys_of(path):
    tree = ET.parse(path)
    return {el.attrib[XKEY] for el in tree.iter() if XKEY in el.attrib}

loc = root / "Localization"
langs = sorted(loc.glob("Strings.*.xaml"))
if langs:
    base = keys_of(langs[0])
    for other in langs[1:]:
        ks = keys_of(other)
        for k in sorted(base - ks):
            errors.append(f"{other.name} is missing '{k}'")
        for k in sorted(ks - base):
            errors.append(f"{langs[0].name} is missing '{k}'")

for e in errors:
    print("ERROR", e)
print(f"{len(files)} XAML files, {len(defined)} keys defined, {len(referenced)} referenced, {len(errors)} error(s)")
sys.exit(1 if errors else 0)
