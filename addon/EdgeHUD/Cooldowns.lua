-- Where your hearthstone goes, and when it and your crafts with a long cooldown are ready again.
local _, ns = ...

local HEARTHSTONE = 6948
-- Everything in one group shares a cooldown in the game. "group" names it once you know more than one of them.
local CRAFTS = {
	{ spells = { 17187, 17559, 17560, 17561, 17562, 17563, 17564, 17565, 17566, 25146, 1317279, 22430 }, group = "Transmutes" },
	{ spells = { 11479 } }, -- Transmute: Iron to Gold
	{ spells = { 11480 } }, -- Transmute: Mithril to Truesilver
	{ spells = { 18560 } }, -- Mooncloth
	{ item = 15846, name = "Salt Shaker" },
}
local SHORTEST = 60 -- anything less is the global cooldown
local CLOCK_WRAP = 2 ^ 32 / 1000

-- When each is ready, in seconds since 1970; 0 is now. In combat the game can hide spell cooldowns, and then
-- what was seen before still holds.
local readyAt, owner = {}, nil

local function remember(key, start, duration)
	if not start or not duration then return readyAt[key] end
	local ready = 0
	if start ~= 0 and duration >= SHORTEST then
		local now = GetTime()
		if start > now + 1 then start = start - CLOCK_WRAP end -- the game's clock starts over after 49 days
		ready = math.floor(time() + start + duration - now + 0.5)
		if ready <= time() then ready = 0 end
	end
	-- The two clocks don't tick together, so the same moment can come out a second apart.
	local before = readyAt[key]
	if not before or math.abs(before - ready) > 2 then readyAt[key] = ready end
	return readyAt[key]
end

local function itemReady(id)
	local fn = C_Container and C_Container.GetItemCooldown
	if type(fn) ~= "function" then return nil end
	local ok, start, duration = pcall(fn, id)
	if not ok then return nil end
	return remember(id, ns.Plain(start, "number"), ns.Plain(duration, "number"))
end

local function spellReady(id)
	local info = ns.First(C_Spell and C_Spell.GetSpellCooldown, id)
	if (issecretvalue and issecretvalue(info)) or type(info) ~= "table" then return readyAt[id] end
	return remember(id, ns.Plain(info.startTime, "number"), ns.Plain(info.duration, "number"))
end

local function knownSpells(spells)
	local found = {}
	for _, id in ipairs(spells) do
		if ns.Plain(ns.First(C_SpellBook and C_SpellBook.IsSpellKnown, id), "boolean") then found[#found + 1] = id end
	end
	return found
end

function ns.ReadCooldowns(name)
	if name ~= owner then readyAt, owner = {}, name end
	local found = { home = ns.Plain(ns.First(GetBindLocation), "string"), hearthstone = itemReady(HEARTHSTONE), crafts = {} }
	if found.home == "" then found.home = nil end
	for _, craft in ipairs(CRAFTS) do
		if craft.item then
			local count = ns.Plain(ns.First(C_Item and C_Item.GetItemCount, craft.item, true), "number")
			if count and count > 0 then
				found.crafts[#found.crafts + 1] = { id = craft.item, name = craft.name, ready = itemReady(craft.item) }
			end
		else
			local spells = knownSpells(craft.spells)
			local id = spells[1]
			if id then
				local label = #spells > 1 and craft.group or ns.Plain(ns.First(C_Spell and C_Spell.GetSpellName, id), "string")
				found.crafts[#found.crafts + 1] = { id = id, name = label or craft.group or "Craft", ready = spellReady(id) }
			end
		end
	end
	return found
end
