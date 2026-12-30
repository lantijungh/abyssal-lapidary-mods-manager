# For mod authors

**English** · [中文](#给模组作者)

Players can import most downloads as they are. This page tells what the manager looks for, how to describe your mod in a `mod.json`, and how to give players a download that has all they need.

The two simplest ways to pass on a mod are an item on the Steam Workshop and a normal zip. Both work with the manager and need no exe. Put a `mod.json` with a `version` into the folder of the mod, so that players see its name and get updates.

## On the Steam Workshop

The game itself only loads jewellery designs from the Workshop. For mods, Steam downloads the item and the manager imports it with one click. A layout that works with the manager and with WorkshopLoader:

```
ue4ss/Mods/mods.txt                     YourMod : 1
ue4ss/Mods/YourMod/mod.json
ue4ss/Mods/YourMod/Scripts/main.lua
```

- The manager does not need the `mods.txt`, but WorkshopLoader starts only the mods that are named there. The line does not go into the game.
- If WorkshopLoader is to install a pak as well, list the `.pak` and its `.utoc` and `.ucas` in a `paks.txt` at the top of the item, one path per line. The pak then goes to `Content\Paks`, and otherwise to `Content\Paks\~mods`.
- Everything under [The package](#the-package) works too, also a zip inside the item.
- When you update the item, the manager compares the `version` in the `mod.json`. Without one it goes by the date of the item. Mods that were imported from the Workshop are updated before the game starts, unless the player has switched that off.
- WorkshopLoader starts scripts from the Workshop folder, and the manager puts them into the game folder. Do not write either path into your script. Find the folder of your mod with `debug.getinfo(1, "S").source`.
- The game takes every item for a jewellery design. At the Jewellery Bench it complains about each mod, and with many of them this hides the designs of the player. The manager makes one line of it, so there is nothing you have to do.

## A download with everything in it

This zip has the manager, UE4SS v4.0.0 and your mod in one folder. Players unpack all of it, open the manager and click **Import**.

- **In the window:** install your mod, click **…** on it and choose **Share…**. Fill in the form and leave "Add the manager and UE4SS" ticked. Without the tick the zip has only your mod.
- **On the command line,** from your release zip or a folder:

  ```
  AbyssalLapidaryModsManager.exe /pack MyMod.zip "MyMod Installer.zip"
  ```

  It prints the mods it has found and where their files go, so this is also a way to test your zip.
- **By hand:** put your archives into a folder `mods` beside the manager and pass on the whole folder.

The window packs the mod as it is installed, with your own settings in it. The command line takes your zip as it is.

If players already use the manager, your normal zip is enough for them. They can also drop the large one on the window: the manager takes only the mod out of it.

Nothing is packed into the exe. It is the same file in every download, and your mod, UE4SS and the manual lie beside it. Up to v2.2.0 all of this was inside one exe, which antivirus programs often took for malware. Please keep offering your normal zip as well, for players who prefer a download without an exe.

### One-click version

For UE4SS mods you can go one step further, so that they belong to that copy of the manager. Players open it and click **Play**, and there is no question about importing. This works for mods that are a UE4SS mod and nothing else. A Lua mod with a pak, or a pak, asi or BaseMod mod, cannot be used like this. For those, use the package described above.

```
AbyssalLapidaryModsManager.exe /pack MyMod.zip "MyMod-OneClick.zip" /one-click
```

- Put a `mod.json` with a `version` into the folder of the mod. A newer one-click version then updates older ones by itself and leaves newer ones alone. The `settings` of the player stay.
- Files that differ although the version is the same, or that have no version, are not replaced without asking.
- The folder of the mod may have a `manual.txt` (Chinese) and a `manual-en.txt`, and also `manual-ru.txt`, `manual-cs.txt`, `manual-ko.txt` and `manual-zh-Hant.txt`. The one in the language of the window is added to the manual of the manager.
- Players can use several one-click versions side by side. None of them removes the mod of another. If they have uninstalled your mod before, a new one-click version switches it on again and tells them.

## The package

A zip works best. Folders above the mod do not matter, and one zip can hold several mods.

| Kind | What the manager looks for | Where it goes in `GCMC` |
|---|---|---|
| UE4SS mod | `YourMod/Scripts/main.lua` or `YourMod/dlls/main.dll` | `Binaries\Win64\ue4ss\Mods\YourMod` |
| BaseMod mod | `BaseMods/YourMod/…`, or `YourMod/Scripts/main.lua` with a `mod.json` whose `entry` names a script that uses BaseMod | `Binaries\Win64\ue4ss\BaseMod\BaseMods\YourMod` |
| Pak mod | `YourMod_P.pak` with its `.utoc`, `.ucas` and `.sig` | `Content\Paks\~mods`, or `Content\Paks\LogicMods` if it lies in a folder of that name |
| Asi plugin | `YourMod.asi` with a settings file of the same name | `Binaries\Win64\plugins` |
| A dll in the place of one of Windows | `version.dll`, `winmm.dll`, `winhttp.dll`, `wininet.dll` or `dsound.dll` with an `.ini` beside it | `Binaries\Win64` |
| Anything else but exe files | files in `GCMC/Binaries/Win64/…` or `GCMC/Content/…` | the same place, but never over a file of the game or of another program |

- **The name of the folder** is the name of a UE4SS mod. If `Scripts/main.lua` lies at the top of the zip, the name of the zip is used, without version numbers.
- **Several parts,** such as a Lua mod with a pak, are taken as one mod if their names fit together or if they lie in the same folder. A `mod.json` above them makes sure of it. They are installed, switched and removed together.
- **Libraries** in `Mods/shared` beside your mod come along. Those of UE4SS itself, such as `UEHelpers`, are already there.
- **UE4SS** does not have to be in your package. If your mod needs a build newer than v4.0.0, include `dwmapi.dll` and `ue4ss/UE4SS.dll`, and the manager offers it to the player. For a C++ mod it compares the functions your dll needs with those of the installed `UE4SS.dll`.
- **The dll that loads asi plugins** should be in your package, for example [Ultimate ASI Loader](https://github.com/ThirteenAG/Ultimate-ASI-Loader) (64-bit), whose license allows it. The manager does not bring one. It uses yours if the game has none, and gives Ultimate ASI Loader a name that is still free. If there is no loader, it looks for `Ultimate-ASI-Loader_x64.zip` in the player's Downloads folder and shows where to get it.
- **A mod that is a dll** shares its place with others: only one mod can be `version.dll`. As an asi it gets along with all of them. Please give it a `mod.json` with an `id`, so that a later download with another name is seen as the same mod.
- **Installers.** If the package holds the mod itself, the manager imports it and leaves the installer alone. It also takes the mod out of an installer that can be read like an archive. If there is only an installer (exe, msi, bat, cmd or ps1), the player can run it from the manager: it comes from the package or the Workshop item, and everything beside it is there too. A name with `setup`, `install` or 安装 in it tells the manager which file it is. Name it after your mod, such as `MyMod-Setup-1.2.0.exe`, and the manager recognizes the installed mod and sees when there is a new version.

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
| `title`, `description` | Shown in the window. Add `_en` for English, `_ru` for Russian, `_ko` for Korean, `_cs` for Czech, `_zh-Hant` for Traditional Chinese. Where one is missing, players see the English text, and those who use Traditional Chinese see the plain one. |
| `version`, `author` | Shown in the window. The version also tells the player whether a package is newer or older. |
| `homepage` | The **Website** button. Only `http` and `https`. |
| `requires` | Mods it cannot run without, by their `id`, title or folder. If one is missing, the manager looks for it beside your package, in the Downloads folder, on the desktop and in the Workshop folder, and offers it to the player. Loaders and settings pages that the manager stands in for are not reported as missing. |
| `conflicts` | Mods it cannot be used with, by the same names. |
| `keys` | Keys it uses in the game. Needed for a dll or asi, because the manager cannot read them there. |
| `settings` | Files the player may change, from the folder of the mod. An update keeps them, and they come back when the mod is uninstalled and later installed again. The first one opens with **Settings**. |

Mods for BaseMod already have such a file, and the manager reads it. `name`, `authors`, `url` and `dependencies` work as well. Comments and a comma too many do no harm. If the file cannot be read, the player is told the line, and the mod is installed all the same.

## The version

Without a `mod.json` the manager looks for it in this order:

1. `VERSION = "1.2.0"` in the first 8 KB of `Scripts/main.lua`, at the start of a line. `local VERSION` and `MOD_VERSION` work too.
2. The first line of `Scripts/main.lua`: `-- YourMod 1.2.0`
3. `version = "1.2.0"` in `Scripts/config.lua`
4. The name of the zip: `YourMod v1.2.0.zip`. With several mods in the zip, it counts for the one whose folder name the zip begins with, here `YourMod`.

## Updates

An update replaces the files that are in the package. These stay as the player has them:

- the `settings` of your `mod.json`, and the settings file of an asi
- settings that are not code, if the player or your mod has changed them: files such as `config.json`, `settings.txt` or `keybinds.json`, and every `.ini`, `.cfg`, `.conf` and `.toml`
- any other file that the player or your mod has changed, if it is the same as before in your new version. A `.lua` stays only if its name tells that it holds settings, such as `Scripts/config.lua`. All other code is replaced.

If you have changed a file of the last kind as well, the new one is put in place. The old one goes to the backup, and the player is told.

`.lua` and `.dll` files that came with the old version and are no longer in the package go to the backup. All other files in your folder stay, also those that your mod has written itself.

## Conflicts

The manager reads the files without running them and finds:

- Keys: `RegisterKeyBind(Key.F9, { ModifierKey.CONTROL }, …)`, also through functions and tables of your own and with key names in a config file. If players can change a key, keep it in one of the `settings` files in a line such as `key_sort=F7`, and use the same name in your script with the usual key: `local options = { key_sort = "F7" }`, then `RegisterKeyBind(Key[options.key_sort], …)` after reading the file. The manager then knows which key the player has chosen, shows **Change…** beside the keys of your mod and writes the new key into this line, by the name it has in `Key`: `F9`, `A`, `ONE`. The rest of the file stays as it is. Players can choose F1 to F12, and also letters and digits if the usual key is one.
- Changed functions of the game: `RegisterHook("/Script/GCMC.Something:Function", …)`
- Libraries: `require("name")`. One that you only try with `pcall(require, "name")` counts as optional.
- Files of another mod: `dofile(folder .. "../../OtherMod/keys.lua")`, or `assert(loadfile(…))` and `assert(package.loadlib(…))`. If your script always does this when it starts, the manager loads the other mod first and tells the player when it is missing or disabled. What is inside a function or an `if`, or only tried with `pcall`, counts as optional.
- Files of the game that a pak replaces

## When your mod fails

After the game has run, the manager reads `UE4SS.log` and shows errors from your scripts and dlls under the name of your mod. **Copy for the author** gives the player a text with the versions and the message to send to you. Lines that you print yourself are not taken for errors. What you catch with `pcall` does not show up.

If that is not enough, ask for the log: **Log** in the window opens the mod logs of the last five runs. The Windows user name of the player is taken out.

## Adding what the manager knows

If you cannot add a `mod.json`, please open an issue, or add a line to [src/known.txt](../src/known.txt):

```
key YourMod F9
apart YourMod AnotherMod
```

`apart` says that two mods cannot be used together.

## Keys that are taken

| Mod | Keys |
|---|---|
| Much better smart auto-sort | F7, Ctrl+F7, Ctrl+Z, Ctrl+Y |
| Facet Planner | F8, Ctrl+F8 |
| Ore Marks | 1 to 4. The keys 5 to 9 are for labels that players add themselves |

## Load order

UE4SS starts C++ mods first, then the mods in `mods.txt` from top to bottom, then those that only have an `enabled.txt`, by name. The manager changes the order with lines in `mods.txt`. UE4SS drops spaces from these lines, so a mod with a space in its folder name can never stand there and always loads last. Please use a name without spaces and dots. A mod that loads files of another one when it starts always comes after that mod, see [Conflicts](#conflicts).

---

# 给模组作者

[English](#for-mod-authors) · **中文**

大部分模组，玩家可以直接导入，不用你改动什么。这一页说明管理器会找什么，怎样用 `mod.json` 介绍你的模组，以及怎样做一个什么都带齐的下载。

最简单的两种发布方法，是创意工坊的物品和普通的 zip，都能用管理器导入，也都不需要 exe。在模组的文件夹里放一个写了 `version` 的 `mod.json`，玩家就能看到它的名字，也能收到更新。

## 发布到创意工坊

游戏自己只会读取创意工坊里的首饰图纸。模组由 Steam 下载，再由管理器一键导入。下面这种放法，管理器和 WorkshopLoader 都认得：

```
ue4ss/Mods/mods.txt                     你的模组 : 1
ue4ss/Mods/你的模组/mod.json
ue4ss/Mods/你的模组/Scripts/main.lua
```

- 管理器不需要这个 `mods.txt`，但 WorkshopLoader 只运行里面写到的模组，名字只能用英文字母、数字和 `_ . -`。这一行不会写进游戏。
- 想让 WorkshopLoader 也能装 pak，就在物品的最外层放一个 `paks.txt`，把 `.pak` 和同名的 `.utoc`、`.ucas` 都写上，每行一个路径。这样的 pak 会放到 `Content\Paks`，其他的放到 `Content\Paks\~mods`。
- [压缩包](#压缩包)一节里的写法都可以用，物品里放一个 zip 也行。
- 你更新物品以后，管理器会比较 `mod.json` 里的 `version`，没有写就看物品的日期。从创意工坊导入的模组会在启动游戏前自动更新，除非玩家关掉了这个功能。
- WorkshopLoader 从创意工坊的文件夹里运行脚本，管理器把脚本放进游戏文件夹。所以不要在脚本里写死路径，用 `debug.getinfo(1, "S").source` 找到模组自己的文件夹。
- 游戏会把模组也当成首饰图纸，在首饰工作台里提示缺少文件，订阅的模组多了，玩家的饰品就被挡住。管理器会把这些提示收成一行，你不用做什么。

## 什么都带齐的下载

这个 zip 的文件夹里有管理器、UE4SS v4.0.0 和你的模组。玩家全部解压，打开管理器，点「**导入**」就装好了。

- **在窗口里：** 先装好你的模组，点它的「**…**」，选「**打包分享…**」，填好内容，保留「连管理器和 UE4SS 一起打包」的勾。去掉勾，zip 里就只有你的模组。
- **用命令行，** 从你发布的 zip 或文件夹制作：

  ```
  AbyssalLapidaryModsManager.exe /pack 我的模组.zip "我的模组 安装包.zip"
  ```

  它会显示找到了哪些模组、文件会放到哪里，所以也可以用来检查你的 zip。
- **手动：** 在管理器旁边建一个 `mods` 文件夹，把压缩包放进去，再把整个文件夹发给玩家。

在窗口里打包，用的是模组现在的文件，包括你改过的设置。命令行原样使用你的 zip。

已经在用管理器的玩家，给他们普通的 zip 就行，把这个大的 zip 拖进窗口也可以，管理器只会取出里面的模组。

exe 里不塞任何东西，每个下载里的 exe 都是同一个文件，你的模组、UE4SS 和使用说明都放在旁边。v2.2.0 以前是全部装进一个 exe，常被杀毒软件误认成木马。普通的 zip 也请继续提供，有的玩家更想要不带 exe 的下载。

### 一键启动版

UE4SS 模组还可以做成管理器自带的。玩家打开管理器，点「**一键启动**」就行，不会再问要不要导入。只有单纯的 UE4SS 模组能这样做。Lua 加 pak 的组合，以及 pak、asi 和 BaseMod 模组不行，请用上面那种会问要不要导入的包。

```
AbyssalLapidaryModsManager.exe /pack 我的模组.zip "我的模组-OneClick.zip" /one-click
```

- 在模组的文件夹里放一个写了 `version` 的 `mod.json`。新的一键启动版会自动更新旧版本，比它新的不会动，玩家的 `settings` 保留。
- 版本号相同但内容不同的文件，或者没有版本号的文件，不会自动覆盖。
- 模组的文件夹里可以放 `manual.txt`（中文）和 `manual-en.txt`，还可以有 `manual-ru.txt`、`manual-cs.txt`、`manual-ko.txt` 和 `manual-zh-Hant.txt`。和窗口语言相同的那个会加到管理器的使用说明后面。
- 玩家可以同时用几个一键启动版，它们不会删掉对方的模组。如果玩家以前卸载过你的模组，新的一键启动版会重新勾上它，并提醒玩家。

## 压缩包

最好用 zip。模组外面套几层文件夹都行，一个 zip 里可以有几个模组。

| 种类 | 管理器会找 | 放到 `GCMC` 的哪里 |
|---|---|---|
| UE4SS 模组 | `你的模组/Scripts/main.lua` 或 `你的模组/dlls/main.dll` | `Binaries\Win64\ue4ss\Mods\你的模组` |
| BaseMod 模组 | `BaseMods/你的模组/…`，或者 `你的模组/Scripts/main.lua` 加上 `mod.json`，其中 `entry` 写的脚本用到了 BaseMod | `Binaries\Win64\ue4ss\BaseMod\BaseMods\你的模组` |
| pak 模组 | `你的模组_P.pak` 和同名的 `.utoc`、`.ucas`、`.sig` | `Content\Paks\~mods`。放在 `LogicMods` 文件夹里的，装到 `Content\Paks\LogicMods` |
| asi 插件 | `你的模组.asi` 和同名的设置文件 | `Binaries\Win64\plugins` |
| 顶替 Windows 某个 dll 的模组 | `version.dll`、`winmm.dll`、`winhttp.dll`、`wininet.dll` 或 `dsound.dll`，旁边可以有 `.ini` | `Binaries\Win64` |
| 其他文件，exe 除外 | `GCMC/Binaries/Win64/…` 或 `GCMC/Content/…` 里的文件 | 同样的位置，但不会覆盖游戏或别的程序的文件 |

- **文件夹的名字**就是 UE4SS 模组的名字。如果 `Scripts/main.lua` 直接放在 zip 的最外层，就用 zip 的名字，去掉版本号。
- **一个模组有几部分**时，例如 Lua 加 pak，名字对得上或者放在同一个文件夹里，就当作一个模组。在它们上面放一个 `mod.json` 最可靠。它们会一起安装、开关和卸载。
- **库：** 模组旁边 `Mods/shared` 里的库会一起安装。UE4SS 自己的库，例如 `UEHelpers`，本来就有。
- **UE4SS** 不需要自带。如果你的模组需要比 v4.0.0 新的版本，放进 `dwmapi.dll` 和 `ue4ss/UE4SS.dll`，管理器会问玩家要不要换。对 C++ 模组，它会比较你的 dll 需要的函数和已安装的 `UE4SS.dll` 提供的函数。
- **加载 asi 插件的 dll** 最好放在你的包里，例如 64 位的 [Ultimate ASI Loader](https://github.com/ThirteenAG/Ultimate-ASI-Loader)，它的许可允许这样做。管理器没有带。游戏里没有加载器时就用你的，Ultimate ASI Loader 还会换成一个空着的文件名。都没有的话，管理器会在玩家的下载文件夹里找 `Ultimate-ASI-Loader_x64.zip`，并告诉玩家去哪里下载。
- **只有一个 dll 的模组**要和别的模组抢位置，`version.dll` 只能有一个。做成 asi 就能和它们一起用。请放一个写了 `id` 的 `mod.json`，这样以后换了文件名的下载也认得出是同一个模组。
- **安装程序：** 包里有模组本身时，管理器直接导入，不管安装程序。安装程序能像压缩包一样读出内容的，管理器会取出里面的模组。只有安装程序时（exe、msi、bat、cmd 或 ps1），玩家可以在管理器里运行它，压缩包和工坊物品里的都行，旁边的文件也都在。文件名里带 `setup`、`install` 或「安装」，管理器就知道是哪一个。最好用模组的名字开头，例如 `MyMod-Setup-1.2.0.exe`，这样装好以后管理器认得出来，也知道有没有新版本。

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
| `title`、`description` | 显示在窗口里。加上 `_en` 是英文，`_ru` 俄语，`_ko` 韩语，`_cs` 捷克语，`_zh-Hant` 繁体中文。俄语、韩语和捷克语没有写时显示英文，繁体没有写时显示简体。 |
| `version`、`author` | 显示在窗口里。版本号还会告诉玩家，这个包比已装的新还是旧。 |
| `homepage` | 「**主页**」按钮。只能是 `http` 或 `https`。 |
| `requires` | 缺了就不能运行的模组，写它的 `id`、名称或文件夹名。缺少时，管理器会在你的压缩包旁边、下载文件夹、桌面和创意工坊文件夹里找，找到就问玩家要不要一起装。管理器能代替的加载器和设置页，不会算作缺少。 |
| `conflicts` | 不能一起用的模组，写法一样。 |
| `keys` | 模组在游戏里用的按键。dll 和 asi 需要写，因为管理器读不出来。 |
| `settings` | 玩家会改的文件，从模组的文件夹算起。更新时保留，卸载以后再装也会放回来。点「**设置文件**」打开第一个。 |

BaseMod 的模组本来就有这个文件，管理器直接读取。写成 `name`、`authors`、`url`、`dependencies` 也行。可以有注释，多一个逗号也没关系。文件读不出来时，会告诉玩家是哪一行，模组照样安装。

## 版本号

没有 `mod.json` 时，管理器按这个次序找：

1. `Scripts/main.lua` 前 8 KB 里，行首的 `VERSION = "1.2.0"`，写成 `local VERSION` 或 `MOD_VERSION` 也行
2. `Scripts/main.lua` 的第一行：`-- 你的模组 1.2.0`
3. `Scripts/config.lua` 里的 `version = "1.2.0"`
4. zip 的名字：`你的模组 v1.2.0.zip`。zip 里有几个模组时，只算给文件夹名和 zip 名字开头相同的那个，这里是 `你的模组`

## 更新

更新时，压缩包里有的文件会被替换。下面这些保留玩家的：

- `mod.json` 里写明的 `settings`，以及 asi 的设置文件
- 不是代码的设置文件，玩家或模组改过就保留，例如 `config.json`、`settings.txt`、`keybinds.json`，以及所有 `.ini`、`.cfg`、`.conf` 和 `.toml`
- 玩家或模组改过、新版里又没有变的其他文件。`.lua` 只有名字看得出是设置的才保留，例如 `Scripts/config.lua`，其他代码总是替换

最后一种文件如果新版也改了，就换成新版，原来的移到备份，并告诉玩家。

旧版带来、新版里没有的 `.lua` 和 `.dll` 会移到备份。文件夹里其他文件保留，包括模组自己写的文件。

## 冲突

管理器只读取文件，不会运行它们。它能找到：

- 按键：`RegisterKeyBind(Key.F9, { ModifierKey.CONTROL }, …)`，经过你自己的函数和表，或者在设置文件里写按键的名字，也能认出来。玩家能改按键的话，请写在 `settings` 里的文件中，例如一行 `key_sort=F7`，脚本里用同一个名字写上默认的键：`local options = { key_sort = "F7" }`，读完文件再 `RegisterKeyBind(Key[options.key_sort], …)`。这样管理器就知道玩家选了哪个键，会在你的模组的按键旁边显示“更改…”，把新键写进这一行，用的是 `Key` 里的名字，例如 `F9`、`A`、`ONE`，文件的其他内容不动。玩家可以选 F1 到 F12；默认的键是字母或数字时，也能选字母和数字
- 改动的游戏功能：`RegisterHook("/Script/GCMC.Something:Function", …)`
- 需要的库：`require("name")`。只用 `pcall(require, "name")` 试一下的库，不算必需
- 另一个模组的文件：`dofile(目录 .. "../../另一个模组/keys.lua")`，或者 `assert(loadfile(…))`、`assert(package.loadlib(…))`。脚本每次启动都会这样加载的话，管理器会先加载那个模组，没装或者停用时会提醒玩家。写在函数或 `if` 里的，或者只用 `pcall` 试一下的，不算必需
- pak 替换了哪些游戏文件

## 模组出错的时候

游戏运行过以后，管理器会读 `UE4SS.log`，把你的脚本和 dll 报的错显示在你的模组名下。玩家点「**复制给作者**」，就能把版本和报错的内容发给你。你自己打印的内容不会当作报错，用 `pcall` 接住的错误也不会出现。

还想看得更细，就请玩家点「**查看日志**」，把最新的模组日志发给你。管理器留着最近五次的，里面没有玩家的 Windows 用户名。

## 让管理器认识你的模组

不方便加 `mod.json` 时，请开一个 issue，或者在 [src/known.txt](../src/known.txt) 里加一行：

```
key 你的模组 F9
apart 你的模组 另一个模组
```

`apart` 表示两个模组不能一起用。

## 已经被占用的按键

| 模组 | 按键 |
|---|---|
| 更好的整理 | F7、Ctrl+F7、Ctrl+Z、Ctrl+Y |
| 刻面估价 | F8、Ctrl+F8 |
| 矿石标记 | 1 到 4。5 到 9 留给玩家自己加的标签 |

## 加载顺序

UE4SS 先启动 C++ 模组，再从上到下启动 `mods.txt` 里的模组，最后按名字启动只有 `enabled.txt` 的模组。管理器靠 `mods.txt` 里的行调整顺序。UE4SS 会去掉这些行里的空格，所以文件夹名里有空格的模组写不进去，总是最后加载。请用没有空格和点的名字。启动时要加载另一个模组的文件的，总是排在那个模组后面，见[冲突](#冲突)。
