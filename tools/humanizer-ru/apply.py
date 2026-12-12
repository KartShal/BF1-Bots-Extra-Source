"""Makes bf1-bot-humanizer speak Russian.

Usage: python -I apply.py <fork-folder> <out-folder>

Restores the fork's proxy sources (so it can be run again), hooks in code.patch with lang_mix.inc and
events_mix.inc, replaces every built-in phrase and conversation with Russian ones from chat_ru.txt in
the same number, and writes bf1bot_chat_corpus.txt, bf1bot_chat_world.txt and bf1bot_names.txt to
<out-folder>. Then build the proxy as usual (proxy/build.ps1) and copy the three files to the game folder.
"""
import collections
import os
import re
import shutil
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
fork, out = sys.argv[1], sys.argv[2]
STR = r'"(?:[^"\\]|\\.)*"'
problems = []


def original(path):
    return subprocess.check_output(['git', '-C', fork, 'show', 'HEAD:' + path]).decode('utf-8')


def current(path):
    with open(os.path.join(fork, path), 'rb') as f:
        return f.read().decode('utf-8').replace('\r\n', '\n')


subprocess.check_call(['git', '-C', fork, 'checkout', '-q', '--', 'proxy'])
subprocess.check_call(['git', '-C', fork, 'apply', '--whitespace=nowarn', os.path.join(HERE, 'code.patch')])
for name in ('lang_mix.inc', 'events_mix.inc', 'bot_traits.inc'):
    shutil.copyfile(os.path.join(HERE, name), os.path.join(fork, 'proxy', name))
shutil.copyfile(os.path.join(HERE, 'test_bot_traits.c'), os.path.join(fork, 'proxy', 'tests', 'bot_traits.c'))


def cstr(text):
    return '"' + text.replace('\\', '\\\\').replace('"', '\\"') + '"'


def too_long(text, limit):
    if len(text.encode('utf-8')) > limit:
        problems.append('too long (%d bytes, limit %d): %s' % (len(text.encode('utf-8')), limit, text))


# --- the Russian text ---
phrases, chains, section = collections.OrderedDict(), [], None
for line in open(os.path.join(HERE, 'chat_ru.txt'), encoding='utf-8-sig'):
    line = line.strip()
    if not line or line.startswith('#'):
        continue
    if line.startswith('[') and line.endswith(']') and line[1:-1].replace('_', '').isupper():
        section = line[1:-1]
        continue
    if section == 'CHAIN':
        chains.append([p.strip() for p in line.split('|') if p.strip()])
    else:
        phrases.setdefault(section, []).append(line)


def same(cat):
    return cat.replace('FAC_', 'FACTION_') if cat.startswith('FAC_') else cat


# --- the original phrases: built into the library and in the corpus file ---
director = current('proxy/chat_director.inc')
start = director.index('static const BuiltinChatLine chat_builtin[] = {')
end = director.index('\n};', start)
built = re.findall(r'\{CHAT_CAT_(\w+),\s*CHAT_CH_(\w+),\s*(\d),\s*' + STR + r'\}', director[start:end])
corpus = []
for line in original('patches/bf1bot_chat_corpus.txt').splitlines():
    if line.strip() and not line.lstrip().startswith('#') and line.count('|') >= 3:
        cat, channel, style, _ = [x.strip() for x in line.split('|', 3)]
        corpus.append((cat, channel, style))

# one slot per original phrase; calm Russian lines go to the calm slots, loud ones to the loud slots
slots = collections.OrderedDict()
for source, rows in (('built', built), ('corpus', corpus)):
    for index, (cat, channel, style) in enumerate(rows):
        slots.setdefault(same(cat), []).append((int(style), source, index, cat, channel))
text_for = {}
for cat, wanted in slots.items():
    have = phrases.get(cat, [])
    if len(have) != len(wanted):
        problems.append('%s: %d Russian lines for %d originals' % (cat, len(have), len(wanted)))
        continue
    for (style, source, index, _, _), text in zip(sorted(wanted, key=lambda s: s[0]), have):
        text_for[(source, index)] = text
for cat in phrases:
    if cat not in slots:
        problems.append('unknown section ' + cat)

# --- conversations ---
chain_start = director.index('static const ChatMemeChain chat_meme_chains[] = {')
chain_end = director.index('\n};', chain_start)
old_chains = re.findall(r'\{(\d),((?:\s*(?:' + STR + r'|NULL)\s*,?)+)\}', director[chain_start:chain_end])
if len(chains) != len(old_chains):
    problems.append('conversations: %d Russian for %d originals' % (len(chains), len(old_chains)))

if problems:
    sys.exit('\n'.join(problems))

# --- write ---
table = ['static const BuiltinChatLine chat_builtin[] = {']
for index, (cat, channel, style) in enumerate(built):
    text = text_for[('built', index)]
    too_long(text, 95)
    table.append('  {CHAT_CAT_%s, CHAT_CH_%s, %s, %s},' % (cat, channel, style, cstr(text)))

