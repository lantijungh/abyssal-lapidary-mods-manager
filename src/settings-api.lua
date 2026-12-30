-- What a mod calls to get a page under Esc > Settings > Mod settings: register(id, label, tick).
-- While that page is open, tick(menu, host) runs ten times a second in the mod's own script: menu is the game's pause menu, host
-- an empty VerticalBox that belongs to the mod until the menu is closed. The pages are made by main.lua beside this file, which
-- also uses the second thing that is returned here.

local M = {}

-- Mods cannot see each other, so what they have to know is in variables that UE4SS shares between them. Only texts: something of
-- the game may be gone by the time another mod looks at it.
local function name(k) return "ManagerSettings." .. k end
function M.ask(k) return ModRef:GetSharedVariable(name(k)) end
function M.tell(k, v) ModRef:SetSharedVariable(name(k), v) end
-- the mods that have a page, in the order in which they came, and the place of each
function M.ids()
  local all = {}
  for id in (M.ask("ids") or ""):gmatch("[^\n]+") do all[#all + 1] = id; all[id] = #all end
  return all
end

-- Calling a method on a null object crashes the whole game, pcall does not help. Check first, always. Only what stays is kept from
-- one look to the next, everything else is fetched again: the game frees what it no longer uses, such as a closed menu.
function M.alive(o) return type(o) == "userdata" and o:IsValid() end
local alive = M.alive

-- The open pause menu, and whether it was opened in a loaded save: the title screen shows the same one for its settings.
-- Going through all objects of the game to find one takes a moment. So the player is looked for once in each map, and what keeps
-- the title screen only once: it is there as long as the game runs. Never look for the title screen itself: the old one stays in
-- memory while a save is played, and afterwards there are two of them for a while.
local pc, keeper
RegisterLoadMapPreHook(function() pc = nil end)
function M.menu()
  if not alive(pc) then pc = FindFirstOf("BP_GCMCPlayerController_C") end
  local menu
  if alive(pc) and pc.InPauseMenu then menu = pc.WBP_PauseMenu
  else
    if not alive(keeper) then keeper = FindFirstOf("BP_MenuSubsystem_C") end
    local title = alive(keeper) and keeper.WBP_Menu
    menu = alive(title) and title.pauseM
  end
  if alive(menu) and menu:IsInViewport() then return menu, not menu.FromMainMenu end
end

-- Our page lies below the game's own pages, in the same scroll box. An odd minimum height, which does nothing, tells it from
-- everything else there. Returns also the four things in it: the line with the picker, a message, the boxes of the mods, and one
-- that nobody sees.
M.MARK = 1.40625
function M.page(menu)
  local scroll, class = menu.WidgetSwitcher_Settings:GetParent(), StaticFindObject("/Script/UMG.SizeBox")
  for i = scroll:GetChildrenCount() - 1, 0, -1 do
    local page = scroll:GetChildAt(i)
    if alive(page) and page:IsA(class) and page.MinDesiredHeight == M.MARK then
      local in_ = page:GetChildAt(0)
      return page, in_:GetChildAt(0), in_:GetChildAt(1), in_:GetChildAt(2), in_:GetChildAt(3)
    end
  end
end

local function register(id, label, tick)
  assert(type(id) == "string" and id ~= "" and not id:find("\n"), "the id has to be a word")
  assert(type(label) == "string" and type(tick) == "function", "register(id, label, function)")
  M.tell("name." .. id, label)
  local function enter() if not M.ids()[id] then M.tell("ids", (M.ask("ids") or "") .. id .. "\n") end end
  enter()

  local failed, told = 0, {}
  LoopInGameThreadWithDelay(100, function()
    if M.ask("open") ~= id then enter() return end
    local ok, err = pcall(function()
      local menu = M.menu()
      if not menu then return end
      local _, _, _, boxes = M.page(menu)
      local host = alive(boxes) and boxes:GetChildAt(M.ids()[id] - 1)
      if alive(host) then tick(menu, host) end
    end)
    if ok then failed = 0 return end
    failed = failed + 1
    if failed >= 5 then failed = 0; M.tell("wrong", id) end -- half a second long: the page says so instead
    err = "[" .. id .. "] settings page: " .. tostring(err) .. "\n"
    if told[err] then return end
    told[err] = true
    print(utf8.len(err) and err or (err:gsub("[\x80-\xff]", "?"))) -- UE4SS stops at anything but UTF-8
  end)
end

return register, M
