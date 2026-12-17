"""Makes the public copy of the history: no author emails, no local user names, no personal files.

Usage: python -I public-source.py <repository> <new bare repository> <words.local.txt>
  words.local.txt   one word a line that must not be public (a Windows user name); it is replaced by "user". Not in git.
The result depends only on the history and the words, so the same commits get the same ids every time: later copies
are ordinary pushes. Then: git -C <new bare repository> push https://github.com/<account>/BF1-Bots-Extra-Source.git main
"""
import re
import subprocess
import sys

# The public identity of every author (GitHub's own no-reply address).
WHO = b'KartShal <186728016+KartShal@users.noreply.github.com>'
# Personal launchers, the memo for the second PC, old design pictures with local paths.
DROP = re.compile(rb'^"?(BF1_[^/]*\.(bat|reg)"?$|BF1-design-variants/|\\320\\227\\320\\220\\320\\237)')


def main():
    repo, target, words = sys.argv[1:4]
    hide = [w.strip().encode() for w in open(words, encoding='utf-8') if w.strip()]
    if not hide:
        sys.exit('no words to hide')
    hide = re.compile(b'|'.join(re.escape(w) for w in hide), re.I)
    subprocess.run(['git', 'init', '-q', '--bare', '-b', 'main', target], check=True)
    source = subprocess.Popen(['git', '-C', repo, 'fast-export', '--reencode=no', '--signed-tags=strip', 'main'], stdout=subprocess.PIPE)
    sink = subprocess.Popen(['git', '-C', target, 'fast-import', '--quiet', '--force'], stdin=subprocess.PIPE)
    read, write = source.stdout, sink.stdin.write
    dropped = 0
    while True:
        line = read.readline()
        if not line:
            break
        if line.startswith(b'data '):
            data = read.read(int(line[5:]))
            if b'\0' not in data:
                data = hide.sub(b'user', data)
            write(b'data %d\n' % len(data) + data)
        elif line.startswith((b'author ', b'committer ')):
            write(line.split(b' ', 1)[0] + b' ' + WHO + line[line.rindex(b'>') + 1:])
        elif line.startswith((b'M ', b'D ')):
            path = line.rstrip(b'\n').split(b' ', 3 if line[:1] == b'M' else 1)[-1]
            if DROP.match(path):
                dropped += 1
            else:
                write(line)
        else:
            write(line)
    sink.stdin.close()
    if source.wait() or sink.wait():
        sys.exit('git failed')
    # Every object that the new history reaches is read again.
    names = subprocess.run(['git', '-C', target, 'rev-list', '--objects', '--all'], capture_output=True, check=True).stdout.splitlines()
    reader = subprocess.Popen(['git', '-C', target, 'cat-file', '--batch'], stdin=subprocess.PIPE, stdout=subprocess.PIPE)
    bad = set()
    for item in names:
        reader.stdin.write(item.split()[0] + b'\n')
        reader.stdin.flush()
        kind, size = reader.stdout.readline().split()[1:3]
        data = reader.stdout.read(int(size) + 1)
        mails = set()
        if kind == b'commit':
            mails = {m for m in re.findall(rb'[\w.+-]+@[\w.-]+', data) if not m.endswith((b'@users.noreply.github.com', b'noreply@anthropic.com'))}
        if mails or re.search(rb'@(gmail|mail|yandex)\.', data) or hide.search(data):
            bad.add(item.decode('utf-8', 'replace'))
    print('objects', len(names), 'dropped file records', dropped)
    print('personal data:', sorted(bad) if bad else 'none')
    sys.exit(1 if bad else 0)


main()
