# For mod authors

**English** · [中文](#给模组作者)

Players can import most downloads as they are. This page tells what the manager looks for, how to describe your mod in a `mod.json`, and how to give players one exe that they just open.

## One exe for your players

The exe has the manager, UE4SS v4.0.0 and your mod in it. Players open it and click **Import**.

- **In the window:** install your mod, click **…** on it and choose **Share…**. Fill in the form and leave "Make one exe" ticked. Without the tick you get a zip.
- **On the command line,** from your release zip or a folder:

  ```
  AbyssalLapidaryModsManager.exe /pack MyMod.zip "MyMod Installer.exe"
  ```

  It prints the mods it has found and where their files go, so this is also a way to test your zip.
- **Without packing:** put your archives into a folder `mods` beside the manager and pass on the two together.

The window packs the mod as it is installed, with your own settings in it. The command line takes your zip as it is.

If players already use the manager, your normal zip is enough for them. They can also drop your exe on the window.

### One-click version

For UE4SS mods you can go one step further and build them in. Players open the exe and click **Play**, and there is no question about importing. This works for mods that are a UE4SS mod and nothing else. A Lua mod with a pak, or a pak, asi or BaseMod mod, cannot be built in like this. For those, use the exe described above.

```
AbyssalLapidaryModsManager.exe /pack MyMod.zip "MyMod.exe" /one-click
```

- Put a `mod.json` with a `version` into the folder of the mod. A newer exe then updates older versions by itself and leaves newer ones alone. The `settings` of the player stay.
- Files that differ although the version is the same, or that have no version, are not replaced without asking.
- The folder of the mod may have a `manual.txt` and a `manual-en.txt`. They are added to the manual of the exe.
- Players can use several one-click versions side by side. None of them removes the mod of another. If they have uninstalled your mod before, a new exe switches it on again and tells them.

[Smart Auto-Sort and Facet Planner](https://github.com/lantijungh/abyssal-lapidary-mods) are made in this way.

## The package

A zip works best. Folders above the mod do not matter, and one zip can hold several mods.

| Kind | What the manager looks for | Where it goes in `GCMC` |
|---|---|---|
| UE4SS mod | `YourMod/Scripts/main.lua` or `YourMod/dlls/main.dll` | `Binaries\Win64\ue4ss\Mods\YourMod` |
| BaseMod mod | `BaseMods/YourMod/…`, or `YourMod/Scripts/main.lua` with a `mod.json` whose `entry` names a script that uses BaseMod | `Binaries\Win64\ue4ss\BaseMod\BaseMods\YourMod` |
| Pak mod | `YourMod_P.pak` with its `.utoc`, `.ucas` and `.sig` | `Content\Paks\~mods`, or `Content\Paks\LogicMods` if it lies in a folder of that name |
| Asi plugin | `YourMod.asi` with a settings file of the same name, and the dll that loads it, such as `version.dll` | `Binaries\Win64\plugins`, the dll in `Binaries\Win64` |
| Anything else but exe files | files in `GCMC/Binaries/Win64/…` or `GCMC/Content/…` | the same place, but never over a file of the game or of another program |

- **The name of the folder** is the name of a UE4SS mod. If `Scripts/main.lua` lies at the top of the zip, the name of the zip is used, without version numbers.
- **Several parts,** such as a Lua mod with a pak, are taken as one mod if their names fit together or if they lie in the same folder. A `mod.json` above them makes sure of it. They are installed, switched and removed together.
- **Libraries** in `Mods/shared` beside your mod come along. Those of UE4SS itself, such as `UEHelpers`, are already there.
- **UE4SS** does not have to be in your package. If your mod needs a build newer than v4.0.0, include `dwmapi.dll` and `ue4ss/UE4SS.dll`, and the manager offers it to the player. For a C++ mod it compares the functions your dll needs with those of the installed `UE4SS.dll`.
- **Installers** in the package are never run. If one can be read like an archive, the manager takes the mod out of it.

## mod.json

All of it is optional. Put the file into the folder of your mod, or at the top of the package if the mod has several parts. An `icon.png` beside it is shown in the list.

```json
{
  "id": "mine_map",
  "title": "矿洞地图",
  "title_en": "Mine Map",
  "version": "1.4",
  "author": "Ada",
  "description": "显示走过的矿洞",
  "description_en": "Draws a map of the caves you have been to",
  "homepage": "https://example.com/mine-map",
  "requires": ["BaseMod"],
  "conflicts": ["OldMineMap"],
  "keys": ["M", "Ctrl+M"],
  "settings": ["config.ini"]
}
```

| Field | |
|---|---|
| `id` | Stays the same in every version. Two packages with the same `id` are the same mod, so one replaces the other. |
| `title`, `description` | Shown in the window. With `_en` for players who use it in English. |
| `version`, `author` | Shown in the window. The version also tells the player whether a package is newer or older. |
| `homepage` | The **Website** button. Only `http` and `https`. |
| `requires` | Mods it cannot run without, by their `id`, title or folder. The player is told when one is missing. |
| `conflicts` | Mods it cannot be used with, by the same names. |
| `keys` | Keys it uses in the game. Needed for a dll or asi, because the manager cannot read them there. |
| `settings` | Files the player may change, from the folder of the mod. An update keeps them. The first one opens with **Settings**. |

Mods for BaseMod already have such a file, and the manager reads it. `name`, `authors`, `url` and `dependencies` work as well. Comments and a comma too many do no harm. If the file cannot be read, the player is told the line, and the mod is installed all the same.

## The version

Without a `mod.json` the manager looks for it in this order:

1. `VERSION = "1.2.0"` in the first 8 KB of `Scripts/main.lua`, at the start of a line. `local VERSION` and `MOD_VERSION` work too.
2. The first line of `Scripts/main.lua`: `-- YourMod 1.2.0`
3. `version = "1.2.0"` in `Scripts/config.lua`
4. The name of the zip: `YourMod v1.2.0.zip`

## Updates

An update replaces the files that are in the package. These stay as the player has them:

- the `settings` of your `mod.json`, and the settings file of an asi
- files with a usual name, such as `config.ini` or `settings.json`, if the player has changed them. A `.lua` is always replaced, because it is code too.

Old `.lua` and `.dll` files that are no longer in the package go to the backup. All other files in your folder stay.

## Conflicts

The manager reads the files without running them and finds:

- Keys: `RegisterKeyBind(Key.F9, { ModifierKey.CONTROL }, …)`, also through functions and tables of your own and with key names in a config file
- Changed functions of the game: `RegisterHook("/Script/GCMC.Something:Function", …)`
- Libraries: `require("name")`. One that you only try with `pcall(require, "name")` counts as optional.
- Files of the game that a pak replaces

If you cannot add a `mod.json`, please open an issue, or add a line to [src/known.txt](../src/known.txt):

```
key YourMod F9
apart YourMod AnotherMod
```

`apart` says that two mods cannot be used together.

## Keys that are taken

| Mod | Keys |
|---|---|
| Smart Auto-Sort | F7, Ctrl+F7, Ctrl+Z, Ctrl+Y |
| Facet Planner | F8, Ctrl+F8 |

## Load order

UE4SS starts C++ mods first, then the mods in `mods.txt` from top to bottom, then those that only have an `enabled.txt`, by name. The manager changes the order with lines in `mods.txt`. UE4SS drops spaces from these lines, so a mod with a space in its folder name can never stand there and always loads last. Please use a name without spaces and dots.

---

# 给模组作者

[English](#for-mod-authors) · **中文**

大部分模组，玩家可以直接导入，不用你改动什么。这一页说明管理器会找什么，怎样用 `mod.json` 介绍你的模组，以及怎样做一个玩家双击就能装的 exe。

## 给玩家一个 exe

这个 exe 里有管理器、UE4SS v4.0.0 和你的模组。玩家打开它，点「**导入**」就装好了。

- **在窗口里：** 先装好你的模组，点它的「**…**」，选「**打包分享…**」，填好内容，保留「做成一个 exe」的勾。去掉勾就得到 zip。
- **用命令行，** 从你发布的 zip 或文件夹制作：

  ```
  AbyssalLapidaryModsManager.exe /pack 我的模组.zip "我的模组 安装包.exe"
  ```

  它会显示找到了哪些模组、文件会放到哪里，所以也可以用来检查你的 zip。
- **不打包：** 在管理器旁边建一个 `mods` 文件夹，把压缩包放进去，和管理器一起发给玩家。

在窗口里打包，用的是模组现在的文件，包括你改过的设置。命令行原样使用你的 zip。

已经在用管理器的玩家，给他们普通的 zip 就行，把你的 exe 拖进窗口也可以。

### 一键启动版

UE4SS 模组还可以直接做进 exe。玩家打开它，点「**一键启动**」就行，不会再问要不要导入。只有单纯的 UE4SS 模组能这样做。Lua 加 pak 的组合，以及 pak、asi 和 BaseMod 模组不行，请用上面那种导入式的 exe。

```
AbyssalLapidaryModsManager.exe /pack 我的模组.zip "我的模组.exe" /one-click
```

- 在模组的文件夹里放一个写了 `version` 的 `mod.json`。新的 exe 会自动更新旧版本，更新的版本不会动，玩家的 `settings` 保留。
- 版本号相同但内容不同的文件，或者没有版本号的文件，不会自动覆盖。
- 模组的文件夹里可以放 `manual.txt` 和 `manual-en.txt`，它们会加到 exe 的使用说明后面。
- 玩家可以同时用几个一键启动版，它们不会删掉对方的模组。如果玩家以前卸载过你的模组，新的 exe 会重新勾上它，并提醒玩家。

[智能整理和刻面估价](https://github.com/lantijungh/abyssal-lapidary-mods)就是这样做的。

## 压缩包

最好用 zip。模组外面套几层文件夹都行，一个 zip 里可以有几个模组。

| 种类 | 管理器会找 | 放到 `GCMC` 的哪里 |
|---|---|---|
| UE4SS 模组 | `你的模组/Scripts/main.lua` 或 `你的模组/dlls/main.dll` | `Binaries\Win64\ue4ss\Mods\你的模组` |
| BaseMod 模组 | `BaseMods/你的模组/…`，或者 `你的模组/Scripts/main.lua` 加上 `mod.json`，其中 `entry` 写的脚本用到了 BaseMod | `Binaries\Win64\ue4ss\BaseMod\BaseMods\你的模组` |
| pak 模组 | `你的模组_P.pak` 和同名的 `.utoc`、`.ucas`、`.sig` | `Content\Paks\~mods`。放在 `LogicMods` 文件夹里的，装到 `Content\Paks\LogicMods` |
| asi 插件 | `你的模组.asi` 和同名的设置文件，以及加载它的 dll，例如 `version.dll` | `Binaries\Win64\plugins`，dll 放在 `Binaries\Win64` |
| 其他文件，exe 除外 | `GCMC/Binaries/Win64/…` 或 `GCMC/Content/…` 里的文件 | 同样的位置，但不会覆盖游戏或别的程序的文件 |

- **文件夹的名字**就是 UE4SS 模组的名字。如果 `Scripts/main.lua` 直接放在 zip 的最外层，就用 zip 的名字，去掉版本号。
- **一个模组有几部分**时，例如 Lua 加 pak，名字对得上或者放在同一个文件夹里，就当作一个模组。在它们上面放一个 `mod.json` 最可靠。它们会一起安装、开关和卸载。
- **库：** 模组旁边 `Mods/shared` 里的库会一起安装。UE4SS 自己的库，例如 `UEHelpers`，本来就有。
- **UE4SS** 不需要自带。如果你的模组需要比 v4.0.0 新的版本，放进 `dwmapi.dll` 和 `ue4ss/UE4SS.dll`，管理器会问玩家要不要换。对 C++ 模组，它会比较你的 dll 需要的函数和已安装的 `UE4SS.dll` 提供的函数。
- **安装程序**不会被运行。能像压缩包一样读出内容的，管理器会取出里面的模组。

## mod.json

整个文件都是可选的。放在模组的文件夹里；模组有几部分时，放在压缩包的最外层。旁边放一张 `icon.png`，会显示在列表里。

```json
{
  "id": "mine_map",
  "title": "矿洞地图",
  "title_en": "Mine Map",
  "version": "1.4",
  "author": "Ada",
  "description": "显示走过的矿洞",
  "description_en": "Draws a map of the caves you have been to",
  "homepage": "https://example.com/mine-map",
  "requires": ["BaseMod"],
  "conflicts": ["OldMineMap"],
  "keys": ["M", "Ctrl+M"],
  "settings": ["config.ini"]
}
```

| 字段 | |
|---|---|
| `id` | 每个版本都保持不变。`id` 相同的两个包是同一个模组，装上一个会换掉另一个。 |
| `title`、`description` | 显示在窗口里。加上 `_en` 的给使用英文界面的玩家看。 |
| `version`、`author` | 显示在窗口里。版本号还会告诉玩家，这个包比已装的新还是旧。 |
| `homepage` | 「**主页**」按钮。只能是 `http` 或 `https`。 |
| `requires` | 缺了就不能运行的模组，写它的 `id`、名称或文件夹名。缺少时会告诉玩家。 |
| `conflicts` | 不能一起用的模组，写法一样。 |
| `keys` | 模组在游戏里用的按键。dll 和 asi 需要写，因为管理器读不出来。 |
| `settings` | 玩家会改的文件，从模组的文件夹算起。更新时保留。点「**设置文件**」打开第一个。 |

BaseMod 的模组本来就有这个文件，管理器直接读取。写成 `name`、`authors`、`url`、`dependencies` 也行。可以有注释，多一个逗号也没关系。文件读不出来时，会告诉玩家是哪一行，模组照样安装。

## 版本号

没有 `mod.json` 时，管理器按这个次序找：

1. `Scripts/main.lua` 前 8 KB 里，行首的 `VERSION = "1.2.0"`，写成 `local VERSION` 或 `MOD_VERSION` 也行
2. `Scripts/main.lua` 的第一行：`-- 你的模组 1.2.0`
3. `Scripts/config.lua` 里的 `version = "1.2.0"`
4. zip 的名字：`你的模组 v1.2.0.zip`

## 更新

更新时，压缩包里有的文件会被替换。下面这些保留玩家的：

- `mod.json` 里写明的 `settings`，以及 asi 的设置文件
- 名字常见的设置文件，例如 `config.ini` 和 `settings.json`，玩家改过才保留。`.lua` 总是替换，因为它也是代码

不再需要的 `.lua` 和 `.dll` 会移到备份，文件夹里其他文件保留。

## 冲突

管理器只读取文件，不会运行它们。它能找到：

- 按键：`RegisterKeyBind(Key.F9, { ModifierKey.CONTROL }, …)`，经过你自己的函数和表，或者在设置文件里写按键的名字，也能认出来
- 改动的游戏功能：`RegisterHook("/Script/GCMC.Something:Function", …)`
- 需要的库：`require("name")`。只用 `pcall(require, "name")` 试一下的库，不算必需
- pak 替换了哪些游戏文件

不方便加 `mod.json` 时，请开一个 issue，或者在 [src/known.txt](../src/known.txt) 里加一行：

```
key 你的模组 F9
apart 你的模组 另一个模组
```

`apart` 表示两个模组不能一起用。

## 已经被占用的按键

| 模组 | 按键 |
|---|---|
| 智能整理 | F7、Ctrl+F7、Ctrl+Z、Ctrl+Y |
| 刻面估价 | F8、Ctrl+F8 |

## 加载顺序

UE4SS 先启动 C++ 模组，再从上到下启动 `mods.txt` 里的模组，最后按名字启动只有 `enabled.txt` 的模组。管理器靠 `mods.txt` 里的行调整顺序。UE4SS 会去掉这些行里的空格，所以文件夹名里有空格的模组写不进去，总是最后加载。请用没有空格和点的名字。
