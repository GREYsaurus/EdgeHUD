-- which window is open in the game, so the HUD can show the tab that goes with it
local _, ns = ...

local plain, first = ns.Plain, ns.First

local crafting = false

-- The profession in the profession window, or nil. Somebody else's, opened from a chat link, doesn't count.
local function openProfession()
	local api = C_TradeSkillUI
	if not crafting or not api then return nil end
	if first(api.IsTradeSkillLinked) or first(api.IsTradeSkillGuild) then return nil end
	local info = plain(first(api.GetBaseProfessionInfo), "table")
	if not info then return nil end
	local id = plain(info.parentProfessionID, "number") or plain(info.professionID, "number")
	-- it is 0 while nothing is open
	if id == 0 then return nil end
	return id
end

-- Switching professions inside the window can close the old one after the new one opened, so every sign of life counts as open.
function ns.OnCraftingEvent(event)
	crafting = event ~= "TRADE_SKILL_CLOSE"
end

-- "trainer", "profession" with its id, or nil
function ns.OpenWindow()
	if ns.AtClassTrainer() then return "trainer" end
	local id = openProfession() or ns.TrainerProfession()
	if id then return "profession", id end
	return nil
end
