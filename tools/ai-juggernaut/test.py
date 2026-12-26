"""Runs the kit choice of the patched dinput8.dll on made-up teams in this process. The game is not needed.

Usage: python test.py <patched.dll> [the original 0.8.1 file, to see that it never picks the new kit]
Addresses are those of 0.8.1, see juggernaut.S and patch.py.
"""
import ctypes as c
import os
import shutil
import struct
import sys
import tempfile
from pathlib import Path

CHOOSE, SEATS, HUMAN, FILE_NAME, IS_SERVER, GUEST_TEAMS = 0x11340, 0x8E440, 0x89A50, 0x8E7E0, 0x9E839, 0x8995C
TLS_INDEX, TLS_BUILD, CURSOR = 0x4BEE0, 0x5298, 0xF0E90
KITS = "Assault Medic Support Scout Tanker Pilot AntiTank Flamethrower Sentry Cavalry Raider Runner Juggernaut Juggerbot".split()
PICKED = 0x100
RELEASE, SPAWNED, AFTER_SPAWNED, SET_ROLE = 0x5EF0, 0x28DF9, 0x28E04, 0x89BD0
LOOKED, NOT_OUT, KEPT_ON, LOG = 0x280DF, 0x280E5, 0x28128, 0x5990
MARK, NET_STATE, CLASS_FIELD = 0xE70E10 - 0xCF8490, 0x1CB0, 0x80     # the game's "this field changed", from its "set the class"
BOT_MOD, IS_V051, IS_ALPHA5, BOT_COUNT, BOT_LIST = 0x12A288, 0x9E83A, 0x9E83B, 0x74FE660, 0x7522050
ROLE = 0x11A8
keep = []


def memory(size):
    block = c.create_string_buffer(size + 16)
    keep.append(block)
    return (c.addressof(block) + 15) & ~15


def put(address, form, *values):
    raw = struct.pack("<" + form, *values)
    c.memmove(address, raw, len(raw))


def listed(items):                      # a game array: the count lies 4 bytes before the first item
    block = memory(16 + 8 * len(items)) + 16
    put(block - 4, "I", len(items))
    put(block, f"{len(items)}Q", *items)
    return block


def text(value):
    block = memory(len(value) + 1)
    put(block, f"{len(value)}s", value.encode())
    return block


def kit(name):
    asset, group, first = memory(0x100), memory(0x40), memory(0x40)
    put(asset + 0x10, "Q", text("Gameplay/Kits/" + name))
    put(asset + 0x30, "Q", group)
    put(group + 0x10, "Q", listed([first]))
    put(first + 0x20, "Q", listed([asset]))
    return asset


def thread_block():
    info = (c.c_uint64 * 6)()
    query = c.WinDLL("ntdll").NtQueryInformationThread
    query.argtypes = [c.c_void_p, c.c_int, c.c_void_p, c.c_ulong, c.c_void_p]
    if query(c.c_void_p(-2), 0, info, 48, None):
        raise SystemExit("no thread block")
    return info[1]


