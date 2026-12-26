import getpass, hashlib, json, sys, os, zipfile

work = sys.argv[1]
src = os.path.join(work, 'BF1-Bots-Extra')
out = os.path.join(work, 'BF1-Bots-Extra.zip')

# Only the published files; everything the menu creates on this PC stays out.
names = ['README_EN.txt', 'README_ES.txt', 'START.bat', 'UNINSTALL.bat',
         'files/Apply.cs', 'files/FastProfile.cs', 'files/AntMaps.cs', 'files/install.ps1', 'files/Ui.cs', 'files/Menu.cs', 'files/Servers.cs',
         'files/Behaviour.cs', 'files/WeaponsMenu.cs', 'files/Weapons.cs', 'files/EditCache.cs', 'files/VehiclesMenu.cs', 'files/VehiclesCatalog.cs', 'files/Vehicles.cs', 'files/Juggernaut.cs',
         'files/AiPatch.cs', 'files/AiPatchFields.cs', 'files/Network.cs', 'files/Progress.cs', 'files/aipatch.py', 'files/uninstall.ps1', 'files/start.ps1', 'files/watchdog.ps1', 'files/patch.ps1']
# Frosty Mod Manager 1.0.6.3 files the installer uses (unchanged copies, see files/frosty/LICENSES.txt).
names += ['files/frosty/LICENSES.txt', 'files/frosty/FrostyControls.dll', 'files/frosty/FrostyCore.dll', 'files/frosty/FrostyHash.dll',
          'files/frosty/FrostyModSupport.dll', 'files/frosty/FrostySdk.dll', 'files/frosty/Plugins/FsLocalizationPlugin.dll',
          'files/frosty/Profiles/BF1SDK.dll', 'files/frosty/ThirdParty/CryptBase.dll', 'files/frosty/ThirdParty/liblz4.so.1.8.0.dll',
          'files/frosty/ThirdParty/Newtonsoft.Json.dll', 'files/frosty/ThirdParty/zlibwapi.dll']
names += sorted('files/mods/' + f for f in os.listdir(os.path.join(src, 'files', 'mods')) if f.endswith('.fbmod') and f not in ('BF1-Bots-Extra-Weapons.fbmod', 'BF1-Bot-Elite-Deploy.fbmod', 'BF1-Juggernaut.fbmod', 'BF1-Bots-Extra-Vehicles.fbmod',  # built on each PC: from weapons.txt / by the AI patch's own tool / from Juggernaut.cs by install.ps1 / from vehicles.txt by Vehicles.exe
                                                                           'BF1-SuperTank.fbmod', 'BF1-Behemoth-Start.fbmod', 'BF1-Campaign-Variants.fbmod', 'BF1-Medic-RifleGL.fbmod')  # trials the menu does not offer (SuperTank crashes the game)
                                                                   and not any(s in f for s in ('SevenWeapons', 'BF1-SW-', 'ZK383')))  # other people's mods and the ones cut from them: not published

# The AI patch with the Juggernaut (MIT, see LICENSE.txt there): exactly the files of its manifest, each one checked, and the manifest itself.
patch = os.path.join(src, 'files', 'aipatch')
if not os.path.isfile(os.path.join(patch, 'manifest.json')):
    raise SystemExit('no files/aipatch: make it with tools/ai-juggernaut/package.py')
with open(os.path.join(patch, 'manifest.json'), encoding='utf-8-sig') as f:
    listed = json.load(f)['files']
for n, digest in listed.items():
    with open(os.path.join(patch, *n.split('/')), 'rb') as f:
        if hashlib.sha256(f.read()).hexdigest() != digest.lower():
            raise SystemExit('files/aipatch/' + n + ' differs from its manifest')
names += ['files/aipatch/' + n for n in ['LICENSE.txt', 'manifest.json'] + sorted(listed)]

new = out + '.new'
with zipfile.ZipFile(new, 'w', zipfile.ZIP_DEFLATED) as z:
    for n in names:
        z.write(os.path.join(src, *n.split('/')), 'BF1-Bots-Extra/' + n)
os.replace(new, out)

z = zipfile.ZipFile(out)
print('entries', len(z.namelist()), 'mods', sum(n.endswith('.fbmod') for n in z.namelist()),
      'bytes', os.path.getsize(out), 'test', z.testzip())

words = [getpass.getuser(), 'Users\\User', 'Users/User', 'Работа с документами', 'Downloads\\']
found = []
for n in z.namelist():
    data = z.read(n)
    for w in words:
        for enc in ('utf-8', 'utf-16-le'):
            if w.encode(enc).lower() in data.lower():
                found.append((n, w))
print('personal strings:', found if found else 'none')