chain_table = ['static const ChatMemeChain chat_meme_chains[] = {']
spoken = 0
for (style, parts), russian in zip(old_chains, chains):
    slots_here = re.findall(STR + r'|NULL', parts)
    items = []
    for number, slot in enumerate(slots_here):
        if slot == 'NULL' or number >= len(russian):
            items.append('NULL')
        else:
            too_long(russian[number], 119)
            items.append(cstr(russian[number]))
            spoken += 1
    chain_table.append('  {%s, %s},' % (style, ', '.join(items)))

director = (director[:start] + '\n'.join(table) + director[end:chain_start]
            + '\n'.join(chain_table) + director[chain_end:])

routing = current('proxy/tactical_routing.inc')
replies = {
    '"[route] switched mode -> %s"': '"[route] режим: %s"',
    '"[mark] usage: !mark attack|defend <flag> <name> | !mark zone <avoid|hot|fast> <r> <name>"':
        '"[mark] формат: !mark attack|defend <флаг> <имя> | !mark zone <avoid|hot|fast> <r> <имя>"',
    '"[mark] saved routing experience for %s"': '"[mark] маршруты сохранены: %s"',
    '"[mark] reloaded tactics: scripts=%u zones=%u"': '"[mark] тактика перечитана: путей %u, зон %u"',
    '"[mark] need alive player position"': '"[mark] нужно быть живым"',
    '"[mark] route full (max %u wps / %u routes)"': '"[mark] маршрут полон (точек %u, путей %u)"',
    '"[mark] bad args. try: !mark attack B left_flank"': '"[mark] не понял. пример: !mark attack B left_flank"',
}
for old, new in replies.items():
    if routing.count(old) != 1:
        problems.append('reply not found once: ' + old)
    routing = routing.replace(old, new)

lines = ['# Русские фразы ботов (сделано tools/humanizer-ru/apply.py)']
for index, (cat, channel, style) in enumerate(corpus):
    text = text_for[('corpus', index)]
    too_long(text, 95)
    lines.append('%s | %s | %s | %s' % (cat, channel, style, text))

# the other languages, and Russian lines for the new events
section, world, events = None, [], 0
for line in open(os.path.join(HERE, 'world_chat.txt'), encoding='utf-8-sig'):
    line = line.strip()
    if not line or line.startswith('#'):
        continue
    header = re.fullmatch(r'\[([A-Z_]+) ([A-Z]{2})\]', line)
    if header:
        section = header.groups()
        continue
    cat, lang = section
    if cat == 'CHAIN':
        parts = [p.strip() for p in line.split('|') if p.strip()]
        for part in parts:
            too_long(part, 95)
        world.append('CHAIN | %s | %s' % (lang, ' | '.join(parts)))
    elif lang == 'RU':
        too_long(line, 95)
        lines.append('%s | TEAM | 1 | %s' % (cat, line))
        events += 1
    else:
        too_long(line, 95)
        world.append('%s | %s | %s' % (cat, lang, line))
english = {w.split(' | ')[0] for w in world if w.split(' | ')[1] == 'EN'}
missing = sorted(({same(c) for c in phrases if c != 'CHAIN'}) - english)
if missing:
    problems.append('no English lines for ' + ', '.join(missing))

names = [n.strip() for n in open(os.path.join(HERE, 'bot_names.txt'), encoding='utf-8-sig') if n.strip()]
nicks = [n for n in names if not re.fullmatch(r'#[A-Z]{2}', n)]
for name in nicks:
    too_long(name, 23)
duplicates = [n for n, c in collections.Counter(n.lower() for n in nicks).items() if c > 1]
if duplicates or len(nicks) > 255:
    problems.append('names: %d, duplicates %s' % (len(nicks), duplicates))

if problems:
    sys.exit('\n'.join(problems))


def write(path, text):
    with open(path, 'w', encoding='utf-8', newline='\n') as f:
        f.write(text)


os.makedirs(out, exist_ok=True)
write(os.path.join(fork, 'proxy', 'chat_director.inc'), director)
write(os.path.join(fork, 'proxy', 'tactical_routing.inc'), routing)
write(os.path.join(out, 'bf1bot_chat_corpus.txt'), '\n'.join(lines) + '\n')
write(os.path.join(out, 'bf1bot_chat_world.txt'), '\n'.join(world) + '\n')
write(os.path.join(out, 'bf1bot_names.txt'), '\n'.join(names) + '\n')
print('built-in %d, corpus %d, conversations %d (%d lines), total %d; names %d'
      % (len(built), len(corpus), len(chains), spoken, len(built) + len(corpus) + spoken, len(nicks)))
print('other languages: %d lines and conversations; new Russian event lines: %d' % (len(world), events))
