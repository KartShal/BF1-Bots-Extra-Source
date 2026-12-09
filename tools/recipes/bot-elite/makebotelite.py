"""Test installer for elite bots (AI patch): own copy of the package installer, profile BF1_Test, only the patch's
BF1-Bot-Elite-Deploy.fbmod (never mixed with our elite classes or armor). Nothing is installed here."""
import os
import shutil

package = r'C:\Users\user\Desktop\Работа с документами\BF1-Bots-Extra\files'
test = r'C:\Users\user\Downloads\BF1-More-Vehicles\bot-elite-test'
mod = r'C:\Users\user\Downloads\BF1BOT-AI-v0.5.21\unpacked\BF1BOT-AI-Patch-v0.5.21-win-x64\Frosty\Mods\BF1-Bot-Elite-Deploy.fbmod'
launcher = r'C:\Users\user\Desktop\Работа с документами\BF1_test_bot_elite.bat'
pack = os.path.join(test, 'pack-run')
files = os.path.join(pack, 'files')
if os.path.isdir(pack):
    shutil.rmtree(pack)
os.makedirs(os.path.join(files, 'mods'))
for name in ('Apply.cs', 'install.ps1'):
    shutil.copy2(os.path.join(package, name), os.path.join(files, name))
# only the patch's mod: our own mods are not needed (and must not be mixed in for this test)
shutil.copy2(mod, os.path.join(files, 'mods'))
ai = os.path.join(test, '..', 'bot-elite-ai', 'pack', 'BF1-Elite-Bot-AI.fbmod')
shutil.copy2(ai, os.path.join(files, 'mods'))
shutil.copy2(os.path.join(os.path.dirname(ai), 'BF1-Elite-Bot-Flame-Ammo.fbmod'), os.path.join(files, 'mods'))

path = os.path.join(files, 'install.ps1')
text = open(path, encoding='utf-8-sig', newline='').read()


def swap(old, new):
    global text
    assert text.count(old) == 1, old
    text = text.replace(old, new)


swap("if ($Pack -notmatch '^BF1_Extra(_[a-z0-9]+)?$') { $Pack = 'BF1_Extra' }", "$Pack = 'BF1_Test'")
swap("# Sinai level files hold the final level, so this mod must stay last.",
     "$mods += 'BF1-Bot-Elite-Deploy.fbmod'; $mods += 'BF1-Elite-Bot-AI.fbmod'; $mods += 'BF1-Elite-Bot-Flame-Ammo.fbmod'\n# Sinai level files hold the final level, so this mod must stay last.")
swap("if ($Pack -eq 'BF1_Extra') { [IO.File]::WriteAllLines(", "if ($true) { [IO.File]::WriteAllLines(")
open(path, 'w', encoding='utf-8-sig', newline='').write(text)

menu = dict(line.strip().split('=', 1) for line in open(os.path.join(package, 'menu.ini'), encoding='utf-8-sig') if '=' in line)
flags = '-Ammo n -Cooldown n -Kits n -Respawn y -Elite n -Armor n -Sinai 0 -Score 1'
run = r'''$here = Join-Path $PSScriptRoot 'pack-run'
$arguments = '-NoProfile -ExecutionPolicy Bypass -File "' + $here + '\files\install.ps1" -Lang ru -Game "GAME" -Frosty "FROSTY" FLAGS -Hold'
$install = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList $arguments
if ($install.ExitCode -eq 0) { Start-Process -FilePath "$here\2-play.bat" }
'''
run = run.replace('GAME', menu['game']).replace('FROSTY', menu['frosty']).replace('FLAGS', flags)
open(os.path.join(test, 'run.ps1'), 'w', encoding='utf-8-sig', newline='\r\n').write(run)
bat = '@echo off\r\npowershell -NoProfile -ExecutionPolicy Bypass -File "' + os.path.join(test, 'run.ps1') + '"\r\n'
open(launcher, 'w', encoding='ascii', newline='').write(bat)
print(flags)
