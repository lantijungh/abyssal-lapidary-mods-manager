-- The same file is in all of our mods.
-- On the page with the jewellery designs, tab Steam Workshop, the game takes everything the player has subscribed to for a design.
-- About each mod it complains in three lines below the list, and the list only gets the room that is left: with a dozen mods none.
-- Here the complaints about mods become a number behind the first line: "Subscribed: 22 · Ready: 10 · Mods: 12".
-- Only this text on the screen changes, no file and no save. One of our mods is enough for it.

local VERSION = 1
local TURN = "WorkshopText" -- a variable that all mods share: which of them does it, such as "1 OreMarks"
local BENCH = "BP_AdornmentWorkbench_C" -- what the player controls while making jewellery
local MOST = 3 -- so many lines of other messages stay, such as downloads
local MODS = { en = "Mods: %d", zh = "模组 %d 项", ["zh-Hant"] = "模組 %d 項", ru = "Модов: %d", ko = "모드 %d개" }

-- Calling a method on a null object crashes the whole game, pcall does not help. Check first, always. Only the player is kept
-- from frame to frame, everything else is fetched again: the game frees what it no longer uses, such as a closed page.
local function alive(o) return type(o) == "userdata" and o:IsValid() end
local function default(class)
  local o = StaticFindObject("/Script/Engine.Default__" .. class)
  if alive(o) then return o end
  error("the game has no " .. class, 0)
end
local function count(mods)
  local code = default("KismetInternationalizationLibrary"):GetCurrentLanguage():ToString()
  while code and not MODS[code] do code = code:match("^(.+)%-") end -- zh-Hant-TW, zh-Hant, zh: the closest one there is
  return (MODS[code] or MODS.en):format(mods)
end

-- The first line counts, then comes one for each item that is not ready. In every language of the game the one about a mod names
-- the file that it misses, .gcmdesign, and says that 0 of them were found. nil when there is nothing to shorten.
local function shorten(text)
  local lines, mods, more = {}, 0, 0
  for line in (text .. "\n"):gmatch("(.-)\r?\n") do
    if #lines > 0 and line:find(".gcmdesign", 1, true) and line:find("%f[%d]0%f[%D]") then mods = mods + 1
    elseif #lines > MOST then more = more + 1
    else lines[#lines + 1] = line end
  end
  if mods == 0 and more == 0 then return end
  if mods > 0 then lines[1] = lines[1] .. " · " .. count(mods) end
  if more > 0 then lines[#lines + 1] = "… +" .. more end
  return table.concat(lines, "\n"), mods, more
end

local function turn()
  local ok, who = pcall(function() return ModRef:GetSharedVariable(TURN) end)
  return ok and who or nil
end

return function(name, log)
  local me, other = VERSION .. " " .. name, turn()
  if other and (tonumber(other:match("^%d+")) or 0) > VERSION then return end -- a newer copy of this file is at work
  pcall(function() ModRef:SetSharedVariable(TURN, me) end) -- the last one to start does it

  local pc, look, done, told = nil, 0, nil, false
  local function tick(now)
    look = now + 1
    if (turn() or me) ~= me then return end
    if not alive(pc) then pc = FindFirstOf("BP_GCMCPlayerController_C") end -- takes long, and in the main menu there is none
    if not alive(pc) then return end
    look = now + 0.2
    local pawn = pc.Pawn
    if not alive(pawn) or pawn:GetClass():GetFName():ToString() ~= BENCH then return end
    look = 0 -- in every frame, after the click and before the picture is drawn: nobody sees the long text
    local making = pawn.WBP_JewelryMaking
    local page = alive(making) and making.ActiveJewelryDesigns
    if not alive(page) or page.IsShowingWorkshopDesigns ~= true then return end
    local label = page.GCMCText_WorkshopStatus
    if not alive(label) then return end
    local text = label.Text:ToString()
    if text == done then return end
    done = text
    local short, mods, more = shorten(text)
    if not short then return end
    default("KismetSystemLibrary"):SetTextPropertyByName(label, FName("Text"), FText(short))
    label:Refresh()
    done = label.Text:ToString()
    if told then return end
    told = true
    log("Workshop page: %d mods are only counted now, %d other lines left out", mods, more)
  end

  RegisterLoadMapPreHook(function() pc = nil end) -- everything from the old level is gone
  local failures = 0
  LoopInGameThreadWithDelay(1, function()
    local now = os.clock()
    if now < look or failures >= 3 then return end
    local ok, err = pcall(tick, now)
    if ok then return end
    failures, look = failures + 1, now + 5
    log("ERROR Workshop page: %s", tostring(err))
  end)
end
