#!/bin/bash
# Opens the manager on Linux and Steam Deck. In a terminal:  bash linux.sh
# It uses the Proton that Steam uses for the game, so the game has to have run once. The manager gets a small Windows of its own,
# in ~/.local/share/AbyssalLapidaryModsManager, where its settings and backups are, and a place in the application menu for the next time.

[ -n "$BASH_VERSION" ] || exec bash "$0" "$@"   # started with sh

app=3797790 its=3860996238 name='Abyssal Lapidary Mods Manager'
here=$(cd "$(dirname "$0")" && pwd -P)
exe=$here/AbyssalLapidaryModsManager.exe
data=${XDG_DATA_HOME:-$HOME/.local/share}
own=$data/AbyssalLapidaryModsManager

# say <in Chinese> <in English>: in the terminal, or as a notification when it was opened from the menu
say() {
  local t=$2
  case ${LC_ALL:-${LC_MESSAGES:-$LANG}} in zh*) t=$1 ;; esac
  echo "$t"
  [ -t 1 ] || notify-send "$name" "$t" 2>/dev/null
}
stop() { say "$@"; exit 1; }
# value <file of Steam> <key>: every value with this key
value() { sed -n 's/^[[:space:]]*"'"$2"'"[[:space:]]*"\(.*\)"[[:space:]]*$/\1/p' "$1" 2>/dev/null; }

[ -f "$exe" ] || stop "找不到 AbyssalLapidaryModsManager.exe，它要和 linux.sh 在同一个文件夹里。" "AbyssalLapidaryModsManager.exe is missing. It has to be in the same folder as linux.sh."
# only the manager itself has a Windows path. Proton has the name in its command line, too, and stays until every folder that the manager opened is closed
if pgrep -u "$UID" -f '^[A-Za-z]:.*\\AbyssalLapidaryModsManager\.exe' >/dev/null; then say "管理器已经开着了。" "The manager is open already."; exit 0; fi

# Steam, and the library with the game: where Steam keeps its appmanifest. When a game is moved, files of mods can stay in the old folder
steam='' lib=''
for s in "$HOME/.local/share/Steam" "$HOME/.steam/steam" "$HOME/.steam/root"; do
  [ -d "$s/steamapps" ] || continue
  s=$(cd "$s" && pwd -P)
  libs=("$s")
  while IFS= read -r l; do [ "$l" = "$s" ] || libs+=("$l"); done < <(value "$s/steamapps/libraryfolders.vdf" path)
  for l in "${libs[@]}"; do
    if [ -f "$l/steamapps/appmanifest_$app.acf" ]; then steam=$s lib=$l; break 2; fi
  done
done
if [ -z "$steam" ]; then
  if [ -d "$HOME/.var/app/com.valvesoftware.Steam" ] || [ -d "$HOME/snap/steam" ]; then
    stop "Steam 是 Flatpak 或 Snap 版时，linux.sh 用不了。请在 Steam 里把管理器添加成非 Steam 游戏，做法见使用说明第一节。" "linux.sh does not work with Steam from Flatpak or Snap. Add the manager to Steam as a non-Steam game, see part 1 of Manual.txt."
  fi
  stop "在 Steam 库里没有找到《地渊珠宝匠》。" "Abyssal Lapidary was not found in your Steam libraries."
fi

# the Proton of the game: Steam starts it with a whole path, and Proton writes down where its fonts are. Up from there is the folder with the file proton
proton=$(sed -n 2p "$lib/steamapps/compatdata/$app/config_info" 2>/dev/null)
while [[ $proton == */* && ! -f $proton/proton ]]; do proton=${proton%/*}; done
[ -f "$proton/proton" ] || stop "先在 Steam 里启动一次游戏，退出以后再来。" "Start the game in Steam once, quit it, and try again."

# the container that this Proton wants to run in. Some systems, such as Ubuntu 24.04, only let Steam itself make it. Proton runs without it, too
box=()
need=$(value "$proton/toolmanifest.vdf" require_tool_appid)
if [ -n "$need" ]; then
  for l in "${libs[@]}"; do
    entry=$l/steamapps/common/$(value "$l/steamapps/appmanifest_$need.acf" installdir)/_v2-entry-point
    [ -f "$entry" ] || continue
    check=${entry%/*}/pressure-vessel/bin/steam-runtime-check-requirements
    if [ ! -x "$check" ] || "$check" >/dev/null 2>&1; then box=("$entry" --verb=waitforexitandrun --); fi
    break
  done
fi

mkdir -p "$own/$its" "$data/applications" || exit 1
quoted=$(printf '%s' "$here/linux.sh" | sed 's/\\/\\\\\\\\/g; s/["`$]/\\\\&/g; s/%/%%/g')
printf '%s\n' '[Desktop Entry]' 'Type=Application' "Name=$name" "Exec=bash \"$quoted\"" 'Icon=applications-games' 'Categories=Game;' > "$data/applications/abyssal-lapidary-mods-manager.desktop"

# what Steam sets for a program that was added by hand
unset SteamAppId
export SteamGameId=$its STEAM_COMPAT_APP_ID=0 STEAM_COMPAT_DATA_PATH=$own/$its STEAM_COMPAT_CLIENT_INSTALL_PATH=$steam STEAM_COMPAT_MOUNTS=$here
paths=$(printf '%s/steamapps:' "${libs[@]}")
export STEAM_COMPAT_LIBRARY_PATHS=${paths%:}
cd "$here" || exit 1
echo "$proton, ${box[0]:-without a container}" > "$own/linux.log"
# run, not waitforexitandrun: that one waits, without a word, until everything that the manager opened the last time is closed
setsid "${box[@]}" "$proton/proton" run "$exe" "$@" >> "$own/linux.log" 2>&1 < /dev/null &

say "正在打开管理器，第一次要多等一会儿。以后在应用菜单里也能打开它。一直没有打开的话，请把 $own/linux.log 发给我们。" "Opening the manager. The first time takes a little longer. From now on it is in your application menu, too. If it does not open, please send us $own/linux.log."
pgrep -x steam >/dev/null || say "Steam 还没有开。启动游戏以前，先打开 Steam。" "Steam is not running. Open it before you start the game."
exit 0   # also where there is no notify-send
