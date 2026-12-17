# BF1 动画瘦身工具（AntMaps）

把 32 张地图的动画文件从模组里拿出来，只保存一份约 6 MB 的数据，安装时再用玩家自己的游戏文件生成。
以 Seven Weapons AllMaps 0.5.0 为例（已在游戏中测试，运行正常）：

| | 原来 | 之后 |
|---|---|---|
| 模组文件 | 4.89 GB | 219.5 MB + 6 MB（.anim） |
| 安装后的 ModData | 5.1 GB | 约 1.35 GB（再用 Windows 压缩约 0.9 GB） |

32 张地图的动画读回后与原模组逐字节一致。模型、贴图、音效没有改动。

测试环境：Frosty 1.0.6.3，游戏的 Steam 版本。压缩包里没有任何游戏文件，也没有你的模组文件。

## 原理

1. 每张地图的 `*_win32_antstate` 里，新增动画都追加在文件末尾（约 14 MB），各地图之间基本只有记录编号不同。
2. 模组里这些文件没有压缩（块类型 `0x0070`），占了 4.66 GB。
3. 所以 `.anim` 只保存一份尾部数据，加上每张地图的少量修正。
4. 安装时不写入完整文件，而是像游戏自己的 Patch 一样，在 `cas.cat` 里写入 base + delta 记录。

## 文件

- `AntMaps.cs`：主程序（打包、安装、检查）
- `strip-maps.py`：从 .fbmod 里去掉地图动画文件
- `slots/`：进阶内容，把武器做成“新武器”，不替换原版武器（见最后一节）

## 编译 AntMaps

把 `AntMaps.cs` 放进 Frosty Editor 的文件夹（里面有 `FrostyCore.dll`、`FrostySdk.dll`），在该文件夹打开 PowerShell：

```powershell
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
& "$fw\csc.exe" /nologo /target:exe /platform:x64 /out:AntMaps.exe /r:FrostyCore.dll /r:FrostySdk.dll /r:FrostyHash.dll /r:FrostyModSupport.dll /r:FrostyControls.dll /r:System.Core.dll /r:Microsoft.CSharp.dll /r:System.Xaml.dll "/r:$fw\System.IO.Compression.dll" "/r:$fw\WPF\WindowsBase.dll" "/r:$fw\WPF\PresentationCore.dll" "/r:$fw\WPF\PresentationFramework.dll" AntMaps.cs
```

## 作者：打包（只做一次）

下面的 `<Frosty>` 是 Frosty Editor 文件夹，`<游戏>` 是 Battlefield 1 文件夹（只读取，不修改）。

```powershell
.\AntMaps.exe <Frosty> <游戏> '@pack' 完整模组.fbmod weapons.anim
.\AntMaps.exe <Frosty> <游戏> '@test' 完整模组.fbmod weapons.anim
python -I strip-maps.py 完整模组.fbmod 小模组.fbmod
```

正常结果：`verified 32 of 32 maps`、`identical 32 of 32`、`map files left out 32`。
PowerShell 里 `'@pack'` 的引号不能省略。

发布时只需要 `小模组.fbmod`、`weapons.anim` 和 `AntMaps`。

## 玩家：安装

1. 先检查游戏版本是否匹配：`.\AntMaps.exe <Frosty> <游戏> '@ready' weapons.anim`
2. 用 Frosty 正常安装 `小模组.fbmod`，生成 `ModData\<配置名>`。
3. 写入动画：`.\AntMaps.exe <Frosty> <游戏> '@apply' <游戏>\ModData\<配置名> weapons.anim`
4. 可选，检查结果（需要完整模组）：`.\AntMaps.exe <Frosty> <游戏> '@check' <游戏>\ModData\<配置名> 完整模组.fbmod`

注意：
- 每次 Frosty 重新生成 ModData 之后，都要再执行一次第 3 步。
- 游戏更新后如果地图文件变了，需要重新打包。`@ready` 会提示。
- `ModData` 里有指向游戏原文件的链接，不要用普通方法递归删除。压缩时也要跳过这些链接。

## 进阶：做成新武器，不替换原版武器（slots/）

现在的模组替换了原版武器的动画，所以原版武器不能同时保留。我们找到了一种方法，目前在游戏里确认成功的是 ZK-383：它和原版 Ribeyrolles 可以同时出现在突击兵的武器列表里，各用各的动画。其余六把也已经能在游戏里使用，第 6 点的瞄具修正还在测试。

要点：
1. `antstate` 的动画选择表有 114 个位置，其中一些没有被任何武器使用（例如 8、10、11、13–16、104）。把武器的动画放进空位置，原版武器的位置恢复为游戏原来的数据。
2. 在文件末尾追加 3 条记录：1 条武器状态、2 条武器记录（第一人称和第三人称），使用新的 key。
3. 把 2 个新 key 插入文件开头的 key 表。**表必须按 8 个字节排序，每个字节按有符号数比较（80…ff 在前，00…7f 在后）**，因为游戏用二分查找。位置不对时游戏不会报错，但武器没有动画。
4. 主菜单的 `frontend_win32_antstate` 也要加入新 key。
5. 武器蓝图里的 `AssetGuid` 换成新 key，然后新建自己的 `U_*` 解锁、写入网络注册表、兵种装备列表和 `UIWeaponMetaData`。
6. 第一人称包（`win32/weapons/..._1p_bpb`）里瞄具的 `SocketData.BelongsToUnlockAssetGuid` 指向原来的 `U_*`，必须改成新 `U_*` 主对象的 GUID。否则第一人称看不到瞄具，而且瞄准点和弹着点对不上。

`slots/` 里是我们使用的脚本和表格，供参考：`ant-slots.py`（第 1–4 步）、`port-keys.py` 和 `ExportPortWeapon.cs`（第 5、6 步）、`port-weapons.txt`（编号和 key）。它们是为我们自己的流程写的，不是一键工具。

---

你可以自由使用和修改这些工具，用在你的模组里。本文借助翻译写成，如有不清楚的地方请告诉我。
