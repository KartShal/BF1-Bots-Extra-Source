"""Gives ported weapons their own number in the maps' animation files, so that the original weapons keep their animations.

Usage: python -I ant-slots.py <src.fbmod> <dir> <spec.txt> <out.fbmod>
  src.fbmod  the full mod with the maps (its records are the pattern for the new file)
  dir        output of `ModDump.exe ... @resout "levels/.*_win32_antstate$" <dir>` (<map>.game, <map>.mod)
             and frontend_win32_antstate.game (no .mod: the menu only gets the keys, pointing at the donor's records)
  spec.txt   one weapon per line: <name> <free number> <donor 1p key> <donor 3p key> <new 1p key> <new 3p key>   (keys as 8-4-4 hex)
The output holds only the animation files; AntMaps.exe @pack makes the small .anim from it. Format: docs/PORTED-WEAPONS.md.
Everything is checked by reading the result again: the donor's numbers are the game's, the new numbers are what the mod gave the donor.
"""
import hashlib, os, struct, sys, uuid

CHOOSER, STATE, ITEM, ROOT, WEAPON = '0b2447bd', '17061ca5', '49fa6dbf', 'c3ff937f', '562f166c'
FIRST_ID = 0x80002
KEYS_AT = 60
NUMBERS = 114
FRONT = 'animations/antanimations/levels/frontend/frontend_win32_antstate'


def sort_key(entry):
    """The game looks a key up by halving the table: it is sorted by all 8 bytes, each taken as signed (80..ff before 00..7f)."""
    return bytes(x ^ 0x80 for x in entry[:8])


def key_bytes(text):
    return uuid.UUID(text + '-0000-000000000000').bytes_le[:8]


