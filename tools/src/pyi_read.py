"""Reads names and text constants from the extracted PyInstaller entries. Nothing from them is executed."""
import marshal
import struct
import sys
import types
import zlib
from pathlib import Path

folder = Path(sys.argv[1])
mode = sys.argv[2]
sys.stdout.reconfigure(encoding="utf-8")


def modules():
    blob = (folder / "z-PYZ.pyz.bin").read_bytes()
    position = struct.unpack("!i", blob[8:12])[0]
    for name, (kind, offset, length) in marshal.loads(blob[position:]):
        yield name, zlib.decompress(blob[offset:offset + length]) if length else b""


def walk(code):
    yield code
    for constant in code.co_consts:
        if isinstance(constant, types.CodeType):
            yield from walk(constant)


def texts(value):
    if isinstance(value, str):
        yield value
    elif isinstance(value, (tuple, frozenset)):
        for item in value:
            yield from texts(item)


def dump(name, code):
    print("=" * 20, name)
    for part in walk(code):
        found = [t for c in part.co_consts for t in texts(c) if t.strip()]
        print("--", part.co_qualname, "| uses:", " ".join(part.co_names)[:400])
        for text in found:
            print("     ", repr(text[:300]))


if mode == "list":
    names = [name for name, _ in modules()]
    top = sorted({name.split(".")[0] for name in names})
    print([name for name in top if name not in sys.stdlib_module_names])
else:
    wanted = sys.argv[3:]
    if "gui" in wanted:
        dump("gui", marshal.loads((folder / "s-gui.bin").read_bytes()))
    for name, data in modules():
        if name in wanted:
            dump(name, marshal.loads(data))
