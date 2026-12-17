"""Leaves the maps' animation files (*_win32_antstate under /levels/) out of a .fbmod; everything else is copied byte for byte.

Usage: python -I strip-maps.py <full.fbmod> <out.fbmod>
The maps then come from the .anim file: AntMaps.exe @pack (made from the full mod) and @apply (after Frosty).
"""
import struct, sys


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


def main():
    src, target = sys.argv[1:3]
    with open(src, 'rb') as f, open(target, 'wb') as o:
        h = f.read(24)
        table, count = struct.unpack_from('<q', h, 12)[0], struct.unpack_from('<i', h, 20)[0]
        f.seek(0)
        head = f.read(table)
        places = f.read(16 * count)
        data_at = table + 16 * count
        body, keep, n, left = bytearray(), [], 0, 0
        for t, idx, name, rec, _sha in records(head):
            if t == 2 and '/levels/' in name.lower() and name.lower().endswith('_win32_antstate'):
                left += 1
                continue
            rec = bytearray(rec)
            if idx != -1:
                struct.pack_into('<i', rec, 1, len(keep))
                keep.append(struct.unpack_from('<qq', places, 16 * idx))
            body += rec
            n += 1
        p = 24
        p += 1 + head[p] + 4
        for _ in range(5):
            _s, p = cstr(head, p)
        new = bytearray(head[:p + 1]) + struct.pack('<i', n) + body
        struct.pack_into('<q', new, 12, len(new))
        struct.pack_into('<i', new, 20, len(keep))
        records(bytes(new))
        o.write(new)
        off = 0
        for _, size in keep:
            o.write(struct.pack('<qq', off, size))
            off += size
        for at, size in keep:
            f.seek(data_at + at)
            o.write(f.read(size))
    print('written', target, 'records', n, 'map files left out', left)


main()
