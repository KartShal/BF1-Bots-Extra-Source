"""Makes the AI patch package with the Juggernaut class: a copy of the 0.8.1 package with the patched dinput8.dll,
the two Juggernaut settings in its engine and console, and the licence of the patch.

Usage: python package.py <0.8.1 package folder> <new folder> [gcc.exe]
For the archive the new folder is BF1-Bots-Extra/files/aipatch (not in git): the menu installs the patch from it.
Every file of the source package is checked against its manifest.json. The proxies of 0.8.1 and of our own builds
become known ones, so that the package installs over them (they are renamed, not deleted).
"""
import hashlib
import json
import shutil
import subprocess
import sys
from pathlib import Path

DLL, KNOWN, ENGINE, CONSOLE = "files/dinput8.dll", "gui/compatibility.py", "gui/engine.py", "gui/static/app.js"
CHANGED = (DLL, KNOWN, ENGINE, CONSOLE)
LICENSE = "LICENSE.txt"
# The settings that juggernaut.S reads, next to the other settings of elite bots. The menu shows every field of the engine.
MASK = '    "EliteMask": integer('
FIELDS = """    "JuggernautPerTeam": integer(None, 0, 8, "每队同时出场的 Juggernaut 人机上限。0 关闭。") | dict(initial=1, step=1),
    "JuggernautEnemyOnly": boolean(None, "只有敌方人机使用 Juggernaut。") | dict(initial=True),
"""
# Type 5 of the elite bots is the Juggernaut now; its old name is a class that no map has.
OLD_NAME, NEW_NAME = 'SentrySMG: "冲锋枪哨兵"', 'SentrySMG: "Juggernaut"'
LIST = "ALPHA_SOLO_BACKUPS = {"
PROXIES = {
    "67384cc7ef33d637692c2883137cafd46b3920c460a6fc9256b6730c60301822": "dinput8.dll.alpha-v081-jugg2.bak",
    "ccce7fb46019fbd2c048cf86014987ebb22573abc3266f3e404c6c56696d85cf": "dinput8.dll.alpha-v081-jugg1.bak",
    "790df3a10da4394043b0b6e9a0e934f4fe238de3cc6eef7d097e65b240975367": "dinput8.dll.alpha-v081.bak",
    "f9f02cb2d70668547f227987aab51a29c3270ace5d9e7a8b426eb55a04e1b12d": "dinput8.dll.alpha-v080-extra.bak",
}


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def change(path, old, new):
    text = path.read_bytes().decode("utf-8")
    if text.count(old) != 1:
        raise SystemExit(f"{path.name}: the place to change was not found once")
    path.write_bytes(text.replace(old, new.replace("\n", "\r\n") if "\r\n" in text else new).encode("utf-8"))


def main():
    if len(sys.argv) not in (3, 4):
        raise SystemExit(__doc__)
    source, target = Path(sys.argv[1]), Path(sys.argv[2])
    if target.exists():
        raise SystemExit(f"{target} exists already")
    manifest = json.loads((source / "manifest.json").read_text("utf-8"))
    if manifest["version"] != "0.8.1":
        raise SystemExit("this is not the 0.8.1 package")
    wrong = [name for name, sha in manifest["files"].items() if digest(source / name) != sha.lower()]
    if wrong:
        raise SystemExit("files differ from the manifest: " + ", ".join(wrong))
    shutil.copytree(source, target, ignore=shutil.ignore_patterns("__pycache__", "*.log", "*.jsonl"))
    subprocess.run([sys.executable, str(Path(__file__).with_name("patch.py")), str(source / DLL), str(target / DLL), *sys.argv[3:]], check=True)
    change(target / KNOWN, LIST, LIST + "".join(f'\n    "{sha}": "{name}",' for sha, name in PROXIES.items()))
    change(target / ENGINE, MASK, FIELDS + MASK)
    change(target / CONSOLE, OLD_NAME, NEW_NAME)
    shutil.copyfile(Path(__file__).with_name("LICENSE"), target / LICENSE)
    text = (target / "manifest.json").read_bytes().decode("utf-8")
    for name in CHANGED:
        old = manifest["files"][name]
        if text.count(old) != 1:
            raise SystemExit(f"{name}: its sum is not in the manifest once")
        text = text.replace(old, digest(target / name))
    (target / "manifest.json").write_bytes(text.encode("utf-8"))
    files = json.loads(text)["files"]
    changed = [name for name, sha in files.items() if manifest["files"][name] != sha]
    if any(digest(target / name) != sha.lower() for name, sha in files.items()) or sorted(changed) != sorted(CHANGED):
        raise SystemExit("the new package does not match its manifest")
    print(f"package ok: {len(files)} files, changed: {', '.join(changed)}")


if __name__ == "__main__":
    main()