class Ant:
    """An antstate file: header, key table, records (GD.DATAb), all read from the bytes."""
    def __init__(self, b):
        self.b = b
        self.head = struct.unpack_from('>15I', b, 0)
        n = self.head[14]
        assert n % 20 == 0
        self.keys = [b[q:q + 20] for q in range(KEYS_AT, KEYS_AT + n, 20)]
        order = [sort_key(k) for k in self.keys]
        assert order == sorted(order), 'the keys are not in order'
        self.strm = self.head[1] + 4
        assert b[self.strm:self.strm + 8] == b'GD.STRMb'
        assert struct.unpack_from('>I', b, self.strm + 8)[0] == len(b) - self.strm, 'stream length'
        p = b.index(b'GD.DATAb', self.strm)
        self.first = p
        self.recs = []
        while p < len(b):
            assert b[p:p + 8] == b'GD.DATAb', p
            n = struct.unpack_from('>I', b, p + 8)[0]
            self.recs.append((p, n))
            p += n
        assert p == len(b)
        assert self.head[3] == len(self.recs) + 1, 'record count'

    def type(self, i):
        p = self.recs[i][0]
        return self.b[p + 36:p + 40].hex()

    def words(self, i):
        p, n = self.recs[i]
        return struct.unpack_from('>%dI' % (n // 4), self.b, p)

    def bytes(self, i):
        p, n = self.recs[i]
        return self.b[p:p + n]

    def weapon_list(self):
        for i in range(len(self.recs)):
            if self.type(i) == ROOT and b'SpecificWeapon_EnumGamestate' in self.bytes(i):
                return i + FIRST_ID, self.words(i)[22]
        raise ValueError('no weapon list')

    def record_of_key(self, key):
        hit = [k for k in self.keys if k[:8] == key]
        assert len(hit) == 1, 'key ' + key.hex()
        return struct.unpack_from('<I', hit[0], 16)[0]

    def choosers(self, root):
        out = []
        for i in range(len(self.recs)):
            if self.type(i) != CHOOSER:
                continue
            w = self.words(i)
            if w[26] == root:
                assert w[12] == NUMBERS
                at = len(w) - 3 - 4 * NUMBERS
                assert not any(w[at + 4 * v + j] for v in range(NUMBERS) for j in (1, 2, 3))
                out.append((i, at, [w[at + 4 * v] for v in range(NUMBERS)]))
        return out


def renamed(rec, old, new):
    assert len(old) == len(new) and rec.count(old) == 1, (old, rec)
    return rec.replace(old, new)


def rebuild(ant, body, keys, added):
    """body: the file from the stream on (same length as ant's); keys: new key entries; added: new records."""
    table = list(ant.keys)
    for k in keys:
        assert all(x[:8] != k[:8] for x in table), 'key exists'
        at = sum(1 for x in table if sort_key(x) < sort_key(k))
        table.insert(at, k)
    extra = b''.join(added)
    grown = 20 * len(keys)
    head = list(ant.head)
    head[1] += grown
    head[14] += grown
    head[3] += len(added)
    head[4] += 8 * len(added)                    # the mod's author adds about 4 a record; a reserve, not a measure
    head[5] += len(extra) + 512 * len(added)     # the same rule as the author's
    body = bytearray(body)
    struct.pack_into('>I', body, 8, len(body) + len(extra))
    middle = ant.b[KEYS_AT + ant.head[14]:ant.strm]
    return struct.pack('>15I', *head) + b''.join(table) + middle + bytes(body) + extra


def entry(key, rec):
    return key + bytes(8) + struct.pack('<I', rec)


def split(game, mod, spec):
    g, m = Ant(game), Ant(mod)
    root, items = m.weapon_list()
    assert (root, items) == g.weapon_list()
    cg, cm = g.choosers(root), m.choosers(root)
    assert [c[0] for c in cg] == [c[0] for c in cm]
    number = {}                                  # item record -> number
    for i in range(len(m.recs)):
        if m.type(i) == ITEM and m.words(i)[22] == items:
            number[i + FIRST_ID] = m.words(i)[26]
    item = {v: r for r, v in number.items()}
    states = {i + FIRST_ID: number[m.words(i)[26]] for i in range(len(m.recs)) if m.type(i) == STATE and m.words(i)[22] == root}
    body = bytearray(m.b[m.strm:])
    for (i, at, a), (_, _, b) in zip(cg, cm):    # every number the game's own again
        for v in range(NUMBERS):
            struct.pack_into('>I', body, m.recs[i][0] - m.strm + 4 * (at + 4 * v), a[v])
    keys, added = [], []
    for name, free, d1, d3, n1, n3 in spec:
        r1, r3 = g.record_of_key(d1), g.record_of_key(d3)
        w1, w3 = g.words(r1 - FIRST_ID), g.words(r3 - FIRST_ID)
        assert g.type(r1 - FIRST_ID) == g.type(r3 - FIRST_ID) == WEAPON and w1[22] == r1 and w3[22] == r3 and w1[26] == w3[26]
        donor = states[w1[26]]
        assert free not in states.values(), 'number %d is taken' % free
        for (i, at, a), (_, _, b) in zip(cg, cm):
            struct.pack_into('>I', body, m.recs[i][0] - m.strm + 4 * (at + 4 * free), b[donor])
        next_id = FIRST_ID + len(m.recs) + len(added)
        st = bytearray(g.bytes(w1[26] - FIRST_ID))
        struct.pack_into('>I', st, 4 * 18, next_id)
        struct.pack_into('>I', st, 4 * 26, item[free])
        n = struct.unpack_from('>I', st, 48)[0] - 1
        old = bytes(st[4 * 30:4 * 30 + n])
        added.append(renamed(bytes(st), old, name.encode().ljust(n, b'_')[:n]))
        for r, w, key in ((r1, w1, n1), (r3, w3, n3)):
            rec = bytearray(g.bytes(r - FIRST_ID))
            struct.pack_into('>I', rec, 4 * 22, FIRST_ID + len(m.recs) + len(added))
            struct.pack_into('>I', rec, 4 * 26, next_id)
            keys.append(entry(key, FIRST_ID + len(m.recs) + len(added)))
            added.append(bytes(rec))
    out = rebuild(m, body, keys, added)
    check(g, m, Ant(out), root, spec, donor_numbers(g, states, spec))
    return out


def donor_numbers(g, states, spec):
    return [states[g.words(g.record_of_key(s[2]) - FIRST_ID)[26]] for s in spec]


def check(g, m, o, root, spec, donors):
    cg, cm, co = g.choosers(root), m.choosers(root), o.choosers(root)
    assert len(cg) == len(co) == 209
    for (_, _, a), (_, _, b), (_, _, c) in zip(cg, cm, co):
        free = {s[1]: d for s, d in zip(spec, donors)}
        for v in range(NUMBERS):
            assert c[v] == (b[free[v]] if v in free else a[v])
    changed = {c[0] for c in co}
    assert len(o.recs) == len(m.recs) + 3 * len(spec)
    for i in range(len(m.recs)):
        if i not in changed:
            assert o.bytes(i) == m.bytes(i)
    for s, d in zip(spec, donors):
        for old, new in ((s[2], s[4]), (s[3], s[5])):
            assert o.record_of_key(old) == g.record_of_key(old)
            w = o.words(o.record_of_key(new) - FIRST_ID)
            assert w[22] == o.record_of_key(new)
            state = o.words(w[26] - FIRST_ID)
            assert state[18] == w[26] and state[22] == root
            assert o.words(state[26] - FIRST_ID)[26] == s[1]


def front(game, spec):
    g = Ant(game)
    keys = []
    for _, _, d1, d3, n1, n3 in spec:
        keys += [entry(n1, g.record_of_key(d1)), entry(n3, g.record_of_key(d3))]
    out = rebuild(g, g.b[g.strm:], keys, [])
    Ant(out)
    return out


def cas(plain):
    """Stored without compression: blocks of 64 KB, u32 length, code 0x007n, u16 length (n: bits above 16)."""
    parts = []
    for p in range(0, len(plain), 0x10000):
        b = plain[p:p + 0x10000]
        parts.append(struct.pack('>IHH', len(b), 0x70 | len(b) >> 16, len(b) & 0xffff) + b)
    return b''.join(parts)


def cstr(d, p):
    e = d.index(b'\0', p)
    return d[p:e], e + 1


def map_records(head):
    """(the RES records of the maps, the embedded records: icon and pictures) of the source mod. Format: docs/PORTED-WEAPONS.md."""
    p = 24
    p += 1 + head[p] + 4
    for _ in range(5):
        _s, p = cstr(head, p)
    count_at = p + 1
    out, embedded = [], []
    p = count_at + 4
    for _ in range(struct.unpack_from('<i', head, count_at)[0]):
        start, t, idx = p, head[p], struct.unpack_from('<i', head, p + 1)[0]
        name, p = cstr(head, p + 5)
        if t == 0:
            p += 4
            embedded.append((idx, bytes(head[start:p])))
            continue
        if t == 4:
            _s, p = cstr(head, p + 4)
            p += 4
            continue
        sha_at = p
        if idx != -1:
            _u, p = cstr(head, p + 33)
        p += 4 + 4 * struct.unpack_from('<i', head, p)[0]
        if idx != -1 and t == 2:
            p += 12
            p += 4 + struct.unpack_from('<i', head, p)[0]
        elif t == 3:
            p += 24
        if t == 2 and idx != -1 and b'/levels/' in name and name.endswith(b'_win32_antstate'):
            out.append((name.decode(), bytes(head[start:p]), sha_at - start))
    return out, embedded


def main():
    src, folder, spec_file, target = sys.argv[1:5]
    spec = []
    for line in open(spec_file, encoding='utf-8'):
        f = line.split('#')[0].split()
        if f:
            spec.append((f[0], int(f[1])) + tuple(key_bytes(k) for k in f[2:6]))
    with open(src, 'rb') as f:
        h = f.read(24)
        table = struct.unpack_from('<q', h, 12)[0]
        f.seek(0)
        head = f.read(table)
        recs, embedded = map_records(head)
        places = f.read(16 * struct.unpack_from('<i', head, 20)[0])
        data_at = f.tell()
        pictures = []                            # Frosty does not open a mod without them
        for idx, rec in embedded:
            blob = b''
            if idx != -1:
                off, size = struct.unpack_from('<qq', places, 16 * idx)
                f.seek(data_at + off)
                blob = f.read(size)
            pictures.append((rec, blob, idx))
    p = 24
    p += 1 + head[p] + 4
    pre = bytearray(head[:p])
    for s in ('Animations', 'Local BF1 offline project', 'Weapons', '0.1', 'Only for AntMaps @pack; not for distribution.'):
        pre += s.encode() + b'\0'
    pre += b'\0'
    pre += struct.pack('<i', len(embedded) + len(recs) + 1)
    body, sizes = bytearray(), []
    with open(target + '.tmp', 'wb') as data:
        for rec, blob, idx in pictures:
            body += rec[:1] + struct.pack('<i', -1 if idx == -1 else len(sizes)) + rec[5:]
            if idx != -1:
                data.write(blob)
                sizes.append(len(blob))
        for name, rec, sha_at in recs + [(FRONT, recs[0][1], recs[0][2])]:
            short = name.rsplit('/', 1)[1]
            game = open(os.path.join(folder, short + '.game'), 'rb').read()
            if name == FRONT:
                plain = front(game, spec)
            else:
                plain = split(game, open(os.path.join(folder, short + '.mod'), 'rb').read(), spec)
            old_name = recs[0][0] if name == FRONT else name
            tail = bytearray(rec[sha_at:])
            tail[0:20] = hashlib.sha1(plain).digest()
            struct.pack_into('<q', tail, 20, len(plain))
            assert rec[5:5 + len(old_name)] == old_name.encode()
            body += b'\x02' + struct.pack('<i', len(sizes)) + name.encode() + b'\0' + tail
            blob = cas(plain)
            data.write(blob)
            sizes.append(len(blob))
            print(short, len(game), '->', len(plain), 'ok', flush=True)
    full = pre + body
    struct.pack_into('<q', full, 12, len(full))
    struct.pack_into('<i', full, 20, len(sizes))
    with open(target, 'wb') as o, open(target + '.tmp', 'rb') as data:
        o.write(full)
        off = 0
        for s in sizes:
            o.write(struct.pack('<qq', off, s))
            off += s
        while True:
            part = data.read(1 << 24)
            if not part:
                break
            o.write(part)
    os.remove(target + '.tmp')
    print('written', target, 'files', len(sizes))


main()
