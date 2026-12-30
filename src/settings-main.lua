-- 地渊珠宝匠 Mods Manager 放进来的「Mod设置」页。有些模组把自己的设置放在 GCMCModSettings 的页面里，有了它，这些模组不用另外下载前置。
-- 它只认 GCMCModSettings 公开的接口，代码是另外写的。装了原来的 GCMCModSettings，就用原来的，管理器不会动这个文件夹。
-- 没有模组用到它时，管理器会自己把它收走。打开方法：Esc → 设置 → Mod设置。
--
-- The settings page of the Abyssal Lapidary Mods Manager. Some mods have their settings on a page of GCMCModSettings. With this
-- one they need no other download. It answers the same calls, but its code was written separately. If you install the real
-- GCMCModSettings, that one is used, and the manager does not touch this folder.
-- The manager takes it away by itself when no mod needs it. To open the page: Esc > Settings > Mod settings.
--
-- https://github.com/lantijungh/abyssal-lapidary-mods-manager

local NAME = "GCMCModSettings"
local WORDS = {
  en = { page = "Mod settings", mod = "Mod", save = "Load a save first, then you can change the settings of this mod here.", wrong = "The page of this mod does not work. UE4SS.log says why." },
  zh = { page = "Mod设置", mod = "模组", save = "先进入存档，再来改这个模组的设置。", wrong = "这个模组的设置页出错了，原因写在 UE4SS.log 里。" },
  ["zh-Hant"] = { page = "Mod設定", mod = "模組", save = "先進入存檔，再來改這個模組的設定。", wrong = "這個模組的設定頁出錯了，原因寫在 UE4SS.log 裡。" },
  ru = { page = "Настройки модов", mod = "Мод", save = "Сначала загрузите сохранение, потом здесь можно будет изменить настройки этого мода.", wrong = "Страница этого мода не работает. Причина записана в UE4SS.log." },
  ko = { page = "모드 설정", mod = "모드", save = "먼저 저장 파일을 불러오세요. 그다음 여기서 이 모드의 설정을 바꿀 수 있습니다.", wrong = "이 모드의 설정 페이지에 오류가 있습니다. 원인은 UE4SS.log에 있습니다." },
  cs = { page = "Nastavení modů", mod = "Mod", save = "Nejdřív načtěte uloženou hru, pak tu půjde změnit nastavení tohoto modu.", wrong = "Stránka tohoto modu nefunguje. Příčina je v UE4SS.log." },
}
-- These pages work without a save as well, on the title screen. The others look at things that are only there in a loaded one.
local ANYWHERE = { ConsumableMerge = true, RadianceUpgrade = true, UnityGrowth = true, OreLens = true, Catalysis = true }

local function log(fmt, ...)
  local s = "[" .. NAME .. "] " .. fmt:format(...) .. "\n"
  print(utf8.len(s) and s or (s:gsub("[\x80-\xff]", "?"))) -- UE4SS stops at anything but UTF-8
end
if not (LoopInGameThreadWithDelay and RegisterLoadMapPreHook) then log("needs UE4SS v4.0.0") return end

-- UE4SS gives the path in UTF-8, but Lua opens files in the letters of the player's Windows, and finds nothing with a Steam
-- library in a folder such as D:\游戏. The game runs in the folder of its exe: from there the way has plain letters only.
local root = debug.getinfo(1, "S").source:gsub("^@", ""):match("^(.*[\\/])") or ""
local here = io.open(root .. "api.lua", "r")
if here then here:close() else root = "ue4ss/Mods/" .. NAME .. "/Scripts/" end
local _, M = dofile(root .. "api.lua")
local look = dofile(root .. "theme.lua")
local alive, ask, tell = M.alive, M.ask, M.tell
tell("open", nil)

local COLLAPSED, SHOWN = 1, 4 -- ESlateVisibility, 4: clicks go to what is in it
local PALE, GOLD = { R = 0.86, G = 0.82, B = 0.74, A = 1 }, { R = 0.92, G = 0.72, B = 0.42, A = 1 }
local function pad(l, t, r, b) return { Left = l, Top = t, Right = r, Bottom = b } end

