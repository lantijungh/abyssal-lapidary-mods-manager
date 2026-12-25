-- 这是地渊珠宝匠 Mods Manager 放进来的小修复。订阅的模组多了，首饰工作台里「创意工坊」的饰品会被游戏的提示挡住，
-- 有了它，那些提示只占一行。它只改屏幕上的这段字，不改玩法，也不碰存档。
-- 不想要的话，在管理器的「工坊订阅」里去掉下面的勾。只删掉这个文件夹，下次用管理器启动游戏时还会放回来。
--
-- A small fix by the Abyssal Lapidary Mods Manager. With many subscribed mods the game's messages about them hide the designs
-- under Steam Workshop at the Jewellery Bench. With this they take one line. Only that text on the screen changes, not the
-- game and not the saves.
-- To get rid of it, clear its tick under "Workshop" in the manager. If you only delete this folder, it comes back the next
-- time the manager starts the game.
--
-- https://github.com/lantijungh/abyssal-lapidary-mods-manager

local NAME = "ManagerWorkshopFix"
local function log(fmt, ...)
  local s = "[" .. NAME .. "] " .. fmt:format(...) .. "\n"
  print(utf8.len(s) and s or (s:gsub("[\x80-\xff]", "?"))) -- UE4SS stops at anything but UTF-8
end

if not (LoopInGameThreadWithDelay and RegisterLoadMapPreHook) then return log("needs UE4SS v4.0.0") end

-- UE4SS gives the path in UTF-8, but Lua opens files in the letters of the player's Windows, and finds nothing with a Steam
-- library in a folder such as D:\游戏. The game runs in the folder of its exe: from there the way has plain letters only.
local root = debug.getinfo(1, "S").source:gsub("^@", ""):match("^(.*[\\/])") or ""
local here = io.open(root .. "workshop.lua", "r")
if here then here:close() else root = "ue4ss/Mods/" .. NAME .. "/Scripts/" end

dofile(root .. "workshop.lua")(NAME, log)
log("ready")
