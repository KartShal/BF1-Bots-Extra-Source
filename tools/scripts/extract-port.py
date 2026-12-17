"""Cuts one weapon out of the Seven Weapons .fbmod (someone else's mod, kept for analysis, never put it in an archive).

Usage: python -I extract-port.py <src.fbmod> <plan.txt> <dbdir> <out.fbmod> <bundleName> <title> [extra RES name ... | --all <dropResRegex>]
  plan.txt  output of `ModDump.exe <run> <game> <src.fbmod> @plan <seedRegex>` (lines "E name", "R name", "C guid")
  dbdir     output of `ModDump.exe ... @dbout <keepPrefix> <dbdir>` (the two shared mesh databases without the other weapons)
  extra RES  whole RES of the mod to keep as they are, e.g. animations/antanimations/levels/mp/mp_amiens/mp_amiens_win32_antstate
  bundleName  e.g. win32/weapons/port_zk383_1p_bpb: records that list its hash are kept, and its own bundle record
The file format (Frosty 1.0.6.3, version 5) is worked out from the file itself, checked by parsing all 741 records to the data table.
"""
import struct, sys


def cstr(d, p):
    e = d.index(b'\0', p)
    return d[p:e].decode('utf8'), e + 1


def fnv1(s):
    h = 5381
    for c in s.lower().encode():
        h = ((h * 33) ^ c) & 0xffffffff
    return h


def parse(d):
    """-> (offset of the record count, records). A record: dict(start,end,type,idx,name,nb_pos,bundles,sha_pos)."""
    p = 24
    p += 1 + d[p]            # profile name
    p += 4                   # game version
    for _ in range(5):
        _s, p = cstr(d, p)
    count_pos = p + 1
    count = struct.unpack_from('<i', d, count_pos)[0]
    p = count_pos + 4
    recs = []
    for _ in range(count):
        r = {'start': p, 'type': d[p], 'idx': struct.unpack_from('<i', d, p + 1)[0]}
        p += 5
        r['name'], p = cstr(d, p)
        t, idx = r['type'], r['idx']
        r['bundles'] = ()
        if t == 0:
            p += 4
        elif t == 4:
            p += 4
            _s, p = cstr(d, p)
            p += 4
        else:
            if idx != -1:
                r['sha_pos'] = p
                p += 20 + 8 + 1 + 4
                _u, p = cstr(d, p)
            r['nb_pos'] = p
            nb = struct.unpack_from('<i', d, p)[0]
            p += 4
            r['bundles'] = struct.unpack_from('<%di' % nb, d, p)
            p += 4 * nb
            if idx != -1 and t == 2:
                p += 12
                p += 4 + struct.unpack_from('<i', d, p)[0]
            elif t == 3:
                p += 24
        r['end'] = p
        recs.append(r)
    return count_pos, recs


def main():
    src, plan, dbdir, out, bundle, title = sys.argv[1:7]
    import re
    keep_all = len(sys.argv) > 7 and sys.argv[7] == '--all'
    drop = re.compile(sys.argv[8], re.I) if keep_all else None
    extra_res = {x.lower() for x in sys.argv[7:]}
    zk = fnv1(bundle)
    zk_signed = zk - (1 << 32) if zk >= 1 << 31 else zk
    with open(src, 'rb') as f:
        head = f.read(24)
        table = struct.unpack_from('<q', head, 12)[0]
        count = struct.unpack_from('<i', head, 20)[0]
        f.seek(0)
        header = f.read(table)
        tab = f.read(16 * count)
        data_start = table + 16 * count
        count_pos, recs = parse(header)
        assert recs[-1]['end'] == table, 'records do not end at the data table'

        need = {'E': set(), 'R': set(), 'C': set()}
        for line in open(plan, encoding='utf-8-sig'):
            if line[:2] in ('E ', 'R ', 'C '):
                need[line[0]].add(line[2:].strip().lower())
        dbs = {}
        for n in range(2):
            name = open('%s/%d.name' % (dbdir, n)).read()
            dbs[name.lower()] = (open('%s/%d.blob' % (dbdir, n), 'rb').read(), bytes.fromhex(open('%s/%d.sha1' % (dbdir, n)).read()),
                                 int(open('%s/%d.size' % (dbdir, n)).read()))

        def has_zk(r):
            return zk_signed in r['bundles']

        keep = []
        for r in recs:
            t, name = r['type'], r['name'].lower()
            if keep_all:
                ok = not (t == 2 and drop.search(r['name']))
            elif t == 0:
                ok = True
            elif t == 4:
                ok = name == bundle.lower()
            elif has_zk(r):
                ok = True
            elif t == 1:
                ok = name in need['E'] or name in dbs or name.endswith('textures/shaders/accessoriespreset_3p')
            elif t == 2:
                ok = name in need['R'] or name in extra_res
            else:
                ok = name in need['C']
            if ok:
                keep.append(r)

        header_new = bytearray()
        blobs = []
        sha_of = {}
        body = bytearray()
        for r in keep:
            rec = bytearray(header[r['start']:r['end']])
            if r['type'] in (1, 2, 3) and r['idx'] != -1:
                off, size = struct.unpack_from('<qq', tab, 16 * r['idx'])
                f.seek(data_start + off)
                blob = f.read(size)
                if not keep_all and r['type'] == 1 and r['name'].lower() in dbs:
                    blob, sha, plain = dbs[r['name'].lower()]
                    sp = r['sha_pos'] - r['start']
                    rec[sp:sp + 20] = sha
                    rec[sp + 20:sp + 28] = struct.pack('<q', plain)
                blobs.append(blob)
                struct.pack_into('<i', rec, 1, len(blobs) - 1)
            elif not keep_all and r['type'] in (1, 2, 3) and len(r['bundles']) > 1 and has_zk(r):
                # a game asset added to the six weapon bundles: only this weapon's bundle exists in the new mod
                nb = r['nb_pos'] - r['start']
                tail = rec[nb + 4 + 4 * len(r['bundles']):]
                rec[nb:] = struct.pack('<ii', 1, zk_signed) + tail
            body += rec

        # header: everything up to the record count, with the details strings replaced, then the new count
        p = 24
        p += 1 + header[p]
        p += 4
        strings = []
        for _ in range(5):
            s, p = cstr(header, p)
            strings.append(s)
        strings[0] = title
        strings[1] = 'Local BF1 offline project'
        strings[3] = '0.1'
        strings[4] = 'Seven Weapons by Resbeaconbot, only the ZK-383 (replaces the Ribeyrolles). Cut out for analysis; not for distribution.'
        pre = bytearray(header[:24])
        pre += header[24:25 + header[24] + 4]
        for s in strings:
            pre += s.encode('utf8') + b'\0'
        pre += b'\0'
        pre += struct.pack('<i', len(keep))
        new_header = bytes(pre) + bytes(body)
        new_header_ba = bytearray(new_header)
        struct.pack_into('<q', new_header_ba, 12, len(new_header))
        struct.pack_into('<i', new_header_ba, 20, len(blobs))
        with open(out, 'wb') as o:
            o.write(new_header_ba)
            off = 0
            for b in blobs:
                o.write(struct.pack('<qq', off, len(b)))
                off += len(b)
            for b in blobs:
                o.write(b)
        print('kept %d of %d records, %d data blobs, %d bytes' % (len(keep), len(recs), len(blobs), len(new_header_ba) + 16 * len(blobs) + sum(len(b) for b in blobs)))


main()
