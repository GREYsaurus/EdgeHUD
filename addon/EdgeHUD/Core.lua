-- Decides when to paint: on changes, at most four times a second, plus a slow heartbeat.
local _, ns = ...

local P, Strip = ns.Protocol, ns.Strip

local MIN_INTERVAL = 0.25
local HEARTBEAT = 2

local QUEST_INTERVAL = 0.5
local QUEST_RECHECK = 10
local REFRESH_PER_BEAT = 2
local STEP_CHECK = 0.5

-- Which part of the data each event can change.
local EVENTS = {
	PLAYER_ENTERING_WORLD = "all", PLAYER_XP_UPDATE = "character", PLAYER_LEVEL_UP = "all", UPDATE_EXHAUSTION = "character",
	PLAYER_UPDATE_RESTING = "character", ZONE_CHANGED = "character", ZONE_CHANGED_INDOORS = "character", ZONE_CHANGED_NEW_AREA = "character",
	PLAYER_MONEY = "status", BAG_UPDATE_DELAYED = "bags", UPDATE_INVENTORY_DURABILITY = "status", PLAYER_EQUIPMENT_CHANGED = "status",
	SKILL_LINES_CHANGED = "status", TRAIT_CONFIG_UPDATED = "status", TRAIT_TREE_CURRENCY_INFO_UPDATED = "status",
	HEARTHSTONE_BOUND = "status", NEW_RECIPE_LEARNED = "crafting", LEARNED_SPELL_IN_SKILL_LINE = "crafting",
	QUEST_LOG_UPDATE = "quests", QUEST_ACCEPTED = "quests", QUEST_REMOVED = "quests", QUEST_TURNED_IN = "quests",
	TRAINER_SHOW = "trainer", TRAINER_UPDATE = "trainer", TRAINER_SERVICE_INFO_NAME_UPDATE = "trainer", TRAINER_CLOSED = "trainer",
	TRADE_SKILL_SHOW = "crafting window", TRADE_SKILL_CLOSE = "crafting window", TRADE_SKILL_LIST_UPDATE = "crafting window",
	TRADE_SKILL_DATA_SOURCE_CHANGED = "crafting window",
	PLAYER_REGEN_DISABLED = "dungeon", ENCOUNTER_START = "dungeon", ENCOUNTER_END = "dungeon", BOSS_KILL = "dungeon",
	CHAT_MSG_COMBAT_XP_GAIN = "dungeon", CHAT_MSG_COMBAT_HOSTILE_DEATH = "dungeon", CHAT_MSG_SYSTEM = "dungeon",
}

local events = CreateFrame("Frame")
local heartbeat, stepCheck
local running, scheduled, debugging = false, false, false
local sequence, messageId = math.random(0, 255), math.random(0, 255)
local lastPaint, lastQuestRead = 0, -math.huge
local stats = { paints = 0, changes = 0, slowest = 0, slowestRead = 0 }

-- One message per thing, and one for each quest. A change only resends what changed. `order` is also the order of importance;
-- the quests go between the two halves.
local FIRST, LAST = { "character", "status", "window", "run", "kills", "guide step", "trainer", "professions", "cooldowns", "quest list" }, { "materials", "recipes" }
local messages, order = {}, {}
local stale = {} -- parts to read again before the next paint
local questKeys, name, level = {}, nil, nil
local current -- the message whose pages are being shown, unless it is one of the first three
local rotation = 1

local function say(message, ...) print("|cffa24be0EdgeHUD:|r " .. message:format(...)) end

