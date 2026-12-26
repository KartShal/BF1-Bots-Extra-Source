"""Adds a separate Juggernaut class for bots to dinput8.dll of the AI patch 0.8.1.

Usage: python patch.py <dinput8.dll 0.8.1> <out.dll> [gcc.exe]
The file is checked by SHA-256, and every replaced byte is compared with the expected one. Needs gcc and objcopy (MSYS2).
The kits are named Gameplay/Kits/<side>Juggerbot and come with BF1-Bots-Extra/files/Juggernaut.cs.
"""
import hashlib
import os
import struct
import subprocess
import sys
import tempfile
from pathlib import Path

SOURCE = "790df3a10da4394043b0b6e9a0e934f4fe238de3cc6eef7d097e65b240975367"
CODE = 0x226000                     # the added code: a new section after the last one
GCC = r"C:\msys64\ucrt64\bin\gcc.exe"


def assemble(gcc):
    env = dict(os.environ, PATH=str(Path(gcc).parent) + os.pathsep + os.environ["PATH"])    # gcc needs its own DLLs
    with tempfile.TemporaryDirectory() as folder:
        obj, blob = Path(folder, "j.o"), Path(folder, "j.bin")
        subprocess.run([gcc, "-c", str(Path(__file__).with_name("juggernaut.S")), "-o", str(obj)], check=True, env=env)
        dump = subprocess.run([str(Path(gcc).with_name("objdump.exe")), "-r", str(obj)], check=True, capture_output=True, text=True, env=env)
        if "RELOCATION RECORDS FOR [.text]" in dump.stdout:
            raise SystemExit("the added code has unresolved addresses:\n" + dump.stdout)
        subprocess.run([str(Path(gcc).with_name("objcopy.exe")), "-O", "binary", "-j", ".text", str(obj), str(blob)], check=True, env=env)
        names = subprocess.run([str(Path(gcc).with_name("nm.exe")), str(obj)], check=True, capture_output=True, text=True, env=env)
        places = {row.split()[2]: int(row.split()[0], 16) for row in names.stdout.splitlines() if len(row.split()) == 3}
        return blob.read_bytes(), places


def main():
    if len(sys.argv) not in (3, 4):
        raise SystemExit(__doc__)
    data = bytearray(Path(sys.argv[1]).read_bytes())
    if hashlib.sha256(data).hexdigest() != SOURCE:
        raise SystemExit("this is not dinput8.dll of the AI patch 0.8.1")
    pe = struct.unpack_from("<I", data, 0x3C)[0]
    count, optional = struct.unpack_from("<H", data, pe + 6)[0], struct.unpack_from("<H", data, pe + 20)[0]
    base = struct.unpack_from("<Q", data, pe + 24 + 24)[0]
    table = pe + 24 + optional
    sections = [struct.unpack_from("<IIII", data, table + 40 * i + 8) for i in range(count)]

    def at(rva):
        for size, start, raw_size, raw in sections:
            if start <= rva < start + raw_size:
                return raw + rva - start
        raise SystemExit(f"no file place for {rva:#x}")

    def replace(rva, old, new):
        place = at(rva)
        if bytes(data[place:place + len(old)]) != old or len(old) != len(new):
            raise SystemExit(f"unexpected bytes at {rva:#x}")
        data[place:place + len(new)] = new

    code, places = assemble(sys.argv[3] if len(sys.argv) == 4 else GCC)
    # A new section for the code: its record goes after the last one, its bytes to the end of the file.
    file_step, memory_step = 0x200, 0x1000
    row = table + 40 * count
    size, start, raw_size, raw = sections[-1]
    image, headers = struct.unpack_from("<I", data, pe + 24 + 56)[0], struct.unpack_from("<I", data, pe + 24 + 60)[0]
    if image != CODE or raw + raw_size != len(data) or row + 40 > headers or any(data[row:row + 40]):
        raise SystemExit("no place for a new section")
    room = -(-len(code) // file_step) * file_step
    struct.pack_into("<8sIIIIIIHHI", data, row, b".jugg", len(code), CODE, room, len(data), 0, 0, 0, 0, 0x60000020)
    struct.pack_into("<H", data, pe + 6, count + 1)
    struct.pack_into("<I", data, pe + 24 + 56, CODE + -(-len(code) // memory_step) * memory_step)
    data += code.ljust(room, b"\0")

    # Kits on places 6..15 of the team's list instead of 6..11: the choice and the clean-up after an elite life.
    replace(0x1172F, bytes.fromhex("83fb0c"), bytes.fromhex("83fb10"))
    replace(0xCAEF, bytes.fromhex("83fe05"), bytes.fromhex("83fe09"))
    # Type 5: its name, and the MG 08/15 beside the Villar Perosa as its weapon (the second list of weapon names).
    replace(0x568BB, b"SentrySMG\0", b"Juggerbot\0")
    replace(0x56888, struct.pack("<Q", base + 0x56778), struct.pack("<Q", base + 0x56648))
    # The jumps to the added code: the choice of a kit, a bot that came out, and a seat that is released.
    for rva, old, name in ((0x117B2, "0fa3c70f8365ffffff", "start"), (0x28DF9, "c6433101488d0dcc670200", "spawned"), (0x280DF, "807b31007543", "looked"), (0x5F0B, "807b3100742f", "released")):
        before = bytes.fromhex(old)
        replace(rva, before, b"\xe9" + struct.pack("<i", CODE + places[name] - (rva + 5)) + b"\x90" * (len(before) - 5))

    struct.pack_into("<I", data, pe + 24 + 64, 0)
    total = 0
    for (word,) in struct.iter_unpack("<H", bytes(data) + b"\0" * (len(data) % 2)):
        total += word
        total = (total & 0xFFFF) + (total >> 16)
    struct.pack_into("<I", data, pe + 24 + 64, (total + (total >> 16) & 0xFFFF) + len(data))
    Path(sys.argv[2]).write_bytes(data)
    print(f"added {len(code)} bytes, sha256 {hashlib.sha256(data).hexdigest()}")


if __name__ == "__main__":
    main()