local function find(path)
  local o = StaticFindObject(path)
  if alive(o) then return o end
  error("the game has no " .. path, 0)
end
local function part(o, name) -- a part that is missing does not come back as nil but as a null object
  local p = o[name]
  if alive(p) then return p end
  error("the game has no " .. name, 0)
end
local function words(menu)
  local code = find("/Script/Engine.Default__KismetInternationalizationLibrary"):GetCurrentLanguage():ToString()
  -- the Czech translation of the game takes the place of Russian
  if code == "ru" and part(menu, "Button_Setting_Language").ButtonText:ToString() == "Jazyk" then code = "cs" end
  while code and not WORDS[code] do code = code:match("^(.+)%-") end -- zh-Hant-TW, zh-Hant, zh: the closest one there is
  return WORDS[code] or WORDS.en
end

---------------------------------------------------------------- the page and its button

local S -- what is known about the open menu: its name, the name of our button, whether our page is open, what it shows
local last -- the mod whose page was open before

-- When our button is clicked, it throws a small empty widget out of a box that nobody sees. So one look at that box is enough,
-- and no click is missed, however short it was.
local function listen(b, hidden)
  local flag = StaticConstructObject(find("/Script/UMG.SizeBox"), hidden)
  hidden:AddChild(flag)
  part(part(b, "WBP_GCMCButton"), "Button").OnClicked:Add(flag, "RemoveFromParent")
end

local function build(menu)
  local tree, says = part(menu, "WidgetTree"), words(menu)
  local function new(class)
    local w = StaticConstructObject(find("/Script/UMG." .. class), tree)
    if alive(w) then return w end
    error("could not create " .. class, 0)
  end
  local function text(size, color)
    local t = new("TextBlock")
    look.text(menu, t, size)
    t:SetColorAndOpacity({ SpecifiedColor = color, ColorUseRule = 0 })
    return t
  end
  local function sized(w, width)
    local s = new("SizeBox")
    s:SetWidthOverride(width); s:SetHeightOverride(42)
    s:AddChild(w):SetVerticalAlignment(2) -- in the middle
    return s
  end

  local page, all = new("SizeBox"), new("VerticalBox")
  page.MinDesiredHeight = M.MARK
  page:SetVisibility(COLLAPSED)
  page:AddChild(all)
  local line, label, picker = new("HorizontalBox"), text(19, PALE), new("ComboBoxString")
  label:SetText(FText(says.mod))
  look.picker(menu, picker)
  line:AddChildToHorizontalBox(sized(label, 100))
  line:AddChildToHorizontalBox(sized(picker, 380))
  local message, boxes, hidden = text(18, GOLD), new("VerticalBox"), new("VerticalBox")
  message:SetAutoWrapText(true)
  message:SetVisibility(COLLAPSED)
  hidden:SetVisibility(COLLAPSED)
  all:AddChildToVerticalBox(line):SetPadding(pad(26, 16, 12, 8))
  all:AddChildToVerticalBox(message):SetPadding(pad(26, 10, 12, 8))
  all:AddChildToVerticalBox(boxes)
  all:AddChildToVerticalBox(hidden)

  -- one more of the game's buttons on the left
  local model, owner = part(menu, "Button_Setting_Others"), menu:GetOwningPlayer()
  local b = find("/Script/UMG.Default__WidgetBlueprintLibrary"):Create(owner, model:GetClass(), owner)
  if not alive(b) then error("could not create the button", 0) end
  -- texts have to be set through the engine, a plain assignment would share memory
  find("/Script/Engine.Default__KismetSystemLibrary"):SetTextPropertyByName(b, FName("ButtonText"), FText(says.page))
  S.button = b:GetFullName()
  listen(b, hidden)

  menu.WidgetSwitcher_Settings:GetParent():AddChild(page)
  local side = model:GetParent()
  local rule = side:GetChildAt(side:GetChildrenCount() - 1)
  side:AddChild(b):SetSize({ Value = 1, SizeRule = 1 }) -- all of them share the height
  if rule:GetClass():GetFName():ToString() == "WBP_GCMCLine_C" then side:AddChild(rule) end -- the thin line below the last one
  log("the page is ready")