class Patch:
    def __init__(self, source, folder):
        self.folder = Path(folder)
        copy = Path(tempfile.mkdtemp(dir=folder), "test.dll")
        shutil.copyfile(source, copy)
        self.dll = c.WinDLL(str(copy))
        self.base = self.dll._handle
        self.settings = self.folder / "settings.ini"
        name = str(self.settings).encode("utf-16le") + b"\0\0"
        c.memmove(self.base + FILE_NAME, name, len(name))
        slots = c.c_uint64.from_address(thread_block() + 0x58).value
        index = c.c_uint32.from_address(self.base + TLS_INDEX).value
        self.build = c.c_uint64.from_address(slots + 8 * index).value + TLS_BUILD
        self.choose = c.CFUNCTYPE(c.c_uint32, c.c_uint64, c.c_uint32, c.c_uint64, c.c_uint32)(self.base + CHOOSE)
        self.time = 0

    def set(self, **values):
        self.settings.write_text("[OfflineAI]\nEliteBots=1\nElitePerTeam=8\nEliteCooldown=0\n"
                                 + "".join(f"{k}={v}\n" for k, v in values.items()), "utf-8")
        self.time += 10
        os.utime(self.settings, (1_700_000_000 + self.time,) * 2)
        c.windll.kernel32.Sleep(1050)   # the patch looks at the file once a second

    def pick(self, side, human=None, others=(), server=None, first=0):
        rows = listed([kit("GER" + k) for k in KITS])
        player, person, build = memory(0x2000), memory(0x2000), memory(64)
        put(player + 0x38, "Q", 0x4246314400000000 + 4)
        put(player + 0x1C34, "I", side + 1)
        put(person + 0x1C34, "I", 0 if human is None else human + 1)
        put(self.base + HUMAN, "Q", 0 if human is None else person)
        put(self.base + IS_SERVER, "B", server is not None)
        put(self.base + GUEST_TEAMS, "I", server or 0)
        put(self.base + CURSOR, "2I", first, first)
        c.memset(self.base + SEATS, 0, 2 * 8 * 56)
        seats = self.base + SEATS + side * 8 * 56
        put(seats, "QQQQIIQQ", player, 0, 0, 0, 3, 0, 2**62, 0)
        for i, kind in enumerate(others, 1):
            put(seats + 56 * i, "QQQQIIQQ", person, person, 0, 0, 100 + i, kind, 2**62, 0)
        put(build, "QQQQII", player, 0, 0, 0, 3, 0)
        put(self.build, "Q", build)
        result = self.choose(player, 3, rows, 0)
        put(self.build, "Q", 0)
        put(self.base + IS_SERVER, "B", 0)
        return KITS[result & 255] if result & PICKED else "ordinary"

    def roles(self, elite=True, same_bot=True, changed=False, looks=(), health=100.0):
        """The role of a bot before it comes out, while it is out, and after its seat is released.
        looks: before each look at the seat something gives the bot this role ("same": nothing does)."""
        kernel = c.windll.kernel32
        kernel.VirtualAlloc.restype = c.c_uint64
        kernel.VirtualAlloc.argtypes = [c.c_uint64, c.c_uint64, c.c_uint32, c.c_uint32]
        kernel.VirtualProtect.argtypes = [c.c_uint64, c.c_uint64, c.c_uint32, c.c_void_p]
        mod = kernel.VirtualAlloc(0, 0x7600000, 0x3000, 4)
        player, ordinary, kit, third, seat = memory(0x2000), memory(0x100), memory(0x100), memory(0x100), memory(56)
        body, life = memory(0x300), memory(0x40)
        names = {ordinary: "ordinary", kit: "elite", third: "other", 0: "none"}
        kinds = {name: value for value, name in names.items()}
        put(kit + 0x58, "I", 1)
        put(third + 0x58, "I", 1)
        put(body + 0x210, "Q", life)
        put(life + 0x20, "f", health)
        self.log, self.marks, sets = [], [], []

        def role():
            return names[c.c_uint64.from_address(player + ROLE).value]

        def swap(who, value):
            put(who + ROLE, "Q", value)
            sets.append(who)

        # The two functions of the game, as far from each other as they are there.
        game = kernel.VirtualAlloc(0, MARK + 64, 0x3000, 0x40)
        calls = [c.CFUNCTYPE(None, c.c_uint64, c.c_uint64)(swap),
                 c.CFUNCTYPE(None, c.c_uint64, c.c_uint32)(lambda state, bits: self.marks.append((state - player, bits))),
                 c.CFUNCTYPE(None, c.c_char_p, c.c_uint32, c.c_uint32, c.c_uint32)(
                     lambda form, *values: self.log.append(form.decode() % values[:form.count(b"%")] if b"%s" not in form else ""))]

        def jump(call):
            return b"\x48\xb8" + struct.pack("<Q", c.cast(call, c.c_void_p).value) + b"\xff\xe0"

        c.memmove(game, jump(calls[0]), 12)
        c.memmove(game + MARK, jump(calls[1]), 12)
        put(self.base + SET_ROLE, "Q", game)
        put(self.base + BOT_MOD, "Q", mod)
        put(self.base + IS_V051, "BB", 1, 1)
        put(player + 0x38, "Q", 0x4246314400000000 + 4)
        put(player + ROLE, "Q", ordinary)
        put(mod + BOT_COUNT, "I", 10)
        put(mod + BOT_LIST + 3 * 8, "Q", player if same_bot else third)
        put(seat, "QQQQIIQBB", player, kit, 0, body, 3, 0, 12345, 1, 0)
        # The code around "spawned" and "looked" needs a whole match, so only the jumps run: the places they return to become returns.
        back = bytes.fromhex("4881c4000200005bc3")
        old, kept = c.c_uint32(), {}
        for place, code in ((AFTER_SPAWNED, back), (NOT_OUT, back), (KEPT_ON, back), (LOG, jump(calls[2]))):
            kept[place] = c.string_at(self.base + place, len(code))
            if not kernel.VirtualProtect(self.base + place, len(code), 0x40, c.byref(old)):
                raise SystemExit("cannot prepare the test copy")
            c.memmove(self.base + place, code, len(code))

        def run(place):
            call = kernel.VirtualAlloc(0, 4096, 0x3000, 0x40)
            c.memmove(call, bytes.fromhex("534889cb4881ec0002000048b8") + struct.pack("<Q", self.base + place) + b"\xff\xe0", 23)
            c.CFUNCTYPE(None, c.c_uint64)(call)(seat)

        seen = [role()]
        if elite:
            run(SPAWNED)
            seen.append(role())
        for given in looks:
            if given != "same":
                put(player + ROLE, "Q", kinds[given])
            run(LOOKED)
            seen.append(role())
        if changed:
            put(player + ROLE, "Q", third)
        c.CFUNCTYPE(None, c.c_uint64, c.c_uint64, c.c_char_p)(self.base + RELEASE)(seat, 1000, b"left")
        seen.append(role())
        for place, code in kept.items():
            c.memmove(self.base + place, code, len(code))
        put(self.base + IS_V051, "BB", 0, 0)
        kernel.VirtualFree(c.c_uint64(mod), 0, 0x8000)
        empty = c.string_at(seat, 40) == bytes(40) and c.string_at(seat + 48, 8) == bytes(8) and c.c_uint64.from_address(seat + 40).value >= (1000 if elite else 0)
        told = self.marks == [(NET_STATE, CLASS_FIELD)] * len(sets)
        return seen + ([] if empty else ["the seat was not cleared"]) + ([] if told else ["the players were not told"])

    def round(self, side, human):
        return sorted({self.pick(side, human, first=k) for k in range(6)})