local function put(key, messageType, payload)
	local message = messages[key]
	if not message then
		message = { type = messageType }
		messages[key] = message
	end
	if message.payload == payload then return end
	message.payload, message.waiting, message.page = payload, true, 0
	stats.changes = stats.changes + 1
	if debugging then say("%s changed: %d bytes, %d page(s)", key, #payload, P.PageCount(payload)) end
end

-- An error in one of these reads makes that part unavailable and leaves the rest working.
local function quests()
	local ok, found = pcall(ns.ReadQuests)
	return ok and found or nil
end

local function status()
	local ok, found = pcall(ns.ReadStatus, name, level)
	return ok and found or { name = name }
end

local function professions()
	local ok, found = pcall(ns.ReadProfessions)
	return ok and found or nil
end

local function cooldowns()
	local ok, found = pcall(ns.ReadCooldowns, name)
	return ok and found or nil
end

local function dungeon()
	local ok, run = pcall(ns.CurrentRun)
	run = ok and run or nil
	put("run", P.RUN, P.EncodeRun(name, run))
	put("kills", P.KILLS, P.EncodeKills(name, run))
end

local function guideStep()
	local ok, found = pcall(ns.ReadGuideStep)
	put("guide step", P.STEP, P.EncodeStep(name, ok and found or nil))
end

local function window()
	local ok, kind, profession = pcall(ns.OpenWindow)
	if not ok then kind, profession = nil, nil end
	put("window", P.WINDOW, P.EncodeWindow(name, kind, profession))
end

local function add(keys)
	for _, key in ipairs(keys) do order[#order + 1] = key end
end

local function readQuests()
	local found = quests()
	put("quest list", P.QUEST_LIST, P.EncodeQuestList(name, found))
	local kept = {}
	order = {}
	add(FIRST)
	for _, quest in ipairs(found or {}) do
		local key = questKeys[quest.id] or "quest " .. quest.id
		questKeys[quest.id], kept[key] = key, true
		put(key, P.QUEST, P.EncodeQuest(quest))
		order[#order + 1] = key
	end
	add(LAST)
	for id, key in pairs(questKeys) do
		if not kept[key] then questKeys[id], messages[key] = nil, nil end
	end
end

local function read()
	local started = debugprofilestop()
	local now = GetTime()
	if stale.character then
		stale.character = nil
		local state = ns.ReadState()
		if state.name ~= name then stale.status, stale.quests, stale.crafting = true, true, true end
		name, level = state.name, state.level
		pcall(ns.CheckDungeon)
		pcall(ns.CountXp, state)
		put("character", P.CHARACTER, P.EncodeCharacter(state))
	end
	if stale.status then
		stale.status = nil
		local found = status()
		pcall(ns.CountMoney, found.money)
		put("status", P.STATUS, P.EncodeStatus(found))
		local ok, spells = pcall(ns.TrainerSpells, level)
		if ok and spells then
			put("trainer", P.TRAINER, P.EncodeTrainer(name, spells))
		else
			messages.trainer = nil
		end
		put("professions", P.PROFESSIONS, P.EncodeProfessions(name, professions()))
		put("cooldowns", P.COOLDOWNS, P.EncodeCooldowns(name, cooldowns()))
	end
	if stale.crafting then
		stale.crafting = nil
		local ok, found = pcall(ns.ReadMaterials)
		put("materials", P.MATERIALS, P.EncodeMaterials(name, ok and found or nil))
		put("recipes", P.RECIPES, P.EncodeRecipes(name, ns.ReadSide(), ns.ReadRecipes()))
	end
	window()
	dungeon()
	guideStep()
	-- The biggest read, and its event can come many times in a row.
	if stale.quests and now - lastQuestRead >= QUEST_INTERVAL then
		stale.quests, lastQuestRead = nil, now
		readQuests()
	end
	stats.slowestRead = math.max(stats.slowestRead, debugprofilestop() - started)
end

-- XP, status and the open window may cut in between the pages of a quest; apart from that a message is finished first.
local function pick()
	for i = 1, 3 do
		local message = messages[order[i]]
		if message and message.waiting then return message end
	end
	if current and current.waiting and messages[current.key] == current then return current end
	for _, key in ipairs(order) do
		local message = messages[key]
		if message and message.waiting then
			message.key = key
			return message
		end
	end
end

local schedule

local function paint(message)
	local started = debugprofilestop()
	if message.page == 0 then
		messageId = (messageId + 1) % 256
		message.id = messageId
	end
	sequence = (sequence + 1) % 256
	Strip.Paint(message.payload, message.type, message.id, message.page, sequence)
	message.page = message.page + 1
	if message.page >= P.PageCount(message.payload) then message.waiting, message.page = false, 0 end
	if message.key then current = message end -- the first three have none
	lastPaint = GetTime()
	stats.paints = stats.paints + 1
	stats.slowest = math.max(stats.slowest, debugprofilestop() - started)
end

local function update()
	scheduled = false
	if not running then return end
	read()
	local message = pick()
	if message then paint(message) end
	if stale.quests or pick() then schedule() end
end

function schedule()
	if scheduled or not running then return end
	scheduled = true
	-- Never in the middle of the event itself, and never more than four paints a second.
	C_Timer.After(math.max(0.05, lastPaint + MIN_INTERVAL - GetTime()), update)
end

local function beat()
	-- Reads again as well, in case a change came without an event.
	stale.character, stale.status = true, true
	if GetTime() - lastQuestRead >= QUEST_RECHECK then stale.quests, stale.crafting = true, true end
	if messages.character then messages.character.waiting = true end
	-- Repeats a little of the rest each time, for a companion that started later or missed a frame.
	for _ = 1, math.min(REFRESH_PER_BEAT, #order - 1) do
		rotation = rotation % (#order - 1) + 1
		local message = messages[order[rotation + 1]]
		if message then message.waiting = true end
	end
	schedule()
end

-- The guide addon has no event for others to listen to.
local function checkStep()
	guideStep()
	if messages["guide step"].waiting then schedule() end
end

local function start()
	if running then return end
	running = true
	Strip.SetShown(true)
	-- Registering an event the client doesn't know is an error; the heartbeat covers for a missing one.
	for event in pairs(EVENTS) do pcall(events.RegisterEvent, events, event) end
	stale.character, stale.status, stale.quests, stale.crafting = true, true, true, true
	order = {}
	add(FIRST)
	add(LAST)
	pcall(ns.ForgetDungeon)
	heartbeat = C_Timer.NewTicker(HEARTBEAT, beat)
	stepCheck = C_Timer.NewTicker(STEP_CHECK, checkStep)
	schedule()
end

local function stop()
	if not running then return end
	running = false
	for event in pairs(EVENTS) do pcall(events.UnregisterEvent, events, event) end
	heartbeat:Cancel()
	stepCheck:Cancel()
	messages, order, questKeys, current = {}, {}, {}, nil
	Strip.SetShown(false)
end

events:RegisterEvent("PLAYER_LOGIN")
events:SetScript("OnEvent", function(_, event, ...)
	local part = EVENTS[event]
	if part == "dungeon" then
		pcall(ns.OnDungeonEvent, event, ...)
		return schedule()
	end
	if part == "crafting window" then
		ns.OnCraftingEvent(event)
		return schedule()
	end
	if part == "trainer" then
		local ok, changed = pcall(ns.OnTrainerEvent, event)
		if not (ok and changed) then return schedule() end -- the open window may have changed
		part = "status"
	end
	if part == "all" then
		stale.character, stale.status, stale.quests, stale.crafting = true, true, true, true
	elseif part == "bags" then
		stale.status, stale.crafting = true, true
	elseif part then
		stale[part] = true
	end
	if part then return schedule() end
	if type(EdgeHUDDB) ~= "table" then EdgeHUDDB = {} end
	if type(EdgeHUDCharDB) ~= "table" then EdgeHUDCharDB = {} end
	if EdgeHUDDB.enabled == nil then EdgeHUDDB.enabled = true end
	if EdgeHUDDB.enabled then start() end
end)

local FIELDS = { "name", "realm", "class", "level", "xp", "xpMax", "rested", "zone", "subzone", "levelCap" }
local STATUS_FIELDS = { "money", "freeSlots", "totalSlots", "durability", "broken", "talentPoints", "trainerVisited", "trainerReady", "trainerNext" }

local function list(values, fields)
	for _, field in ipairs(fields) do
		local value = values[field]
		print(("   %s: %s"):format(field, value == nil and "unavailable" or tostring(value)))
	end
end

local commands = {
	on = function()
		EdgeHUDDB.enabled = true
		start()
		say("on. The strip is in the bottom-left corner of the game window.")
	end,
	off = function()
		EdgeHUDDB.enabled = false
		stop()
		say("off.")
	end,
	status = function()
		say("%s. %d paints, %d changes, slowest paint %.2f ms, slowest read %.2f ms.", running and "On" or "Off",
			stats.paints, stats.changes, stats.slowest, stats.slowestRead)
		local state = ns.ReadState()
		name, level = state.name, state.level
		list(state, FIELDS)
		list(status(), STATUS_FIELDS)
		local found = quests()
		print("   quests: " .. (found and #found or "unavailable"))
		local ok, materials = pcall(ns.ReadMaterials)
		print("   materials: " .. (ok and materials and #materials .. " kinds" or "unavailable"))
		local recipes = ns.ReadRecipes()
		print(("   recipes: %s known, side: %s"):format(recipes and #recipes or "unavailable", ns.ReadSide() or "unavailable"))
		local waits = cooldowns() or { crafts = {} }
		local function wait(at)
			if not at then return "unavailable" end
			if at == 0 then return "ready" end
			return "ready in " .. at - time() .. " s"
		end
		print(("   hearthstone: %s, %s"):format(waits.home or "unavailable", wait(waits.hearthstone)))
		for _, craft in ipairs(waits.crafts) do print(("   cooldown: %s, %s"):format(craft.name, wait(craft.ready))) end
		local run = ns.CurrentRun()
		print("   dungeon: " .. (run and ("%s (%d), map %s, %s, %d XP, %d copper (at most %d at once), %d encounters and %d kinds of enemies killed"):format(run.name or "unavailable", run.id,
			run.map or "unavailable", run.started and time() - run.started .. " s since the first pull" or "nothing pulled yet", run.xp, run.money, run.biggest or 0, #run.kills, #run.names) or "none"))
		local ok1, kind, profession = pcall(ns.OpenWindow)
		print("   open window: " .. (ok1 and (kind or "none") or "unavailable") .. (profession and " " .. profession or ""))
		local ok2, step = pcall(ns.ReadGuideStep)
		local stepText = "unavailable"
		if ok2 and step then
			stepText = ("%s, step %d, %d lines"):format(step.guide or "unnamed guide", step.steps[1].index, #step.steps[1].lines)
		elseif ok2 then
			stepText = "none"
		end
		print("   RestedXP step: " .. stepText)
		local learned = professions()
		if not learned then print("   professions: unavailable") end
		for _, p in ipairs(learned or {}) do print(("   %s: %d of %d"):format(p.name, p.skill, p.maximum)) end
	end,
	newrun = function()
		say(ns.NewRun() and "the dungeon run starts over with the next pull." or "you are not in a dungeon.")
		schedule()
	end,
	debug = function()
		debugging = not debugging
		say("debug messages %s.", debugging and "on" or "off")
	end,
}

SLASH_EDGEHUD1 = "/edgehud"
SlashCmdList.EDGEHUD = function(input)
	local command = commands[(input or ""):lower():match("^%s*(%S*)")]
	if command then
		command()
	else
		say("/edgehud on | off | status | newrun | debug")
	end
end
