# Помощник меню для настроек ИИ-патча (v0.7.9, 0.8.0 и 0.8.1, Alpha solo).
# Читает и пишет настройки только через движок самого патча (gui/engine.py).
# Файлы настроек бот-мода здесь не открываются.
#
# Режимы:
#   get          - прочитать настройки (вывод: version, field, cap, names)
#   set          - записать изменённые настройки (вывод: ok)
#   server       - подготовить и запустить отдельный сервер без окна с набором <набор>
#                  (engine.install_alpha_server, затем deploy_and_launch с профилем custom:<набор>; вывод: ok)
#   join-local   - подключиться к своему отдельному серверу на этом ПК (gui.server.join_friend, local=True; вывод: ok)
#
# Запуск (из папки пакета патча):
#   gui\runtime\python.exe -I -B -X utf8 aipatch.py <пакет> <игра> get <out>
#   gui\runtime\python.exe -I -B -X utf8 aipatch.py <пакет> <игра> set <changes> <out>
#   gui\runtime\python.exe -I -B -X utf8 aipatch.py <пакет> <игра> server <набор> <out>
#   gui\runtime\python.exe -I -B -X utf8 aipatch.py <пакет> <игра> join-local <набор> <out>
#
# Формат <out>: строки UTF-8, поля через табуляцию.
#   version\t<версия>
#   field\t<ключ>\t<тип>\t<min>\t<max>\t<default>\t<value>\t<1|0 доступно>
#   cap\tserver_ai\t<1|0 доступно>  (отдельный сервер с ИИ-патчем)
#   names\t<имя1>\t<имя2>...
#   ok\t<записанные файлы>        (для set)
#   ok\t<аргументы запуска>       (для server; пусто, если аргументов нет)
#   ok                            (для join-local)
#   error\t<текст>                (при ошибке, код выхода 1)
# Формат <changes>: строки "<ключ>\t<значение>", для names: "names\t<имя1>\t<имя2>...".
# Ключи: mod.<поле>, switch.<имя>, ops.<поле>, names.

import os
import re
import shutil
import sys
from pathlib import Path

DEFAULTS = {"Squad": 0, "AimErrorPercent": 100, "Enable60Hz": 0}
MOD_BOTS_DEFAULT = 63


def _clean(text):
    return str(text).replace("\t", " ").replace("\r", " ").replace("\n", " ")


def _text(value):
    if value is None:
        return ""
    if isinstance(value, bool):
        return "1" if value else "0"
    if isinstance(value, float):
        return format(value, "g")
    return _clean(value)


def _write(out, lines):
    Path(out).write_bytes(("\n".join(lines) + "\n").encode("utf-8"))


def _load_engine(package):
    if package not in sys.path:
        sys.path.insert(0, package)
    from gui import engine
    return engine


def _rows(engine):
    """(ключ, тип, min, max, default, раздел, имя) для каждого поля, в порядке окна."""
    rows = [("mod.bots", "int", 0, 255, MOD_BOTS_DEFAULT, "mod", "bots")]
    for name, spec in list(engine.MOD_FIELDS.items()) + list(engine.OFFLINE_FIELDS.items()):
        default = DEFAULTS[name] if name in DEFAULTS else spec.get("initial")
        rows.append(("mod." + name, spec["type"], spec.get("min"), spec.get("max"), default, "mod", name))
    for name in engine.BOT_SWITCHES:
        rows.append(("switch." + name, "bool", None, None, None, "switch", name))
    for name, spec in engine.OPERATIONS_PARAMETERS.items():
        rows.append(("ops." + name, spec["type"], spec.get("min"), spec.get("max"), -1, "ops", name))
    return rows


def _get(engine, game, package):
    data = engine.load_game_config(game, solo=True)
    caps = data["capabilities"]
    config = data["config"]
    mod = config["mod_config"]
    version = (Path(package) / "VERSION").read_text(encoding="utf-8-sig").strip()
    lines = ["version\t" + _clean(version)]
    for key, kind, low, high, default, section, name in _rows(engine):
        if section == "mod":
            value = mod.get(name)
        elif section == "switch":
            value = mod["bots_switches"].get(name)
        else:
            value = config["operations"].get(name)
        available = caps.get(name, {}).get("available")
        lines.append("\t".join(["field", key, kind, _text(low), _text(high), _text(default),
                                _text(value), "1" if available else "0"]))
    lines.append("\t".join(["cap", "server_ai", "1" if caps.get("server_ai", {}).get("available") else "0"]))
    names = config.get("bot_names") or []
    lines.append("\t".join(["names"] + [_clean(n) for n in names]))
    return lines


def _value(kind, text, key):
    if kind == "bool":
        if text == "1":
            return True
        if text == "0":
            return False
        raise ValueError(f"{key}: нужно 1 или 0")
    if kind == "int":
        return int(text)
    if kind == "float":
        return float(text)
    return text