end

local function ours(menu) -- our button
  local side = part(menu, "Button_Setting_Others"):GetParent()
  for i = side:GetChildrenCount() - 1, 0, -1 do
    local b = side:GetChildAt(i)
    if alive(b) and b:GetFullName() == S.button then return b end
  end
  error("the button is gone", 0)
end

-- The game's own pages are only hidden while ours is there.
local function open(menu, page)
  local pages = menu.WidgetSwitcher_Settings
  menu:SelectSettingField(ours(menu), pages:GetActiveWidget()) -- lights up our button instead of the one before, and scrolls up
  if S.open then return end
  S.open, S.was = true, pages:GetVisibility()
  page:SetVisibility(SHOWN)
  pages:SetVisibility(COLLAPSED)
end
local function close(menu, page)
  S.open = false
  menu.WidgetSwitcher_Settings:SetVisibility(S.was)
  if page then page:SetVisibility(COLLAPSED) end
  ours(menu).WBP_GCMCButton:SetSelected(false)
end
-- Has the player chosen one of the game's own pages meanwhile?
local function left(menu)
  local all = menu.SettingsFieldButtons
  for i = 1, #all do if alive(all[i]) and part(all[i], "WBP_GCMCButton").Selected then return true end end
end

---------------------------------------------------------------- ten times a second

-- every mod gets a line in the picker and a box; some of them come late
local function fill(menu, picker, boxes, ids)
  for i = boxes:GetChildrenCount() + 1, #ids do
    local host, label = StaticConstructObject(find("/Script/UMG.VerticalBox"), part(menu, "WidgetTree")), "   " .. (ask("name." .. ids[i]) or ids[i])
    if picker:FindOptionIndex(label) >= 0 then label = label .. " (" .. ids[i] .. ")" end -- the picker goes by the words
    host:SetVisibility(COLLAPSED)
    boxes:AddChildToVerticalBox(host)
    picker:AddOption(label)
  end
end
-- what to show first: the page from last time, or the first one that works here
local function first(ids, works)
  if ids[last] and works(last) then return ids[last] end
  for i, id in ipairs(ids) do if works(id) then return i end end
  return 1
end

local rest = 0
local function tick()
  if rest > 0 then rest = rest - 1 return end
  local menu, playing = M.menu()
  if not menu then rest = 2; tell("open", nil) return end
  local ids = M.ids()
  if #ids == 0 then return end
  local name = menu:GetFullName()
  if not S or S.menu ~= name then S = { menu = name }; tell("open", nil); tell("wrong", nil) end

  local page, line, message, boxes, hidden = M.page(menu)
  if not page then
    if not S.built then S.built = true; build(menu)
    elseif S.open then tell("open", nil); close(menu) end -- another mod has taken it away
    return
  end
  local picker = line:GetChildAt(1):GetChildAt(0)
  fill(menu, picker, boxes, ids)
  if hidden:GetChildrenCount() == 0 then listen(ours(menu), hidden); open(menu, page)
  elseif S.open and left(menu) then close(menu, page) end
  if not S.open then tell("open", nil) return end

  local function works(id) return playing or ANYWHERE[id] end
  local at = picker:GetSelectedIndex() + 1
  if at == 0 then at = first(ids, works); picker:SetSelectedIndex(at - 1) end
  local id = ids[at]
  last = id
  local says = ask("wrong") == id and "wrong" or not works(id) and "save" or ""
  if S.id ~= id or S.says ~= says then
    S.id, S.says = id, says
    message:SetText(FText(words(menu)[says] or ""))
    message:SetVisibility(says == "" and COLLAPSED or SHOWN)
    for i = 1, #ids do boxes:GetChildAt(i - 1):SetVisibility(i == at and says == "" and SHOWN or COLLAPSED) end
  end
  tell("open", says == "" and id or nil)
end

local failures = 0
LoopInGameThreadWithDelay(100, function()
  if failures >= 5 then return end
  local ok, err = pcall(tick)
  if ok then return end
  failures = failures + 1
  tell("open", nil)
  log("ERROR %s", tostring(err))
end)
log("ready")
