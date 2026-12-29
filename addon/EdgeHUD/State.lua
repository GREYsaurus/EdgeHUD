-- Reads the few values the HUD shows.
local _, ns = ...

local issecretvalue = issecretvalue

-- The game can hand out "secret" values that addons may display but not inspect: comparing one or
-- doing math on it is an error. Every value passes through here first, before anything else touches
-- it, so a secret one becomes nil and the HUD shows it as unavailable.
local function plain(value, wanted)
	if issecretvalue and issecretvalue(value) then return nil end
	if type(value) ~= wanted then return nil end
	return value
end

local function first(fn, ...)
	if type(fn) ~= "function" then return nil end
	local ok, value = pcall(fn, ...)
	if ok then return value end
	return nil
end

local function second(fn, ...)
	if type(fn) ~= "function" then return nil end
	local ok, _, value = pcall(fn, ...)
	if ok then return value end
	return nil
end

-- "No rested XP" is nil in this API, so nil has to be told apart from hidden and from missing.
local function rested()
	if type(GetXPExhaustion) ~= "function" then return nil end
	local ok, value = pcall(GetXPExhaustion)
	if not ok or (issecretvalue and issecretvalue(value)) then return nil end
	if value == nil then return 0 end
	return plain(value, "number")
end

local state = {}

function ns.ReadState()
	state.name = plain(first(UnitName, "player"), "string")
	state.realm = plain(first(GetRealmName), "string")
	state.class = plain(second(UnitClass, "player"), "string")
	state.level = plain(first(UnitLevel, "player"), "number")
	state.xp = plain(first(UnitXP, "player"), "number")
	state.xpMax = plain(first(UnitXPMax, "player"), "number")
	state.rested = rested()
	state.zone = plain(first(GetZoneText), "string")
	state.subzone = plain(first(GetSubZoneText), "string")
	state.levelCap = plain(first(GetMaxPlayerLevel), "number")
	if state.level and state.level == state.levelCap then state.xp, state.xpMax, state.rested = 0, 0, 0 end
	return state
end