def _read_changes(path):
    entries = []
    with open(path, encoding="utf-8-sig") as handle:
        for raw in handle.read().splitlines():
            if not raw:
                continue
            parts = raw.split("\t")
            if parts[0] == "names":
                entries.append(("names", [p for p in parts[1:] if p]))
            elif len(parts) == 2:
                entries.append((parts[0], parts[1]))
            else:
                raise ValueError(f"{parts[0]}: нужна строка ключ и значение")
    return entries


def _set(engine, game, changes_path):
    rows = {row[0]: row for row in _rows(engine)}
    names = None
    mod, switches, ops = {}, {}, {}
    targets = {"mod": mod, "switch": switches, "ops": ops}
    for key, text in _read_changes(changes_path):
        if key == "names":
            names = text
            continue
        row = rows.get(key)
        if row is None:
            raise ValueError(f"неизвестный ключ {key}")
        _, kind, _, _, _, section, name = row
        value = _value(kind, text, key)
        # The patch takes some numbers only in its own steps (4.07 with step 0.1 is rejected).
        step = engine.OFFLINE_FIELDS.get(name, {}).get("step") if section == "mod" else None
        if step and kind in ("int", "float"):
            value = round(value / step) * step
            value = int(round(value)) if kind == "int" else round(value, 6)
        targets[section][name] = value
    config = {}
    if switches:
        mod["bots_switches"] = switches
    if mod:
        config["mod_config"] = mod
    if ops:
        config["operations"] = ops
    if names is not None:
        config["bot_names"] = names
    result = engine.deploy_to_game_dir(config, game, {"alpha_solo": True, "copy_proxy_dll": False,
                                                      "write_mod_config": True})
    written = [_clean(item) for item in result["written"]]
    return ["\t".join(["ok"] + written)]


def _with_cryptbase(engine, game):
    """Frosty's CryptBase.dll must lie next to the exe, or the game rejects -dataPath "ModData/..." and asks to be
    started from Steam/EA. The patch makes its server and client folders itself, so the file is put there just
    before each start: engine._launch_alpha is the one place both starts go through."""
    original = engine._launch_alpha

    def launch(exe, args, mode, **kwargs):
        source = Path(game) / "CryptBase.dll"
        target = Path(exe).parent / "CryptBase.dll"
        if source.is_file() and (not target.is_file() or target.stat().st_size != source.stat().st_size
                                 or int(target.stat().st_mtime) != int(source.stat().st_mtime)):
            shutil.copy2(source, target)
        return original(exe, _server_ip_first(args), mode, **kwargs)

    engine._launch_alpha = launch


def _server_ip_first(args):
    """The patch's dinput8.dll (0.8.0) checks the -dataPath value for ':' up to the end of the whole command line, so
    "-dataPath "ModData/X" -Client.ServerIp 127.0.0.1:25200" is rejected and the game falls back to the EA app.
    The order of the keys does not matter to the game: the address goes first."""
    match = re.search(r"\s*(-Client\.ServerIp\s+\S+)", args)
    if not match or "-dataPath" not in args or args.index("-dataPath") > match.start():
        return args
    rest = (args[:match.start()] + args[match.end():]).strip()
    return (match.group(1) + " " + rest).strip()


def _server(engine, game, profile_set):
    _with_cryptbase(engine, game)
    engine.install_alpha_server(game)
    # The console sends the server's saved settings back with the launch; an empty config would reset them to defaults.
    config = engine.load_game_config(game, server=True)["config"]
    result = engine.deploy_and_launch(config, game, {"headless": True, "alpha_server": True}, profile="custom:" + profile_set)
    return ["\t".join(["ok", _clean(result.get("arguments", ""))])]


def _join_local(engine, game, profile_set):
    from gui.server import join_friend
    _with_cryptbase(engine, game)
    # The console passes the game folder as a resolved Path: join_friend joins paths with "/".
    join_friend(Path(game).resolve(), None, "custom:" + profile_set, local=True)
    return ["ok"]


MODES = ("get", "set", "server", "join-local")


def main(argv):
    if len(argv) < 4 or argv[2] not in MODES or len(argv) != (4 if argv[2] == "get" else 5):
        sys.stderr.write("usage: aipatch.py <пакет> <игра> get <out> | set <changes> <out> | server <набор> <out> | join-local <набор> <out>\n")
        return 2
    package, game, mode, out = argv[0], argv[1], argv[2], argv[-1]
    try:
        engine = _load_engine(package)
        if not os.path.isfile(os.path.join(game, engine.ALPHA_SOLO, engine.SOLO_MARKER)):
            _write(out, ["error\tAI patch is not installed"])
            return 1
        if mode == "get":
            lines = _get(engine, game, package)
        elif mode == "set":
            lines = _set(engine, game, argv[3])
        elif mode == "server":
            lines = _server(engine, game, argv[3])
        else:
            lines = _join_local(engine, game, argv[3])
        _write(out, lines)
        return 0
    except Exception as exc:
        _write(out, ["error\t" + _clean(str(exc) or type(exc).__name__)])
        return 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
