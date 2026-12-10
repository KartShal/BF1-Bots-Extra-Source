# PreToolUse hook: keeps every model away from the bot mod's config.txt (EA email and password in
# plain text), its copies config.txt.*.bak and backup_before_ai_patch\config.txt.
# Read and Edit are already refused by the deny rules in settings.json; this covers shell commands
# and file searches, which those rules do not see.
import json
import re
import sys

SECRET = re.compile(r'config\.txt|backup_before_ai_patch', re.IGNORECASE)


def deny(reason):
    print(json.dumps({'hookSpecificOutput': {
        'hookEventName': 'PreToolUse',
        'permissionDecision': 'deny',
        'permissionDecisionReason': reason}}))
    sys.exit(0)


def main():
    data = json.load(sys.stdin)
    tool = data.get('tool_name', '')
    args = data.get('tool_input') or {}
    if tool in ('Bash', 'PowerShell'):
        command = str(args.get('command', ''))
        # git never sees these files (.gitignore), and commit messages may name them.
        if SECRET.search(command) and not re.match(r'\s*git\s', command):
            deny('CLAUDE.md: config.txt and its copies hold the EA login. Do not read, print or copy them.')
    elif tool in ('Grep', 'Glob'):
        text = ' '.join(str(args.get(k, '')) for k in ('path', 'pattern', 'glob'))
        if SECRET.search(text):
            deny('CLAUDE.md: config.txt and its copies hold the EA login. Do not search them.')


if __name__ == '__main__':
    main()
