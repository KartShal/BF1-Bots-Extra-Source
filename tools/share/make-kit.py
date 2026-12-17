"""Packs the tools for the author of the Seven Weapons mod: our own sources and the guide, no game or mod files.

Usage: python -I make-kit.py <out.zip>
"""
import os, re, sys, zipfile

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
FILES = {
    'tools/share/README_zh.md': 'README_zh.md',
    'BF1-Bots-Extra/files/AntMaps.cs': 'AntMaps.cs',
    'tools/scripts/strip-maps.py': 'strip-maps.py',
    'tools/scripts/ant-slots.py': 'slots/ant-slots.py',
    'tools/scripts/port-keys.py': 'slots/port-keys.py',
    'tools/src/ExportPortWeapon.cs': 'slots/ExportPortWeapon.cs',
    'tools/recipes/port-weapons.txt': 'slots/port-weapons.txt',
}
PRIVATE = re.compile(rb'[A-Za-z]:[\\/]+(Users|Mods|SteamLibrary)|[\w.+-]+@[\w-]+\.(com|ru|net)', re.I)


def main():
    with zipfile.ZipFile(sys.argv[1], 'w', zipfile.ZIP_DEFLATED) as z:
        for source, name in FILES.items():
            data = open(os.path.join(ROOT, source), 'rb').read()
            found = PRIVATE.search(data)
            assert not found, (source, found)
            z.writestr('BF1-AntMaps-kit/' + name, data)
    print('written', sys.argv[1], len(FILES), 'files', os.path.getsize(sys.argv[1]), 'bytes')


main()
