# Abyssal Lapidary Mods Manager

**English** · [中文说明](#地渊珠宝匠-mods-manager)

![The window of the manager with a few mods](docs/window-en.png)

One exe that installs, updates and manages mods for [Abyssal Lapidary](https://store.steampowered.com/app/3797790/) and starts the game. Made by **冬眠** and **Lanti**.

**[Download the latest release](https://github.com/lantijungh/abyssal-lapidary-mods-manager/releases/latest)**

- **Drop a mod on the window to install it.** The manager finds the mods in archives and folders and puts every file where it belongs. It knows UE4SS mods (Lua and C++), BaseMod mods, pak mods and asi plugins.
- **UE4SS is taken care of.** Most mods need it, and version 4.0.0 is inside. Older versions are updated, a second copy is cleared away, and you are told what a mod still needs.
- **Switch, update and uninstall** every mod on its own, or switch all of them off with one click.
- **Conflicts.** See which mods use the same key, replace the same files, are installed twice or do not go together.
- **Load order.** Drag the mods into the order you want.
- **Backups.** Files that are replaced or removed go to a backup folder. Your saves are never changed.
- **Feedback.** The button at the bottom of the window leads to the places where you can report a problem or rate the manager.
- **For authors:** pack your mod into one exe that players just open. See [for mod authors](docs/for-mod-authors.md).

It is a manager and nothing else: no mods are inside. If you are looking for a mod to begin with, [Smart Auto-Sort and Facet Planner](https://github.com/lantijungh/abyssal-lapidary-mods) by Lanti have one-click versions with this manager in them.

## Getting started

1. Download `AbyssalLapidaryModsManager.exe` from the [releases](https://github.com/lantijungh/abyssal-lapidary-mods-manager/releases/latest) and put it into a folder where it can stay.
2. Exit the game, open the manager and drop the mods you have downloaded on the window. Mods that are in the game folder already show up by themselves.
3. Click **Play**.

It is made for 64-bit Windows 10 and 11 and has only been tried on Windows 11 so far. The exe has no digital signature, so Windows may warn you about an unknown publisher. The release notes give the SHA-256 of the file.

The **Manual** button in the window explains everything else.

![The question before mods are imported, with a tick for each of them](docs/import-en.png)
![The conflicts between mods](docs/check-en.png)

## What it changes on your computer

In the `GCMC` folder of the game:

| What | Where |
|---|---|
| UE4SS | `Binaries\Win64\dwmapi.dll` and `Binaries\Win64\ue4ss`. A second copy in `Win64` is moved to the backup. |
| UE4SS mods | `Binaries\Win64\ue4ss\Mods` |
| BaseMod mods | `Binaries\Win64\ue4ss\BaseMod\BaseMods`, in `BaseMods.off` while they are disabled |
| Pak mods | `Content\Paks\~mods` or `Content\Paks\LogicMods`, with `.off` at the end of the name while they are disabled |
| Asi plugins | `Binaries\Win64\plugins` and the dll that loads them, also with `.off` while they are disabled |

Outside of it:

- `%LOCALAPPDATA%\AbyssalLapidaryLauncher`: backups, copies of your saves, the log, your choices, and notes on the mods you have added.
- A shortcut on your desktop if you create one.

It does not overwrite files of the game, does not go online, sends nothing and never runs an installer that comes with a mod. **Uninstall all…** removes every mod, and UE4SS as well if you leave the box ticked.

## Known limits

- It was made for game version 1.0.7 with UE4SS v4.0.0. After a game update some mods need an update by their authors.
- Importing, switching and uninstalling were tried with seven mods by other authors, of all the kinds above. BaseMod itself has not been tried. It does not come with the manager, so import it like a mod. Whether a mod works in your version of the game is up to the mod.
- Zip files normally work. 7z and rar depend on your version of Windows. If one cannot be opened, unpack it yourself and drop the folder on the window.
- The manager reads the files of the mods to find conflicts and does not run them. It cannot read the keys in a dll or asi unless the author has listed them, or keys that a mod only chooses while it runs.

## Feedback

Tell us what did not work or what you miss: [report it here on GitHub](https://github.com/lantijungh/abyssal-lapidary-mods-manager/issues/new?template=feedback.yml) or [comment on the Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3860996238). **Feedback** in the window has the same links and can copy the versions of your game and mods for you to paste. If you like the manager, a rating on the Workshop or a star here helps others to find it.

## Building it yourself

```powershell
powershell -ExecutionPolicy Bypass -File src\build.ps1
```

Windows brings everything it needs, as it uses the C# compiler of the .NET Framework. The result is in `dist`. The notes at the top of [build.ps1](src/build.ps1) tell what the files are for, and `src\check-texts.ps1` finds texts without an English translation.

## Credits and licenses

- **冬眠**: the original installer, and the design and crystal artwork that this window is based on. © 冬眠, used with permission and not covered by the MIT license.
- **Lanti**: the manager. [MIT license](LICENSE).
- [UE4SS](https://github.com/UE4SS-RE/RE-UE4SS) by the UE4SS-RE project. MIT license.

This is a fan project and has no connection to the developers of the game.

---

# 地渊珠宝匠 Mods Manager

[English](#abyssal-lapidary-mods-manager) · **中文说明**

![管理器的窗口，装了几个模组](docs/window-zh.png)

一个 exe，装好、更新和管理[《地渊珠宝匠》](https://store.steampowered.com/app/3797790/)的模组，再启动游戏。**冬眠**和 **Lanti** 制作。

**[下载最新版](https://github.com/lantijungh/abyssal-lapidary-mods-manager/releases/latest)**

- **把模组拖进窗口就能装。** 管理器会从压缩包和文件夹里找出模组，把每个文件放到正确的位置。支持 UE4SS 模组（Lua 和 C++）、BaseMod 模组、pak 模组和 asi 插件。
- **不用管 UE4SS。** 大多数模组都需要它，v4.0.0 已经带上。旧版本自动更新，重复的那份自动清理，还缺什么前置会告诉你。
- **每个模组单独开关、更新和卸载**，也可以一次全部停用。
- **检查冲突**，看看哪些模组用了同一个按键、替换了同样的文件、装了两份，或者不能一起用。
- **加载顺序**，上下拖动就能调整。
- **自动备份**，替换或移除的文件都放进备份文件夹，不改动存档。
- **反馈和评价：** 窗口下面的按钮会带你去反馈问题、给评价的地方。
- **给模组作者：** 可以把你的模组做成一个 exe，玩家双击就能装。见[给模组作者](docs/for-mod-authors.md#给模组作者)。

这里只有管理器，不带任何模组。想先找个模组用，可以看看 Lanti 的[智能整理和刻面估价](https://github.com/lantijungh/abyssal-lapidary-mods)，它们有附带这个管理器的一键启动版。

## 开始使用

1. 从[发布页](https://github.com/lantijungh/abyssal-lapidary-mods-manager/releases/latest)下载 `AbyssalLapidaryModsManager.exe`，放到一个固定的文件夹。
2. 退出游戏，打开管理器，把下载的模组拖进窗口。游戏里已经装好的模组会直接列出来。
3. 点「**一键启动**」进游戏。

适用于 64 位的 Windows 10 和 11，目前只在 Windows 11 上试过。exe 没有数字签名，Windows 可能提示未知发布者。发布说明里有文件的 SHA-256，可以核对。

其他用法，点窗口里的「**使用说明**」查看。

![导入模组之前的询问，可以逐个勾选](docs/import-zh.png)
![模组之间的冲突](docs/check-zh.png)

## 它会改动什么

游戏文件夹的 `GCMC` 里：

| 内容 | 位置 |
|---|---|
| UE4SS | `Binaries\Win64\dwmapi.dll` 和 `Binaries\Win64\ue4ss`。`Win64` 里重复的那份会移到备份 |
| UE4SS 模组 | `Binaries\Win64\ue4ss\Mods` |
| BaseMod 模组 | `Binaries\Win64\ue4ss\BaseMod\BaseMods`，停用时移到 `BaseMods.off` |
| pak 模组 | `Content\Paks\~mods` 或 `Content\Paks\LogicMods`，停用时文件名后面加上 `.off` |
| asi 插件 | `Binaries\Win64\plugins` 和加载它的 dll，停用时也加上 `.off` |

别的地方：

- `%LOCALAPPDATA%\AbyssalLapidaryLauncher`：备份、存档的副本、日志、你的选择，以及你导入的模组的资料。
- 你创建快捷方式时，桌面上会多一个快捷方式。

它不会覆盖游戏本身的文件，不联网，不上传任何东西，也不会运行模组自带的安装程序。「**全部卸载…**」会移除所有模组，保留勾选时连 UE4SS 一起移除。

## 已知的限制

- 它是按游戏 1.0.7 和 UE4SS v4.0.0 做的。游戏更新后，有的模组要等作者更新。
- 用七个别人做的模组试过导入、开关和卸载，上面几种都有。BaseMod 本身没有试过。管理器没有带 BaseMod，需要时像模组一样导入。模组支持哪个版本的游戏，要看模组本身。
- zip 一般都能打开。7z 和 rar 要看 Windows 的版本，打不开时请先解压，再把文件夹拖进窗口。
- 检查冲突靠读取模组的文件，不会运行它们。dll 和 asi 里的按键读不出来，除非作者写明；运行时才决定的按键也看不到。

## 反馈和评价

哪里不好用，或者想要什么功能，都可以说：[在 GitHub 上反馈](https://github.com/lantijungh/abyssal-lapidary-mods-manager/issues/new?template=feedback.yml)，或者[在 Steam 创意工坊留言](https://steamcommunity.com/sharedfiles/filedetails/?id=3860996238)。窗口里的「**反馈和评价**」有同样的链接，还能复制游戏和模组的版本，方便你贴上。觉得好用，就在创意工坊点个赞，或者在这里点个星标，让更多人看到。

## 自己编译

```powershell
powershell -ExecutionPolicy Bypass -File src\build.ps1
```

用的是 Windows 自带的 .NET Framework 编译器，不用另外安装东西，结果在 `dist` 里。各个文件的用途，见 [build.ps1](src/build.ps1) 开头的说明。`src\check-texts.ps1` 会找出还没有英文的文字。

## 署名和许可

- **冬眠**：原安装器，以及这个窗口沿用的界面设计和水晶画面。© 冬眠，经本人同意使用，不在 MIT 许可范围内。
- **Lanti**：管理器。[MIT 许可](LICENSE)。
- [UE4SS](https://github.com/UE4SS-RE/RE-UE4SS)：UE4SS-RE 项目，MIT 许可。

这是玩家自制的项目，和游戏开发者没有关系。
