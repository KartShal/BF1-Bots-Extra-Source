"""Собирает из пакета ИИ-патча китайские строки в куски для перевода.

Использование: python -I -X utf8 extract.py <пакет> <папка вывода>
Пишет zh_01.json, zh_02.json, ... по 300 кусков в каждом.
Куски: {"<сквозной номер>": "<кусок>"}, номера считаются с 1.
"""
import io
import json
import re
import sys
import token
import tokenize
from pathlib import Path

PER_FILE = 300
HAN = re.compile(r"[\u4e00-\u9fff]")
SPLIT = re.compile(r"\$\{|\\n|\\t|[{}<>\"'`\n\r]")
JS_BLOCK_COMMENT = re.compile(r"/\*[\s\S]*?\*/")
FIXED_FILES = [
    "gui/static/index.html",
    "gui/static/app.js",
]
TAIL_FILES = [
    "gui/data/class_equipment.json",
    "gui/server.py",
    "gui/logging_sys.py",
    "gui/compatibility.py",
    "gui/engine.py",
]


def js_text(src):
    kept = [line for line in src.splitlines(keepends=True)
            if not line.lstrip().startswith("//")]
    return JS_BLOCK_COMMENT.sub(" ", "".join(kept))


def py_text(src):
    fstring_middle = getattr(token, "FSTRING_MIDDLE", None)
    parts = []
    for tok in tokenize.generate_tokens(io.StringIO(src).readline):
        if tok.type == tokenize.STRING or (fstring_middle is not None and tok.type == fstring_middle):
            parts.append(tok.string)
    return "\n".join(parts)


def read_source(pkg, name):
    path = pkg / name
    text = path.read_text(encoding="utf-8")
    if name.endswith(".py"):
        return py_text(text)
    if name.endswith(".js"):
        return js_text(text)
    return text


def main():
    if len(sys.argv) != 3:
        print("usage: extract.py <пакет> <папка вывода>")
        return 2
    pkg = Path(sys.argv[1])
    out = Path(sys.argv[2])

    presets = sorted((pkg / "gui" / "presets").glob("*.json"), key=lambda p: p.name)
    names = list(FIXED_FILES)
    names += [p.relative_to(pkg).as_posix() for p in presets]
    names += TAIL_FILES

    hits = 0
    chunks = []
    origin = {}
    seen = set()
    for name in names:
        try:
            text = read_source(pkg, name)
        except (OSError, UnicodeDecodeError, tokenize.TokenError) as exc:
            print(f"error: {name}: {exc}")
            return 1
        for piece in SPLIT.split(text):
            s = piece.strip()
            if not s or not HAN.search(s):
                continue
            hits += 1
            if s in seen:
                continue
            seen.add(s)
            chunks.append(s)
            origin[len(chunks)] = name

    out.mkdir(parents=True, exist_ok=True)
    total = len(chunks)
    for start in range(0, total, PER_FILE):
        number = start // PER_FILE + 1
        block = {str(i + 1): chunks[i] for i in range(start, min(start + PER_FILE, total))}
        with open(out / f"zh_{number:02d}.json", "w", encoding="utf-8") as f:
            json.dump(block, f, ensure_ascii=False, indent=1)

    first_server = next((n for n, src in sorted(origin.items()) if src == "gui/server.py"), None)
    print(f"strings {hits}, chunks {total}")
    print(f"first chunk from gui/server.py: {first_server if first_server else 'none'}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