def check(what, got, want):
    print(("ok   " if got == want else "FAIL ") + f"{what}: {got}" + ("" if got == want else f", expected {want}"))
    return got == want


def main():
    if len(sys.argv) not in (2, 3):
        raise SystemExit(__doc__)
    old = ["AntiTank", "Flamethrower", "Raider", "Runner", "Sentry"]
    folder = tempfile.mkdtemp()
    p, good = Patch(sys.argv[1], folder), []
    p.set(EliteMask=32)
    good.append(check("enemy team", p.pick(1, human=0), "Juggerbot"))
    good.append(check("enemy team, other side", p.pick(0, human=1), "Juggerbot"))
    good.append(check("the player's team", p.pick(0, human=0), "ordinary"))
    good.append(check("no player yet", p.pick(1), "ordinary"))
    good.append(check("one is out already", p.pick(1, human=0, others=[5]), "ordinary"))
    good.append(check("other elites do not count", p.pick(1, human=0, others=[0, 1, 2]), "Juggerbot"))
    good.append(check("server, people on team 1", [p.pick(s, server=2) for s in (0, 1)], ["ordinary", "Juggerbot"]))
    p.set(EliteMask=32, JuggernautPerTeam=3)
    good.append(check("three per team, two are out", p.pick(1, human=0, others=[5, 5]), "Juggerbot"))
    good.append(check("three per team, three are out", p.pick(1, human=0, others=[5, 5, 5]), "ordinary"))
    p.set(EliteMask=32, JuggernautEnemyOnly=0)
    good.append(check("both teams", [p.pick(s, human=0) for s in (0, 1)], ["Juggerbot"] * 2))
    p.set(EliteMask=63, JuggernautPerTeam=0)
    good.append(check("switched off", p.round(1, 0), old))
    p.set(EliteMask=63)
    good.append(check("all types, enemy team", p.round(1, 0), sorted(old + ["Juggerbot"])))
    good.append(check("all types, the player's team", p.round(0, 0), old))
    p.set(EliteMask=31)
    good.append(check("type switched off", p.round(1, 0), old))
    good.append(check("role: out, then dead", p.roles(), ["ordinary", "elite", "ordinary"]))
    good.append(check("the log at the end", p.log[-1], "test5 elite bot=3 class_at_end=1 lost=0"))
    good.append(check("role: it never came out", p.roles(elite=False), ["ordinary", "ordinary"]))
    good.append(check("role: the game changed it", p.roles(changed=True), ["ordinary", "elite", "other"]))
    good.append(check("role: the bot is gone", p.roles(same_bot=False), ["ordinary", "elite", "elite"]))
    good.append(check("look: nothing happened", [p.roles(looks=["same"] * 2), len(p.marks)], [["ordinary"] + ["elite"] * 3 + ["ordinary"], 2]))
    good.append(check("look: not out yet", [p.roles(elite=False, looks=["same"]), len(p.marks)], [["ordinary"] * 3, 0]))
    good.append(check("look: the class was lost", p.roles(looks=["ordinary"] * 5), ["ordinary"] + ["elite"] * 6 + ["ordinary"]))
    good.append(check("the log of it", [p.log.count("test5 elite bot=3 stage=class_lost"), p.log[-1]], [3, "test5 elite bot=3 class_at_end=1 lost=3"]))
    good.append(check("look: another elite kit", p.roles(looks=["other"]), ["ordinary", "elite", "other", "other"]))
    good.append(check("look: a dead bot", p.roles(looks=["ordinary"], health=0.0), ["ordinary", "elite", "ordinary", "ordinary"]))
    good.append(check("look: no class at all", p.roles(looks=["none"]), ["ordinary", "elite", "none", "none"]))
    if len(sys.argv) == 3:
        q = Patch(sys.argv[2], folder)
        q.set(EliteMask=63)
        good.append(check("the original file", q.round(1, 0), old))
    print("juggernaut test " + ("ok" if all(good) else "FAILED"))
    return 0 if all(good) else 1


if __name__ == "__main__":
    sys.exit(main())
