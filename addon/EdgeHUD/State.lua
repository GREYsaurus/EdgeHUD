-- Reads the few values the HUD shows. The trainer's list is in Trainer.lua.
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

ns.Plain, ns.First = plain, first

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

-- Free and total slots of the ordinary bags. Quivers and the like don't count: loot can't go there.
local function bags()
	local container = C_Container
	if not container then return nil end
	local free, total = 0, 0
	for bag = 0, NUM_BAG_SLOTS or 4 do
		local ok, slots, family = pcall(container.GetContainerNumFreeSlots, bag)
		slots, family = ok and plain(slots, "number"), ok and plain(family, "number") or 0
		local size = plain(first(container.GetContainerNumSlots, bag), "number")
		if not slots or not size then return nil end
		if family == 0 then free, total = free + slots, total + size end
	end
	if total == 0 then return nil end -- not loaded yet
	return free, total
end

-- The most worn item in percent, and how many are broken.
local function durability()
	local lowest, broken = nil, 0
	if type(GetInventoryItemDurability) ~= "function" then return nil end
	for slot = 1, 18 do
		local ok, current, maximum = pcall(GetInventoryItemDurability, slot)
		if not ok then return nil end
		current, maximum = plain(current, "number"), plain(maximum, "number")
		if current and maximum and maximum > 0 then
			if current == 0 then broken = broken + 1 end
			-- Rounded up, so that 0% always means broken.
			lowest = math.min(lowest or 100, math.ceil(current / maximum * 100))
		end
	end
	return lowest, lowest and broken
end

-- The same call the game's talent button uses for its reminder. This client has one pool of points;
-- the call splits it over two counters, so the larger one is it.
local function talentPoints()
	local fn = C_ClassTalents and C_ClassTalents.HasUnspentTalentPoints
	if type(fn) ~= "function" then return nil end
	local ok, unspent, classPoints, specPoints = pcall(fn)
	if not ok then return nil end
	unspent, classPoints, specPoints = plain(unspent, "boolean"), plain(classPoints, "number"), plain(specPoints, "number")
	if unspent == nil then return nil end
	if not unspent then return 0 end
	return math.max(1, classPoints or 0, specPoints or 0)
end

local status = {}

function ns.ReadStatus(name, level)
	status.name = name
	status.money = plain(first(GetMoney), "number")
	status.freeSlots, status.totalSlots = bags()
	status.durability, status.broken = durability()
	status.talentPoints = talentPoints()
	status.trainerVisited, status.trainerReady, status.trainerNext = ns.TrainerStatus(level)
	return status
end

local function objectives(id)
	local list = {}
	local found = first(C_QuestLog.GetQuestObjectives, id)
	if (issecretvalue and issecretvalue(found)) or type(found) ~= "table" then return list end
	for _, o in ipairs(found) do
		local text = plain(o.text, "string")
		if text and text ~= "" then
			list[#list + 1] = { text = text, done = plain(o.numFulfilled, "number") or 0,
				needed = plain(o.numRequired, "number") or 0, finished = plain(o.finished, "boolean") or false }
		end
	end
	return list
end

-- The quests in log order, or nil when the log can't be read. Never opens, expands or changes the log.
function ns.ReadQuests()
	if not C_QuestLog then return nil end
	local entries = plain(first(C_QuestLog.GetNumQuestLogEntries), "number")
	if not entries then return nil end
	local quests = {}
	for i = 1, entries do
		local info = first(C_QuestLog.GetInfo, i)
		if issecretvalue and issecretvalue(info) then return nil end
		if type(info) == "table" and not plain(info.isHeader, "boolean") and not plain(info.isHidden, "boolean") then
			local id = plain(info.questID, "number")
			if id and id > 0 and #quests < ns.Protocol.MAX_QUESTS then
				quests[#quests + 1] = {
					id = id, title = plain(info.title, "string"), level = plain(info.level, "number"), objectives = objectives(id),
					ready = plain(first(C_QuestLog.ReadyForTurnIn, id), "boolean") or plain(first(C_QuestLog.IsComplete, id), "boolean") or false,
					failed = plain(first(C_QuestLog.IsFailed, id), "boolean") or false,
					xp = plain(first(GetQuestLogRewardXP, id), "number"), -- at the current level
				}
			end
		end
	end
	return quests
end

-- The professions in the order of the game's own profession window, or nil when they can't be read.
function ns.ReadProfessions()
	if type(GetProfessions) ~= "function" or type(GetProfessionInfo) ~= "function" then return nil end
	local slots = { pcall(GetProfessions) }
	if not slots[1] then return nil end
	local found = {}
	for i = 2, 6 do -- two primary ones, then first aid, fishing and cooking; an unlearned one is nil
		local slot = slots[i]
		if issecretvalue and issecretvalue(slot) then return nil end
		if type(slot) == "number" then
			local ok, name, _, skill, maximum, _, _, id = pcall(GetProfessionInfo, slot)
			if not ok then return nil end
			name, skill, maximum, id = plain(name, "string"), plain(skill, "number"), plain(maximum, "number"), plain(id, "number")
			if not (name and skill and maximum and id) then return nil end
			found[#found + 1] = { id = id, name = name, skill = skill, maximum = maximum }
		end
	end
	return found
end
