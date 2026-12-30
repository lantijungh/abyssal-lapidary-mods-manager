-- How things on the settings pages look. The mods call these three:
--   text(menu, label, size)          gives a TextBlock the font of the game
--   picker(menu, box, small)         does the same for a ComboBoxString, with its colours
--   action(menu, words, back, ink)   makes a button and returns what to put on the page, the CheckBox in it that a click ticks,
--                                    and its background, an Image

local function rgb(r, g, b, a) return { R = r, G = g, B = b, A = a or 1 } end
local function color(c) return { SpecifiedColor = c, ColorUseRule = 0 } end
local INK, EDGE = rgb(0.040, 0.022, 0.012), rgb(0.30, 0.20, 0.10)
local PAPER, LIGHT, PRESSED = rgb(0.78, 0.66, 0.46), rgb(0.95, 0.82, 0.60), rgb(0.62, 0.48, 0.30)
local LIST, CHOSEN, OVER = rgb(0.84, 0.73, 0.54), rgb(0.78, 0.50, 0.20), rgb(0.90, 0.64, 0.30)
local CENTER, NO_CLICKS = 2, 3 -- alignment, ESlateVisibility

local T = {}

-- a filled box with round corners
local function paint(brush, fill, line, radius)
  local o, r = brush.OutlineSettings, radius or 0
  brush.DrawAs = 4
  brush.TintColor = color(fill)
  o.RoundingType = 0
  o.CornerRadii = { X = r, Y = r, Z = r, W = r }
  o.Color = color(line or fill)
  o.Width = line and 1 or 0
end

-- The font that the game's own buttons have at the moment: it goes with the language.
local function letters(menu, font, size)
  local its = menu.Button_Setting_Others.WBP_GCMCText.TextBlock.Font
  font.FontObject, font.TypefaceFontName = its.FontObject, its.TypefaceFontName
  font.Size = size
end

function T.text(menu, label, size)
  letters(menu, label.Font, size)
  label:SetFont(label.Font) -- also when it is on the screen already
end

function T.picker(menu, box, small)
  letters(menu, box.Font, small and 16 or 18)
  box.ForegroundColor = color(INK)
  box.MaxListHeight = 360
  local look = box.WidgetStyle.ComboButtonStyle
  for part, fill in pairs({ Normal = PAPER, Hovered = LIGHT, Pressed = PRESSED }) do paint(look.ButtonStyle[part], fill, EDGE, 3) end
  paint(look.MenuBorderBrush, LIST, EDGE)
  local row = box.ItemStyle
  row.TextColor, row.SelectedTextColor = color(INK), color(INK)
  for _, part in ipairs({ "EvenRowBackgroundBrush", "OddRowBackgroundBrush" }) do paint(row[part], LIST) end
  for _, part in ipairs({ "ActiveBrush", "InactiveBrush" }) do paint(row[part], CHOSEN) end
  for _, part in ipairs({ "ActiveHoveredBrush", "InactiveHoveredBrush", "EvenRowBackgroundHoveredBrush", "OddRowBackgroundHoveredBrush" }) do paint(row[part], OVER) end
end

function T.action(menu, words, back, ink)
  local function new(kind) return StaticConstructObject(StaticFindObject("/Script/UMG." .. kind), menu.WidgetTree) end
  local all, ground, hit, label = new("Overlay"), new("Image"), new("CheckBox"), new("TextBlock")
  -- the background keeps a white brush, so that a mod can give it another colour later
  paint(ground.Brush, rgb(1, 1, 1), nil, 3)
  ground:SetColorAndOpacity(back)
  ground:SetVisibility(NO_CLICKS)
  -- the tick itself is not drawn, and the whole area takes the click
  local look = hit.WidgetStyle
  look.CheckBoxType = 1
  for _, on in ipairs({ "Checked", "Unchecked", "Undetermined" }) do
    for _, how in ipairs({ "Image", "HoveredImage", "PressedImage" }) do look[on .. how].DrawAs = 0 end
  end
  T.text(menu, label, 16)
  label:SetText(FText(words))
  label:SetColorAndOpacity(color(ink))
  label:SetVisibility(NO_CLICKS)
  for _, w in ipairs({ ground, hit, label }) do
    local slot = all:AddChildToOverlay(w)
    local how = w == label and CENTER or 0 -- 0: as large as the button
    slot:SetHorizontalAlignment(how)
    slot:SetVerticalAlignment(how)
  end
  return all, hit, ground
end

return T
