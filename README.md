# Abyssal Lapidary Mods Manager

**English** · [中文说明](#地渊珠宝匠-mods-manager)

![The window of the manager with a few mods](docs/window-en.png)

Installs, updates and manages mods for [Abyssal Lapidary](https://store.steampowered.com/app/3797790/) and starts the game. Made by **Lanti**.

**[Download the latest release](https://github.com/lantijungh/abyssal-lapidary-mods-manager/releases/latest)**

- **Drop a mod on the window to install it.** The manager finds the mods in archives and folders and puts every file where it belongs. It knows UE4SS mods (Lua and C++), BaseMod mods, pak mods, asi plugins and mods that are a single dll.
- **Mods from the Steam Workshop take one click.** When you subscribe to a mod, Steam only downloads it. The manager lists what you have subscribed to, tells you what the mods do, imports them all at once and updates them before the game starts when there is a new version. After you unsubscribe, it asks whether to uninstall the mod as well. Mods that change your save for good are only imported if you tick them yourself. It gets along with WorkshopLoader, and no mod runs twice.
- **Workshop designs are no longer hidden.** With many subscribed mods, the game's messages about them fill the page under Steam Workshop at the Jewellery Bench and leave no room for the designs. Start the game with the manager and they take one line, whoever made the mods. This needs UE4SS and can be switched off under **Workshop**.
- **Runs the installers of mods.** Some mods come with an installer of their own. The manager finds it, also inside a zip, and runs it when you click and confirm. Afterwards it looks at what has changed in the game folder and lists the mod, so that you can switch and uninstall it like all others.
- **You need nobody else's loader or framework.** Many Workshop mods ask you to subscribe to another author's loader or settings page first. You can leave those out, because the manager does the same work itself. UE4SS 4.0.0 comes with it and is installed when a mod needs it. To have it right away, click **Install**: the manager downloads it from GitHub (8.4 MB), and if that fails, it uses the copy that came with it. Older versions of it are updated and a second copy is cleared away. If a mod from elsewhere needs BaseMod or a loader for asi plugins, the manager looks for it in your Downloads folder, on the desktop and in the Workshop folder, and offers to install it too.
- **It finds out what is wrong.** After a crash or an error the manager reads the log of UE4SS and the crash record of the game. It tells you in plain words which mod may be the cause and has buttons to repair it.
- **It tells you whether the mods have loaded.** Once the game runs, it says how many mods have loaded and which ones have not. **Log** opens the mod logs of the last five runs, to read or to send to an author. Your Windows user name is taken out.
- **Step-by-step search.** If nobody knows which mod causes a problem, the manager switches some of them off at a time and you tell it whether the problem is still there. Ten mods take four tries at most, and everything can be put back as it was.
- **Switch, update and uninstall** every mod on its own, or switch all of them off with one click.
- **Conflicts.** See which mods use the same key, replace the same files, are installed twice or do not go together. If you know about a problem and do not mind it, click **Ignore**; you can get it back at any time.
- **Keys.** Click a mod and give it another key, if it has them in a settings file. When two mods use the same key, one click gives one of them a key that no mod uses.
- **Settings.** If a mod has numbers or switches, click it and then **Change settings…**. Some mods have theirs in the game: press Esc, then **Settings** and **Mod settings**.
- **Load order.** Drag the mods into the order you want.
- **Backups.** Files that are replaced or removed go to a backup folder. Your saves are never changed. A mod that you install again gets back the settings you had.
- **Feedback.** The button at the bottom of the window leads to the places where you can report a problem, rate the manager, write a review or give it a star. Now and then a little gem in the window asks for a rating; click **Don't ask again** and it will not come back.
- **Six languages.** English, Russian, Czech, Korean, Simplified and Traditional Chinese. The window uses the language of the game, and the button at the top right changes it.
- **For authors:** pack your mod together with the manager and UE4SS. Players unpack it, open the manager and are done. See [for mod authors](docs/for-mod-authors.md).

It is a manager: apart from that small fix for the designs and the settings page, no mods are inside. If you are looking for mods to begin with, have a look at [Much better smart auto-sort, Facet Planner and Auto-Sort Animation](https://github.com/lantijungh/abyssal-lapidary-mods) by Lanti, and at Ore Marks ([Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3862146615), [GitHub](https://github.com/lantijungh/abyssal-lapidary-mods/releases/latest)), Jewellery Lock ([Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3862526695), [GitHub](https://github.com/lantijungh/abyssal-lapidary-mods/releases/latest)) and Gramophone ([Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3862564004), [GitHub](https://github.com/lantijungh/abyssal-lapidary-mods/releases/latest)).

Mods by other authors who agreed to a link here:

- [AllGemsStack](https://github.com/Milk3ton/Abyssal-Lapidary-AllGemsStack) by Milk3ton: lets the effects of several gems stack.
- [CounterTools](https://github.com/illusoryRealist/AbyssalLapidary-CounterTools) by illusoryRealist: less clicking when you test, polish and chisel, and jewellery sets that switch by themselves.

Mods run code on your computer. Only import them from sources you trust.

## Getting started

1. Download `AbyssalLapidaryModsManager.zip` from the [releases](https://github.com/lantijungh/abyssal-lapidary-mods-manager/releases/latest) and unpack the whole zip into a folder where it can stay. The exe needs the `UE4SS` folder beside it and offers to download it if it is missing.
2. Exit the game, open `AbyssalLapidaryModsManager.exe` and drop the mods you have downloaded on the window. If you have subscribed to mods on the Workshop, the manager asks whether to import them. Mods that are in the game folder already show up by themselves.
3. Click **Play**.

It is made for 64-bit Windows 10 and 11 and has only been tried on Windows 11 so far.

**From the Steam Workshop:**

1. Subscribe to [the manager](https://steamcommunity.com/sharedfiles/filedetails/?id=3860996238), wait until Steam has downloaded it, and quit the game.
2. Press Win+R, paste this line and press Enter:
   ```
   C:\Program Files (x86)\Steam\steamapps\workshop\content\3797790\3860996238\AbyssalLapidaryModsManager.exe
   ```
3. Click **Import and play**. The mods you have subscribed to are installed, and the game starts.

If the game is on another drive, put your Steam library in front of `\steamapps`, for example `D:\SteamLibrary`. If you do not know where that is, right-click the game in Steam, choose **Manage > Browse local files**, go up two folders to `steamapps`, open `workshop\content\3797790\3860996238` and double-click `AbyssalLapidaryModsManager.exe`. The manager can put a shortcut on your desktop for the next time. Close it when you are done, because Steam cannot update it while it is open. If you unsubscribe, the manager goes away and the mods stay in the game.

**On Linux and Steam Deck:** start the game in Steam once and quit it. Subscribe to the manager, open a terminal (on a Steam Deck in desktop mode), paste this line and press Enter:

```
bash ~/.steam/steam/steamapps/workshop/content/3797790/3860996238/linux.sh
```

The manager opens, and from then on it is in your application menu, too. If the game is on another drive or an SD card, or if you have the zip from this page, type `bash` and a space, drag `linux.sh` from the folder of the manager into the terminal and press Enter. For an SD card in a Steam Deck, this line should do as well: `bash /run/media/*/*/steamapps/workshop/content/3797790/3860996238/linux.sh`. You need no launch options: Proton does not use the `dwmapi.dll` in the game folder unless it is told to, and the manager sets this up for you. With Steam from Flatpak or Snap, `linux.sh` does not work. Add `AbyssalLapidaryModsManager.exe` to Steam as a non-Steam game there and force the use of a Proton version under **Compatibility**. This is new and was not tried in the real game yet, so please [tell us](https://github.com/lantijungh/abyssal-lapidary-mods-manager/issues) if something goes wrong.

**If Windows or your antivirus complains:** the exe has no digital signature, so Windows may warn you about an unknown publisher. Some antivirus programs, Microsoft Defender among them, have also taken earlier versions for malware and removed them. Names with `!ml` at the end, such as `Wacatac.B!ml`, come from a guess by machine learning, not from a known virus. Since v2.3.0 nothing is packed into the exe any more: UE4SS lies beside it as plain files. We hope that this helps, but we cannot promise that no program will complain. Please do not switch your protection off. Compare the SHA-256 of your file with the one in the release notes to be sure that nobody has changed it, and tell us about it. All of the source code is here, and you can [build the exe yourself](#building-it-yourself).

The **Manual** button in the window explains everything else.

![The mods from the Steam Workshop, with buttons to import and update them](docs/workshop-en.png)
![The question before mods are imported, with a tick for each of them](docs/import-en.png)
![The problems with mods and the buttons that repair them](docs/check-en.png)
![Another key for a mod, with the keys that no mod uses](docs/keys-en.png)
![The step-by-step search for the mod behind a problem](docs/search-en.png)

## What it changes on your computer

In the `GCMC` folder of the game:

| What | Where |
|---|---|
| UE4SS | `Binaries\Win64\dwmapi.dll` and `Binaries\Win64\ue4ss`. A second copy in `Win64` is moved to the backup. |
| UE4SS mods | `Binaries\Win64\ue4ss\Mods` |
| The fix for the Workshop designs | `Binaries\Win64\ue4ss\Mods\ManagerWorkshopFix`. The manager puts it there when it starts the game, unless you have switched it off under **Workshop**. |
| The settings of mods | `Binaries\Win64\ue4ss\Mods\GCMCModSettings`, the page in the game, and `Binaries\Win64\ue4ss\Mods\ManagerValues`, the numbers you have chosen. Both are made by the manager, only there while a mod needs them, and gone afterwards. |
| BaseMod mods | `Binaries\Win64\ue4ss\BaseMod\BaseMods`, in `BaseMods.off` while they are disabled |
| Pak mods | `Content\Paks\~mods` or `Content\Paks\LogicMods`, with `.off` at the end of the name while they are disabled |
| Asi plugins | `Binaries\Win64\plugins` and the dll that loads them, also with `.off` while they are disabled |
| Mods that are a dll | `Binaries\Win64`, under a name such as `version.dll`, also with `.off` while they are disabled |

`dwmapi.dll` gets `.off` too while the step-by-step search tries the game without UE4SS.

Outside of it:

- `%LOCALAPPDATA%\AbyssalLapidaryLauncher`: backups, copies of your saves, its own log, the mod logs of the last five runs, your choices, and notes on the mods you have added.
- `%LOCALAPPDATA%\GCMC\Saved`: for two mods, Ore Torch and Auction Rival Forecast, a small text file that tells them where a part of theirs is. Their own installers write the same files.
- A shortcut on your desktop if you create one.
- On Linux only: one entry in the Wine settings of this game, `Software\Wine\AppDefaults\GCMC-Win64-Shipping.exe\DllOverrides`, so that it loads the dll beside it. When the manager runs in a prefix of its own, it adds the entry to `steamapps/compatdata/3797790/pfx/user.reg` and keeps a copy of that file in its backup folder. `linux.sh` makes that prefix, about 300 MB, in `~/.local/share/AbyssalLapidaryModsManager`, where the settings and backups of the manager are then, and puts the manager into your application menu (`~/.local/share/applications/abyssal-lapidary-mods-manager.desktop`).

It reads the folder in which Steam keeps the Workshop items of this game, to list the mods in them, and never changes anything there. It only looks into your Downloads folder and the desktop when a mod needs something that is missing. It reads the log of UE4SS and the crash records of the game to find the cause of a problem. Nothing of this leaves your computer.

It does not overwrite files of the game and sends nothing. It runs the installer of a mod only after you have clicked and confirmed. It goes online only to download UE4SS from GitHub, and only when you click for it. **Uninstall all…** removes every mod, and UE4SS as well if you leave the box ticked.

## Known limits

- It was made for game version 1.0.8c with UE4SS v4.0.0. After a game update some mods need an update by their authors.
- Importing, switching and uninstalling were tried with about thirty mods by other authors, of all the kinds above and seven of them from the Workshop, in a copy of the game folder. The real game has started with 23 of them switched on at once, but they were not played one by one. Whether a mod works in your version of the game is up to the mod.
- The fix for the Workshop designs has been tried in the real game with nineteen subscribed mods, but not yet with designs among them.
- On Linux it was tried with GE-Proton 11 and a stand-in for the game, not with the real game, the Steam client or a Steam Deck.
- While WorkshopLoader is on, it puts the pak mods you have subscribed to back into the game, even if you have disabled them in the manager. The manager tells you when this happens.
- The manager stands in for every loader and framework that mods on the Workshop asked for on 30 December 2026. It uses its own code, no files of their authors are inside. If a newer mod needs something else, the manager tells you what is missing.
- The page **Mod settings** in the game has been tried with a stand-in for the game, not in the real one yet.
- BaseMod, which some mods from outside the Workshop need, does not come with the manager. [Ultimate ASI Loader](https://github.com/ThirteenAG/Ultimate-ASI-Loader/releases/latest) is free to share, but it is not in the download either, because Microsoft Defender blocked a trial version that had it inside. Download them once, and the manager installs them with the first mod that needs them.
- A crash record does not always tell which mod was the cause. The step-by-step search helps then.
- Zip files normally work. 7z and rar depend on your version of Windows. If one cannot be opened or has a password, unpack it yourself and drop the folder on the window.
- An installer does what its author has made it do, and the manager cannot tell beforehand what that is. It keeps a copy of the mod files that an installer replaces or deletes, except for files over 64 MB. It only sees changes in the game folder.
- The manager reads the files of the mods to find conflicts and does not run them. Unless the author has listed them, it cannot tell the keys in a dll or asi, keys that a mod only chooses while it runs, and keys that a mod keeps looking at by itself instead of registering them with UE4SS.

## Feedback

Tell us what did not work or what you miss: [report it here on GitHub](https://github.com/lantijungh/abyssal-lapidary-mods-manager/issues/new?template=feedback.yml) or [comment on the Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3860996238). **Feedback** in the window has the same links and can copy the versions of your game and mods for you to paste. If you like the manager, a rating on the Workshop or a star here helps others to find it.

## Building it yourself

```powershell
powershell -ExecutionPolicy Bypass -File src\build.ps1
```

Windows brings everything it needs, as it uses the C# compiler of the .NET Framework. The result is in `dist`: the folder with the manager and the zip of it. The notes at the top of [build.ps1](src/build.ps1) tell what the files are for, and `src\check-texts.ps1` finds texts that are missing in one of the languages. The translations are plain text files, `src\en.txt` and its neighbours, so corrections are easy to make and welcome.

## Credits and licenses

- **冬眠**: the original installer, and the design and crystal artwork that this window is based on. © 冬眠, used with permission and not covered by the MIT license.
- **Lanti**: the manager. [MIT license](LICENSE).
- [UE4SS](https://github.com/UE4SS-RE/RE-UE4SS) by the UE4SS-RE project. MIT license.

This is a fan project and has no connection to the developers of the game.

---

# 地渊珠宝匠 Mods Manager

[English](#abyssal-lapidary-mods-manager) · **中文说明**

![管理器的窗口，装了几个模组](docs/window-zh.png)

装好、更新和管理[《地渊珠宝匠》](https://store.steampowered.com/app/3797790/)的模组，再启动游戏。 **Lanti** 制作。

**[下载最新版](https://github.com/lantijungh/abyssal-lapidary-mods-manager/releases/latest)**

- **把模组拖进窗口就能装。** 管理器会从压缩包和文件夹里找出模组，把每个文件放到正确的位置。支持 UE4SS 模组（Lua 和 C++）、BaseMod 模组、pak 模组、asi 插件，以及只有一个 dll 的模组。
- **创意工坊的模组一键导入。** 点了订阅，Steam 只会把模组下载下来。管理器会列出你订阅的模组，写明它们是做什么的，一次全部导入，作者更新以后，启动游戏时自动更新。取消订阅以后，它会问要不要把那个模组也从游戏里卸载。会永久改动存档的模组，要你自己勾选才会导入。和 WorkshopLoader 也能一起用，同一个模组不会运行两次。
- **能运行模组自带的安装程序。** 有的模组要用自己的安装程序来装。管理器会把它找出来，放在压缩包里的也行，你点一下、确认以后就运行。装完它会看看游戏文件夹里多了什么，把模组列出来，和别的模组一样能开关和卸载。
- **工坊饰品不再被挡住。** 订阅的模组多了，首饰工作台里「创意工坊」的饰品会被游戏的一长串提示挡住。用管理器启动游戏，提示就只占一行，不管模组是谁做的。要装了 UE4SS 才有用，在「**工坊订阅**」里可以关掉。
- **不用另外下别人的前置。** 很多工坊模组会让你先订阅别人的加载器或者设置页。用管理器就不用订阅，这些事它自己会做。UE4SS v4.0.0 也自带，有模组需要时自动装好。想先装上，就点「安装」，管理器会从 GitHub 下载（8.4 MB），下不了就用自带的那份。旧版的 UE4SS 自动更新，重复的那份自动清理。工坊以外的模组还需要 BaseMod 或者 asi 加载器时，管理器会在下载文件夹、桌面和创意工坊文件夹里找，找到就问你要不要一起装上。
- **帮你排错。** 游戏闪退或者模组报错以后，管理器会读 UE4SS 的日志和游戏的闪退记录，用大白话告诉你可能是哪个模组的问题，旁边就有修复的按钮。
- **告诉你模组加载了没有。** 游戏启动以后，会说几个已加载、哪个没有加载成功。点「**查看日志**」可以打开最近五次的模组日志，自己看或者发给作者都行，里面没有你的 Windows 用户名。
- **逐步排查。** 不知道是哪个模组的问题时，管理器每次只开一部分模组，你告诉它问题还在不在。十个模组最多试四次，最后可以恢复原样。
- **每个模组单独开关、更新和卸载**，也可以一次全部停用。
- **检查冲突**，看看哪些模组用了同一个按键、替换了同样的文件、装了两份，或者不能一起用。已经知道的问题可以点「**忽略**」，随时能找回来。
- **更改按键。** 模组把按键写在设置文件里的，点开它就能换成别的键。两个模组用同一个键时，点一下就能把其中一个换成没有模组用的键。
- **更改设置。** 有的模组能改数字和开关：点开它，再点「**更改设置…**」。有的在游戏里改：按 Esc，点「**设置**」，再点「**Mod设置**」。
- **加载顺序**，上下拖动就能调整。
- **自动备份**，替换或移除的文件都放进备份文件夹，不改动存档。卸载过的模组再装回来，会放回你上次用的设置。
- **反馈和评价：** 窗口下面的按钮会带你去反馈问题、去工坊点赞、写评价和到 GitHub 点星的地方。偶尔会有一颗小宝石在窗口里求好评，点「**别再弹了**」，它就不会再来。
- **六种语言：** 简体中文、繁体中文、英语、俄语、韩语和捷克语。窗口跟随游戏的语言，也可以点右上角的按钮换。
- **给模组作者：** 可以把你的模组和管理器、UE4SS 一起打包，玩家解压后打开就能装。见[给模组作者](docs/for-mod-authors.md#给模组作者)。

这里只有管理器，除了上面这个小修复和设置页，不带任何模组。想先找几个模组用，可以看看 Lanti 的[更好的整理、刻面估价和整理动画](https://github.com/lantijungh/abyssal-lapidary-mods)，还有矿石标记（[创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3862146615)、[GitHub 下载页](https://github.com/lantijungh/abyssal-lapidary-mods/releases/latest)）、首饰上锁（[创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3862526695)、[GitHub 下载页](https://github.com/lantijungh/abyssal-lapidary-mods/releases/latest)）和留声机（[创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3862564004)、[GitHub 下载页](https://github.com/lantijungh/abyssal-lapidary-mods/releases/latest)）。

下面是别的作者做的，作者同意放在这里：

- [AllGemsStack](https://github.com/Milk3ton/Abyssal-Lapidary-AllGemsStack)，Milk3ton 做的：多颗宝石的效果可以叠加。
- [CounterTools](https://github.com/illusoryRealist/AbyssalLapidary-CounterTools)，illusoryRealist 做的：检测、抛光、凿矿少点很多下，饰品套装会自动换。

模组能在你的电脑上运行代码，请只导入信任的来源。

## 开始使用

1. 从[发布页](https://github.com/lantijungh/abyssal-lapidary-mods-manager/releases/latest)下载 `AbyssalLapidaryModsManager.zip`，全部解压到一个固定的文件夹。exe 要和旁边的 `UE4SS` 文件夹放在一起，少了它时，管理器会问你要不要下载。
2. 退出游戏，打开 `AbyssalLapidaryModsManager.exe`，把下载的模组拖进窗口。在创意工坊订阅过模组的话，管理器会问要不要导入它们。游戏里已经装好的模组会直接列出来。
3. 点「**一键启动**」进游戏。

适用于 64 位的 Windows 10 和 11，目前只在 Windows 11 上试过。

**从创意工坊安装：**

1. 订阅[管理器](https://steamcommunity.com/sharedfiles/filedetails/?id=3860996238)，等 Steam 下载完，再退出游戏。
2. 按 Win+R，粘贴这一行，按回车：
   ```
   C:\Program Files (x86)\Steam\steamapps\workshop\content\3797790\3860996238\AbyssalLapidaryModsManager.exe
   ```
3. 点「**导入并启动游戏**」。订阅的模组会装好，直接进游戏。

游戏装在别的盘的话，把 `\steamapps` 前面换成你的 Steam 库，例如 `D:\SteamLibrary`。不知道 Steam 库在哪里，就在 Steam 里右键点游戏，选「**管理 > 浏览本地文件**」，往上退两层，到 `steamapps` 文件夹，再打开 `workshop\content\3797790\3860996238`，双击里面的 `AbyssalLapidaryModsManager.exe`。它可以在桌面放一个快捷方式，以后从桌面打开就行。用完请关掉，因为它开着的时候 Steam 没法更新它。取消订阅以后，管理器会消失，已经装好的模组还在游戏里。

**Linux 和 Steam Deck：** 先在 Steam 里启动过一次游戏，再退出。订阅管理器，打开终端（Steam Deck 要先切换到桌面模式），粘贴这一行，按回车：

```
bash ~/.steam/steam/steamapps/workshop/content/3797790/3860996238/linux.sh
```

管理器会打开，也会加进应用菜单，以后从那里打开就行。游戏在存储卡或别的盘上，或者用的是这里下载的 zip，就输入 `bash` 和一个空格，把管理器文件夹里的 `linux.sh` 拖进终端，再按回车。游戏在 Steam Deck 的存储卡上时，粘贴这一行应该也行：`bash /run/media/*/*/steamapps/workshop/content/3797790/3860996238/linux.sh`。不用自己加启动选项：Proton 默认不用游戏文件夹里的 `dwmapi.dll`，管理器会替你设好。Steam 是 Flatpak 或 Snap 版的话，`linux.sh` 用不了，请在 Steam 里用「添加非 Steam 游戏」加入 `AbyssalLapidaryModsManager.exe`，再在「**兼容性**」下面强制使用一个 Proton。这是新加的，还没有在真的游戏里试过，遇到问题请[告诉我们](https://github.com/lantijungh/abyssal-lapidary-mods-manager/issues)。

**Windows 或杀毒软件报警时：** exe 没有数字签名，Windows 可能提示未知发布者。有些杀毒软件，包括 Windows 自带的 Defender，还曾经把以前的版本误认成木马删掉。名字最后带 `!ml` 的，例如 `Wacatac.B!ml`，来自机器学习的猜测，不是认出了某个已知的病毒。从 v2.3.0 起，exe 里不再塞别的文件，UE4SS 直接放在旁边，希望能少一些误报，但不能保证完全不报。请不要为此关掉防护。先核对文件的 SHA-256 和发布说明里的是否一样，确认文件没有被人改过，再告诉我们。全部源代码都在这里，也可以[自己编译](#自己编译)。

其他用法，点窗口里的「**使用说明**」查看。

![在创意工坊订阅的模组，可以一键导入和更新](docs/workshop-zh.png)
![导入模组之前的询问，可以逐个勾选](docs/import-zh.png)
![模组的问题，和修复它们的按钮](docs/check-zh.png)
![给模组换一个键，旁边写着哪些键还没有模组用](docs/keys-zh.png)
![逐步排查，找出有问题的模组](docs/search-zh.png)

## 它会改动什么

游戏文件夹的 `GCMC` 里：

| 内容 | 位置 |
|---|---|
| UE4SS | `Binaries\Win64\dwmapi.dll` 和 `Binaries\Win64\ue4ss`。`Win64` 里重复的那份会移到备份 |
| UE4SS 模组 | `Binaries\Win64\ue4ss\Mods` |
| 让工坊饰品不被挡住的小修复 | `Binaries\Win64\ue4ss\Mods\ManagerWorkshopFix`，管理器启动游戏时放进去，在「**工坊订阅**」里可以关掉 |
| 模组的设置 | 游戏里的设置页在 `Binaries\Win64\ue4ss\Mods\GCMCModSettings`，你选的数字在 `Binaries\Win64\ue4ss\Mods\ManagerValues`。都是管理器自己写的，有模组要用时才有，用不到了会自动移走 |
| BaseMod 模组 | `Binaries\Win64\ue4ss\BaseMod\BaseMods`，停用时移到 `BaseMods.off` |
| pak 模组 | `Content\Paks\~mods` 或 `Content\Paks\LogicMods`，停用时文件名后面加上 `.off` |
| asi 插件 | `Binaries\Win64\plugins` 和加载它的 dll，停用时也加上 `.off` |
| 只有一个 dll 的模组 | `Binaries\Win64`，文件名是 `version.dll` 之类，停用时也加上 `.off` |

逐步排查时，如果要试试没有 UE4SS 的游戏，`dwmapi.dll` 也会暂时加上 `.off`。

别的地方：

- `%LOCALAPPDATA%\AbyssalLapidaryLauncher`：备份、存档的副本、管理器自己的日志、最近五次的模组日志、你的选择，以及你导入的模组的资料。
- `%LOCALAPPDATA%\GCMC\Saved`：「手电照到什么矿」和「拍卖对手预测」这两个模组，要靠这里的一个小文本文件找到自己的一部分。它们自己的安装程序写的也是同样的文件。
- 你创建快捷方式时，桌面上会多一个快捷方式。
- 只在 Linux 上：这个游戏的 Wine 设置里会多一项 `Software\Wine\AppDefaults\GCMC-Win64-Shipping.exe\DllOverrides`，让它加载旁边的那个 dll。管理器和游戏不在同一个前缀里时，写在 `steamapps/compatdata/3797790/pfx/user.reg`，原来的文件会在备份文件夹里留一份。`linux.sh` 会在 `~/.local/share/AbyssalLapidaryModsManager` 建这个前缀，大约 300 MB，管理器的设置和备份也在里面，还会把管理器加进应用菜单（`~/.local/share/applications/abyssal-lapidary-mods-manager.desktop`）。

它会读 Steam 为这个游戏下载的创意工坊文件夹，列出里面的模组，不会改动那里的文件。只有模组缺少前置时，它才会去下载文件夹和桌面找。它会读 UE4SS 的日志和游戏的闪退记录来找问题的原因。这些内容都不会离开你的电脑。

它不会覆盖游戏本身的文件，也不上传任何东西。模组自带的安装程序，要你点了并且确认以后才会运行。只有你点按钮装 UE4SS 时，它才会联网，从 GitHub 下载。「**全部卸载…**」会移除所有模组，保留勾选时连 UE4SS 一起移除。

## 已知的限制

- 它是按游戏 1.0.8c 和 UE4SS v4.0.0 做的。游戏更新后，有的模组要等作者更新。
- 用三十个左右别人做的模组试过导入、开关和卸载，上面几种都有，其中七个来自创意工坊。试的时候用的是模拟的游戏文件夹。也在真的游戏里同时开过其中 23 个，能正常进游戏，但没有逐个试玩。模组支持哪个版本的游戏，要看模组本身。
- 让工坊饰品不被挡住的修复，在真的游戏里用十九个订阅的模组试过，当时还没有订阅饰品。
- 在 Linux 上只用 GE-Proton 11 和一个替身程序试过，没有用真的游戏、Steam 客户端和 Steam Deck 试过。
- WorkshopLoader 开着的时候，会把你订阅的 pak 模组重新放进游戏，就算你已经在管理器里停用了它。出现这种情况时，管理器会告诉你。
- 到 2026 年 12 月 30 日为止，工坊模组要的加载器和框架，管理器都能代替。用的是它自己的代码，没有带别的作者的文件。更新的模组要是用了别的前置，管理器会告诉你缺什么。
- 游戏里的「**Mod设置**」页只用替身程序试过，还没有在真的游戏里试过。
- 管理器没有带 BaseMod，有的工坊以外的模组要用它。[Ultimate ASI Loader](https://github.com/ThirteenAG/Ultimate-ASI-Loader/releases/latest) 可以自由转发，但也没有放进来，因为带着它的试用版被 Defender 拦下了。你下载一次，管理器会在第一个需要它的模组装上时一起装好。
- 闪退记录不一定写着是哪个模组的问题。这时可以用逐步排查。
- zip 一般都能打开。7z 和 rar 要看 Windows 的版本，打不开时请先解压，再把文件夹拖进窗口。有密码的压缩包也要先自己解压。
- 安装程序会做什么，由它的作者决定，管理器事先看不出来。它换掉或删掉的模组文件，管理器会留一份备份，超过 64 MB 的除外。管理器只看得到游戏文件夹里的变化。
- 检查冲突靠读取模组的文件，不会运行它们。有些按键读不出来，除非作者写明：dll 和 asi 里的，运行时才决定的，还有模组自己一直在查看、没有向 UE4SS 登记的。

## 反馈和评价

哪里不好用，或者想要什么功能，都可以说：[在 GitHub 上反馈](https://github.com/lantijungh/abyssal-lapidary-mods-manager/issues/new?template=feedback.yml)，或者[在 Steam 创意工坊留言](https://steamcommunity.com/sharedfiles/filedetails/?id=3860996238)。窗口里的「**反馈和评价**」有同样的链接，还能复制游戏和模组的版本，方便你贴上。觉得好用，就在创意工坊点个赞，或者在这里点个星标，让更多人看到。

## 自己编译

```powershell
powershell -ExecutionPolicy Bypass -File src\build.ps1
```

用的是 Windows 自带的 .NET Framework 编译器，不用另外安装东西，结果在 `dist` 里，有放着管理器的文件夹和它的 zip。各个文件的用途，见 [build.ps1](src/build.ps1) 开头的说明。`src\check-texts.ps1` 会找出哪种语言还缺哪些文字。译文都在 `src\en.txt` 和旁边几个文本文件里，看到译得不对的地方，欢迎指出来或直接改。

## 署名和许可

- **冬眠**：原安装器，以及这个窗口沿用的界面设计和水晶画面。© 冬眠，经本人同意使用，不在 MIT 许可范围内。
- **Lanti**：管理器。[MIT 许可](LICENSE)。
- [UE4SS](https://github.com/UE4SS-RE/RE-UE4SS)：UE4SS-RE 项目，MIT 许可。

这是玩家自制的项目，和游戏开发者没有关系。
