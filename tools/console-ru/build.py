"""Собирает пульт ИИ-патча с русским и английским переводом в новую папку.

Использование: python -I -X utf8 build.py <пакет> <куда>
<куда> не должна существовать. Пакет не меняется: копируется целиком.
Словари берутся из dict/ (русский) и dict-en/ (английский) рядом с этим скриптом:
dict_*.json по имени, затем fixes.json последним; названия оружия из каталога пакета
заменяются на игровые латинские (поле short).
"""
import json
import re
import shutil
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
HAN = re.compile(r"[\u4e00-\u9fff]")
TAG_OLD = '<script defer src="./app.js"></script>'
TAG_NEW = '<script defer src="./i18n.js"></script>'
BAT_MENU = '@call "%~dp0gui\\launch_gui.bat" %*'
BAT_GAME = '@call "%~dp0gui\\launch_gui.bat" --launch-game %*'


def catalog_names(pkg):
    """{китайское название: латинское} из gui/data/class_equipment.json."""
    names = {}

    def walk(node):
        if isinstance(node, dict):
            zh, short = node.get("name_cn"), node.get("short")
            if isinstance(zh, str) and isinstance(short, str) and HAN.search(zh) and not HAN.search(short):
                names[zh.strip()] = short.strip()
            for value in node.values():
                walk(value)
        elif isinstance(node, list):
            for value in node:
                walk(value)

    path = pkg / "gui" / "data" / "class_equipment.json"
    if path.is_file():
        walk(json.loads(path.read_text(encoding="utf-8-sig")))
    return names


def load_dict(folder, pkg):
    """Словарь одного языка из папки folder. Если папки или dict_*.json нет, возвращает что есть."""
    dictionary = {}
    if folder.is_dir():
        for path in sorted(folder.glob("dict_*.json"), key=lambda p: p.name):
            with open(path, encoding="utf-8") as f:
                dictionary.update(json.load(f))
    dictionary.update(catalog_names(pkg))
    # null in fixes.json removes an entry: the original text stays (commands, file names).
    dictionary = {k: v for k, v in dictionary.items() if v is not None}
    fixes = folder / "fixes.json"
    if fixes.is_file():
        for k, v in json.loads(fixes.read_text(encoding="utf-8")).items():
            if v is None:
                dictionary.pop(k, None)
            else:
                dictionary[k] = v
    # The page also shows "name（Key）" without the part in brackets.
    for k, v in list(dictionary.items()):
        base = re.fullmatch(r"([^（）]+)（[A-Za-z]+）", k)
        short = re.fullmatch(r"(.+?)\s*[（(][A-Za-z]+[)）]", v)
        if base and short:
            dictionary.setdefault(base.group(1).strip(), short.group(1))
    return dictionary


def main():
    if len(sys.argv) != 3:
        print("usage: build.py <пакет> <куда>")
        return 2
    pkg = Path(sys.argv[1])
    dest = Path(sys.argv[2])

    index_src = pkg / "gui" / "static" / "index.html"
    if not index_src.is_file():
        print(f"error: нет {index_src}")
        return 1
    with open(index_src, encoding="utf-8", newline="") as f:
        index_text = f.read()
    if index_text.count(TAG_OLD) != 1:
        print(f"error: в {index_src} строка {TAG_OLD} должна быть ровно одна")
        return 1

    if dest.exists():
        print(f"error: папка уже есть: {dest}")
        return 1
    shutil.copytree(pkg, dest)

    ru = load_dict(HERE / "dict", pkg)
    en = load_dict(HERE / "dict-en", pkg)
    with open(HERE / "overlay.js", encoding="utf-8") as f:
        overlay = f.read()
    i18n_js = "const LANG_DICTS = " + json.dumps({"ru": ru, "en": en}, ensure_ascii=False, indent=1) + ";\n" + overlay
    with open(dest / "gui" / "static" / "i18n.js", "w", encoding="utf-8", newline="") as f:
        f.write(i18n_js)

    pos = index_text.index(TAG_OLD)
    line_start = index_text.rfind("\n", 0, pos) + 1
    indent = index_text[line_start:pos]
    newline = "\r\n" if "\r\n" in index_text else "\n"
    new_text = index_text[:line_start] + indent + TAG_NEW + newline + index_text[line_start:]
    with open(dest / "gui" / "static" / "index.html", "w", encoding="utf-8", newline="") as f:
        f.write(new_text)

    for name, line in (
        ("ПУЛЬТ.bat", BAT_MENU),
        ("CONSOLE.bat", BAT_MENU),
        ("ИГРАТЬ.bat", BAT_GAME),
        ("PLAY.bat", BAT_GAME),
    ):
        with open(dest / name, "w", encoding="ascii", newline="") as f:
            f.write(line + "\r\n")

    print(f"built: ru {len(ru)} entries, en {len(en)} entries")
    return 0


if __name__ == "__main__":
    sys.exit(main())
