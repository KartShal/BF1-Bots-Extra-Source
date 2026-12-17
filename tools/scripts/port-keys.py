"""Turns the ported weapons of the mod (they replace game weapons) into the files of separate new weapons.

Usage: python -I port-keys.py <src.fbmod without the maps> <port-weapons.txt> <out.fbmod> <title> <liblz4.dll>
  port-weapons.txt   the same file as for ant-slots.py: in each blueprint the donor's animation keys become the new ones
                     and the parts tied to the donor's unlock (the optic in first person) are tied to the new unlock
The changed game unlocks are left out, so the original weapons stay as they are. The new unlocks come from ExportPortWeapon.exe.
Everything else is copied byte for byte. The file format: extract-port.py, docs/PORTED-WEAPONS.md.
"""
import ctypes, hashlib, struct, sys, uuid


def cstr(d, p):
    e = d.index(b'\0', p)
    return d[p:e], e + 1


def records(d):
    p = 24
    p += 1 + d[p] + 4
    for _ in range(5):
        _s, p = cstr(d, p)
    p += 1
    out = []
    at = p + 4
    for _ in range(struct.unpack_from('<i', d, p)[0]):
        start, t, idx = at, d[at], struct.unpack_from('<i', d, at + 1)[0]
        name, at = cstr(d, at + 5)
        sha_at = None
        if t == 0:
            at += 4
        elif t == 4:
            _s, at = cstr(d, at + 4)
            at += 4
        else:
            if idx != -1:
                sha_at = at - start
                _u, at = cstr(d, at + 33)
            at += 4 + 4 * struct.unpack_from('<i', d, at)[0]
            if idx != -1 and t == 2:
                at += 12
                at += 4 + struct.unpack_from('<i', d, at)[0]
            elif t == 3:
                at += 24
        out.append((t, idx, name.decode(), bytes(d[start:at]), sha_at))
    assert at == len(d)
    return out


def unpack(lz4, b):
    out, p = [], 0
    while p < len(b):
        size, code, low = struct.unpack_from('>IHH', b, p)
        n = low | (code & 15) << 16
        part = b[p + 8:p + 8 + n]
        p += 8 + n
        if code & 0xfff0 == 0x70:
            out.append(part)
        else:
            assert code & 0xfff0 == 0x970, hex(code)
            room = ctypes.create_string_buffer(size)
            assert lz4.LZ4_decompress_safe(part, room, n, size) == size
            out.append(room.raw)
    return b''.join(out)


def pack(plain):
    out = []
    for p in range(0, len(plain), 0x10000):
        b = plain[p:p + 0x10000]
        out.append(struct.pack('>IHH', len(b), 0x70 | len(b) >> 16, len(b) & 0xffff) + b)
    return b''.join(out)


def root_guid(plain):
    """The root object's guid: the first 16 bytes of the data, right after the strings."""
    at = struct.unpack_from('<I', plain, 4)[0] + struct.unpack_from('<I', plain, 28)[0]
    return plain[at:at + 16]


def main():
    src, spec, target, title, dll = sys.argv[1:6]
    lz4 = ctypes.CDLL(dll)
    blueprints, unlocks, owners, parts = {}, {}, {}, {}
    for line in open(spec, encoding='utf-8'):
        f = line.split('#')[0].split()
        if f:
            blueprints[f[7].lower()] = [uuid.UUID(k + '-0000-000000000000').bytes_le for k in f[2:6]]
            # The same guid as in ExportPortWeapon.cs (UnlockRoot).
            unlocks[f[8].lower()] = (f[6], uuid.UUID(hashlib.md5(('bf1-extra/%s/unlock-root' % f[6]).encode()).hexdigest()).bytes_le)
    d = open(src, 'rb').read()
    table, count = struct.unpack_from('<q', d, 12)[0], struct.unpack_from('<i', d, 20)[0]
    data_at = table + 16 * count
    body, blobs, n, dropped, changed = bytearray(), [], 0, 0, 0
    for t, idx, name, rec, _sha in records(d[:table]):
        if t == 1 and name.lower() in unlocks:
            off, size = struct.unpack_from('<qq', d, table + 16 * idx)
            owners[root_guid(unpack(lz4, d[data_at + off:data_at + off + size]))] = unlocks[name.lower()]
    assert len(owners) == len(unlocks)
    for t, idx, name, rec, sha_at in records(d[:table]):
        if t == 1 and name.lower() in unlocks:
            dropped += 1
            continue
        rec = bytearray(rec)
        if idx != -1:
            off, size = struct.unpack_from('<qq', d, table + 16 * idx)
            blob = d[data_at + off:data_at + off + size]
            before = plain = unpack(lz4, blob) if t == 1 else b''
            for old, (gun, new) in owners.items():
                if old in plain:
                    parts.setdefault(gun, []).append((name, plain.count(old)))
                    plain = plain.replace(old, new)
            if t == 1 and name.lower() in blueprints:
                old1, old3, new1, new3 = blueprints[name.lower()]
                for old, new in ((old1, new1), (old3, new3)):
                    assert plain.count(old) == 1 and plain.count(new) == 0
                    plain = plain.replace(old, new)
                changed += 1
            if plain != before:
                blob = pack(plain)
                assert unpack(lz4, blob) == plain
                assert struct.unpack_from('<q', rec, sha_at + 20)[0] == len(plain)
                rec[sha_at:sha_at + 20] = hashlib.sha1(blob).digest()
            struct.pack_into('<i', rec, 1, len(blobs))
            blobs.append(blob)
        body += rec
        n += 1
    assert dropped == len(unlocks) and changed == len(blueprints), (dropped, changed)
    p = 24
    p += 1 + d[p] + 4
    head = bytearray(d[:p])
    for s in (title, 'Local BF1 offline project', 'Weapons', '0.1', "Files of the Seven Weapons mod by Resbeaconbot, as separate weapons. Not for distribution."):
        head += s.encode() + b'\0'
    head += b'\0' + struct.pack('<i', n) + body
    struct.pack_into('<q', head, 12, len(head))
    struct.pack_into('<i', head, 20, len(blobs))
    with open(target, 'wb') as o:
        o.write(head)
        off = 0
        for b in blobs:
            o.write(struct.pack('<qq', off, len(b)))
            off += len(b)
        for b in blobs:
            o.write(b)
    records(bytes(head))
    for gun, _new in unlocks.values():
        print('tied to the new unlock:', gun, ', '.join('%s x%d' % x for x in parts.get(gun, [])) or 'nothing')
    print('written', target, 'records', n, 'blobs', len(blobs))


main()
