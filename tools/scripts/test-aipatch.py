# Проверка BF1-Bots-Extra/files/aipatch.py на поддельной папке игры.
# Настоящая игра не меняется: движок читает её только через resolve_compatibility,
# а сама проверка работает во временной папке с поддельным файлом настроек.
#
# Запуск:
#   <пакет>\gui\runtime\python.exe -I -B -X utf8 tools\scripts\test-aipatch.py <пакет> <игра>

import copy
import importlib.util
import os
import shutil
import sys
import tempfile
from pathlib import Path

package = Path(sys.argv[1]).resolve()
real_game = Path(sys.argv[2]).resolve()

# Пользовательские данные движка идут в LOCALAPPDATA: направляем их во временную папку.
temp = Path(tempfile.mkdtemp(prefix="aipatch-test-"))
os.environ["LOCALAPPDATA"] = str(temp)
sys.path.insert(0, str(package))
from gui import engine  # noqa: E402

here = Path(__file__).resolve()
spec = importlib.util.spec_from_file_location("aipatch", here.parents[2] / "BF1-Bots-Extra" / "files" / "aipatch.py")
aipatch = importlib.util.module_from_spec(spec)
spec.loader.exec_module(aipatch)

# Настоящая совместимость читается только на чтение, а для поддельной папки отдаётся её копия.
real_compat = engine.resolve_compatibility(real_game)


def fake_compat(_game_dir):
    return copy.deepcopy(real_compat)


engine.resolve_compatibility = fake_compat
# В поддельной папке нет файлов игры: подготовку папки со ссылками на них пропускаем, здесь проверяются только настройки.
engine._prepare_alpha = lambda _game, folder, *_args: Path(folder) / "bf1_no_drm.exe"

game = temp / "game"
solo = game / engine.ALPHA_SOLO
solo.mkdir(parents=True)
(solo / engine.SOLO_MARKER).write_bytes(b"MSK 5161504 Alpha\n")
mod_file = solo / engine.MOD_FILE
mod_file.write_bytes(
    b"[Login]\r\nMail=fake@example.com\r\nPassword=fakepass\r\n\r\n"
    b"[Bots]\r\nCount=40\r\n\r\n"
    b"[OfflineAI]\r\nEliteBots=1\r\n")
original = mod_file.read_bytes()
counter = [0]


def run(mode, *args):
    counter[0] += 1
    out = temp / f"out-{counter[0]}.txt"
    code = aipatch.main([str(package), str(game), mode, *args, str(out)])
    text = out.read_text(encoding="utf-8")
    return code, text.splitlines(), text


def fields(lines):
    table = {}
    for line in lines:
        parts = line.split("\t")
        if parts[0] == "field":
            table[parts[1]] = parts
    return table


def login_block(raw):
    out, inside = [], False
    for line in raw.split(b"\n"):
        stripped = line.strip()
        if stripped.startswith(b"["):
            inside = stripped.lower() == b"[login]"
        if inside:
            out.append(line)
    return b"\n".join(out)


# get
code, lines, text = run("get")
assert code == 0, text
assert lines[0].startswith("version\t"), lines[0]
table = fields(lines)
assert table["mod.bots"][6] == "40", table["mod.bots"]
assert table["mod.EliteBots"][6] == "1", table["mod.EliteBots"]
assert "fakepass" not in text and "fake@example.com" not in text
print("get ok: bots", table["mod.bots"][6], "EliteBots", table["mod.EliteBots"][6])

# set
changes = temp / "changes.txt"
changes.write_text(
    "mod.bots\t50\n"
    "mod.ElitePerTeam\t3\n"
    "mod.SupportRadius\t20.5\n"
    "mod.SupportHeight\t4.07\n"
    "mod.banned_weapons\tMP18\n"
    "switch.Grenades\t0\n"
    "ops.InitialTickets\t300\n"
    "names\tAlpha\tBravo\n", encoding="utf-8")
login_before = login_block(original)
assert login_before, "в поддельном файле нет [Login]"
code, lines, text = run("set", str(changes))
assert code == 0 and lines[0].startswith("ok\t"), text
after_set = mod_file.read_bytes()
assert login_block(after_set) == login_before, "[Login] изменился"
assert b"Count=50" in after_set, after_set
print("set ok:", lines[0])

# повторный get
code, lines, text = run("get")
table = fields(lines)
assert code == 0, text
assert table["mod.bots"][6] == "50", table["mod.bots"]
assert table["mod.ElitePerTeam"][6] == "3", table["mod.ElitePerTeam"]
# Поля, которых патч для этого бот-мода не поддерживает (для v0.5 их 35), движок не записывает: у них проверять нечего.
skipped = []
for key, want in (("mod.SupportRadius", "20.5"), ("mod.SupportHeight", "4.1"), ("mod.banned_weapons", "MP18"),
                  ("switch.Grenades", "0"), ("ops.InitialTickets", "300")):
    if table[key][7] == "1":
        assert table[key][6] == want, table[key]
    else:
        skipped.append(key)
assert lines[-1] == "names\tAlpha\tBravo", lines[-1]
assert "fakepass" not in text
print("get after set ok, unavailable:", ", ".join(skipped) or "none")

# «Джаггернаут» у ботов: поля есть только в нашем пакете (tools/ai-juggernaut/package.py)
if "mod.JuggernautPerTeam" in table:
    per_team, enemy_only = table["mod.JuggernautPerTeam"], table["mod.JuggernautEnemyOnly"]
    assert per_team[2:8] == ["int", "0", "8", "1", "", "1"], per_team
    assert enemy_only[2] == "bool" and enemy_only[5:8] == ["1", "", "1"], enemy_only
    changes.write_text("mod.JuggernautPerTeam\t2\nmod.JuggernautEnemyOnly\t0\nmod.EliteMask\t31\n", encoding="utf-8")
    code, lines, text = run("set", str(changes))
    assert code == 0, text
    section = mod_file.read_bytes().split(b"[OfflineAI]")[1].split(b"\n[")[0].replace(b" ", b"")
    for line in (b"JuggernautPerTeam=2", b"JuggernautEnemyOnly=0", b"EliteMask=31", b"EliteBots=1"):
        assert line in section, section
    assert login_block(mod_file.read_bytes()) == login_before, "[Login] изменился"
    code, lines, text = run("get")
    table = fields(lines)
    assert [table["mod." + n][6] for n in ("JuggernautPerTeam", "JuggernautEnemyOnly", "EliteMask")] == ["2", "0", "31"], text
    print("juggernaut settings ok")

# неверное значение: ошибка и файл не меняется
bad = temp / "bad.txt"
bad.write_text("mod.ElitePerTeam\t99\n", encoding="utf-8")
before_bad = mod_file.read_bytes()
code, lines, text = run("set", str(bad))
assert code == 1 and lines[0].startswith("error\t"), text
assert mod_file.read_bytes() == before_bad, "файл изменился при ошибке"
print("bad value ok:", lines[0])

shutil.rmtree(temp, ignore_errors=True)
print("aipatch test ok")
