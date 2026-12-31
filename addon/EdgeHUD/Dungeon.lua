-- Keeps track of the current dungeon run: first pull, kills, XP and money. Kept in the saved variables, so a
-- reload or a run back from the graveyard doesn't end it. Only listens; the companion knows the bosses.
local _, ns = ...

local plain, first = ns.Plain, ns.First

local AWAY = 30 * 60 -- longer than this outside is a new run
local MAX_NAMES = 80

local inside -- nil until the first look, so a reload can be told apart from walking in
local level, xp, xpMax, money, countedDrop

local function stored() return type(EdgeHUDCharDB) == "table" and type(EdgeHUDCharDB.run) == "table" and EdgeHUDCharDB.run or nil end

local function begin(id, name, map)
	EdgeHUDCharDB.run = { id = id, name = name, map = map, door = map, xp = 0, money = 0, kills = {}, names = {}, before = 0, last = time() }
end

local function where()
	local ok, within, kind = pcall(IsInInstance)
	kind = ok and plain(within, "boolean") and plain(kind, "string")
	if kind ~= "party" and kind ~= "raid" then return nil end
	local found, name, _, _, _, _, _, _, id = pcall(GetInstanceInfo)
	return found and plain(id, "number") or 0, found and plain(name, "string") or nil
end

-- The instance's wings share one id, but each has its own map.
local function map() return C_Map and plain(first(C_Map.GetBestMapForUnit, "player"), "number") or nil end

function ns.CheckDungeon()
	local id, name = where()
	local run = stored()
	if not id then
		if inside and run then run.last, run.died = time(), plain(first(UnitIsDeadOrGhost, "player"), "boolean") end
		inside = false
		return
	end
	local here = map()
	if inside and run and id ~= 0 then
		if run.id == 0 then
			run.id = id -- it was hidden at first
		elseif id ~= run.id then
			inside = false -- straight from one into another
		end
	end
	if not inside then
		local otherDoor = inside == false and run and not run.died and here and run.door and here ~= run.door
		if not run or run.id ~= id or time() - run.last > AWAY or otherDoor then
			begin(id, name, here)
			run = stored()
		end
		run.before, run.died = #run.kills, nil
		inside = true
	end
	run.last, run.name, run.map = time(), name or run.name, here or run.map
end

-- After a start nothing is known about what happened before.
function ns.ForgetDungeon() inside, xp, money, countedDrop = nil, nil, nil, nil end

function ns.CurrentRun() return inside and stored() or nil end

function ns.NewRun()
	local run = ns.CurrentRun()
	if run then begin(run.id, run.name, map()) end
	return run ~= nil
end

-- The level, the XP and the XP needed can change one after another, like in the companion's XpTracker.
local function gained(state)
	local before, beforeMax, beforeLevel = xp, xpMax, level
	if not (state.level and state.xp and state.xpMax) or state.xpMax <= 0 then
		xp = nil
		return 0
	end
	level, xp, xpMax = state.level, state.xp, state.xpMax
	if not before or xpMax < beforeMax then return 0 end
	if xpMax ~= beforeMax then
		local counted = countedDrop
		countedDrop = nil
		if counted then return math.max(0, xp - before) end
	elseif xp >= before then
		return xp - before
	elseif level <= beforeLevel then
		return 0
	else
		countedDrop = true
	end
	return math.max(0, beforeMax - before) + xp
end

function ns.CountXp(state)
	local amount, run = gained(state), ns.CurrentRun()
	if run then run.xp = run.xp + amount end
end

-- Only what comes in counts; a repair or a trade doesn't take it away again.
-- Zero is taken as not known yet: counted, the whole purse would look like a gain once the real amount is back.
function ns.CountMoney(now)
	if not now or now == 0 then return end
	local run = ns.CurrentRun()
	if run and money and now > money then
		run.money, run.biggest = run.money + now - money, math.max(run.biggest or 0, now - money)
	end
	money = now
end

local function pull(run) run.started = run.started or time() end

local function after(run) return time() - run.started end

local function killedEncounter(run, id)
	if not id then return end
	pull(run)
	for _, kill in ipairs(run.kills) do
		if kill[1] == id then return end
	end
	run.kills[#run.kills + 1] = { id, after(run) }
end

-- The same sum in the companion turns its boss names into numbers. Not every boss has an encounter.
local function sum(name)
	local value = 0
	for i = 1, #name do value = (value * 31 + name:byte(i)) % 4294967296 end
	return value
end

local function killedName(run, name)
	pull(run)
	local value = sum(name)
	for _, kill in ipairs(run.names) do
		if kill[1] == value then return end
	end
	if #run.names < MAX_NAMES then run.names[#run.names + 1] = { value, after(run) } end
end

-- The name in a line made from a format that starts with "%s", such as "%s dies."
local function named(text, format)
	if type(format) ~= "string" or format:sub(1, 2) ~= "%s" then return nil end
	local rest = format:sub(3):match("^[^%%]+")
	local at = rest and text:find(rest, 1, true)
	return at and at > 1 and text:sub(1, at - 1) or nil
end

local handlers = {
	PLAYER_REGEN_DISABLED = pull,
	ENCOUNTER_START = function(run, id)
		id = plain(id, "number")
		-- A boss that died before you walked in again is alive, so this is a fresh dungeon.
		for i = 1, math.min(run.before, #run.kills) do
			if run.kills[i][1] == id then
				ns.NewRun()
				run = stored()
				break
			end
		end
		pull(run)
	end,
	ENCOUNTER_END = function(run, id, _, _, _, success)
		if plain(success, "number") == 1 then killedEncounter(run, plain(id, "number")) end
	end,
	BOSS_KILL = function(run, id) killedEncounter(run, plain(id, "number")) end,
	CHAT_MSG_COMBAT_XP_GAIN = function(run, text)
		text = plain(text, "string")
		local name = text and named(text, COMBATLOG_XPGAIN_FIRSTPERSON)
		if name then killedName(run, name) end
	end,
	CHAT_MSG_COMBAT_HOSTILE_DEATH = function(run, text)
		text = plain(text, "string")
		local name = text and named(text, UNITDIESOTHER)
		if name then killedName(run, name) end
	end,
}

function ns.OnDungeonEvent(event, ...)
	if event == "CHAT_MSG_SYSTEM" then
		-- "<dungeon> has been reset."
		local text, run = plain((...), "string"), stored()
		if text and run and run.name and not inside and type(INSTANCE_RESET_SUCCESS) == "string" and text == INSTANCE_RESET_SUCCESS:format(run.name) then
			EdgeHUDCharDB.run = nil
		end
		return
	end
	local run = ns.CurrentRun()
	if run then handlers[event](run, ...) end
end
