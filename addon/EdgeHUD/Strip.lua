-- Draws the strip: 396 x 9 physical pixels near the bottom-left corner of the game window.
-- It only paints; nothing here reads input or acts on the game.
local _, ns = ...

local P = ns.Protocol
local Strip = {}
ns.Strip = Strip

local frame
local textures, wanted, painted = {}, {}, {}

local function layout()
	-- The screen is always 768 units high, so this makes one unit one physical pixel at any UI scale.
	local _, height = GetPhysicalScreenSize()
	if not height or height <= 0 then return end
	frame:SetScale(768 / height)
	frame:ClearAllPoints()
	frame:SetPoint("BOTTOMLEFT", P.MARGIN_LEFT, 0)
end

local function create()
	-- No parent: hiding the interface or changing its scale doesn't affect the strip.
	frame = CreateFrame("Frame", "EdgeHUDStrip")
	frame:SetFrameStrata("TOOLTIP")
	frame:SetFrameLevel(9999)
	frame:EnableMouse(false)
	frame:SetSize(P.COLUMNS * P.CELL, P.ROWS * P.CELL)
	for i = 1, P.COLUMNS * P.ROWS do
		local column, row = (i - 1) % P.COLUMNS, math.floor((i - 1) / P.COLUMNS)
		local texture = frame:CreateTexture(nil, "OVERLAY")
		texture:SetSnapToPixelGrid(false)
		texture:SetTexelSnappingBias(0)
		texture:SetPoint("TOPLEFT", column * P.CELL, -row * P.CELL)
		texture:SetSize(P.CELL, P.CELL)
		textures[i] = texture
	end
	layout()
	frame:RegisterEvent("UI_SCALE_CHANGED")
	frame:RegisterEvent("DISPLAY_SIZE_CHANGED")
	frame:SetScript("OnEvent", layout)
end

function Strip.Paint(payload, messageType, messageId, page, sequence)
	P.EncodePage(wanted, payload, messageType, messageId, page, sequence)
	for i = 1, #textures do
		local color = wanted[i]
		if painted[i] ~= color then
			painted[i] = color
			textures[i]:SetColorTexture(color >= 4 and 1 or 0, color % 4 >= 2 and 1 or 0, color % 2, 1)
		end
	end
end

function Strip.SetShown(shown)
	if not frame then
		if not shown then return end
		create()
	end
	frame:SetShown(shown)
end

function Strip.IsShown() return frame ~= nil and frame:IsShown() end
