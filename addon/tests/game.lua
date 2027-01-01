-- A minimal stand-in for the game client, just enough to run the addon with a controllable clock.
local game = { now = 100, timers = {}, frames = {}, printed = {}, secret = {} }

local function widget()
	local w = { shown = true, events = {} }
	return setmetatable(w, { __index = function(_, method)
		if method == "SetScript" then return function(self, _, fn) self.handler = fn end end
		if method == "RegisterEvent" then return function(self, event) self.events[event] = true end end
		if method == "UnregisterEvent" then return function(self, event) self.events[event] = nil end end
		if method == "SetShown" then return function(self, shown) self.shown = shown end end
		if method == "IsShown" then return function(self) return self.shown end end
		if method == "SetScale" then return function(self, scale) self.scale = scale end end
		if method == "SetColorTexture" then
			return function(self, r, g, b)
				self.color = r * 4 + g * 2 + b
				game.colorChanges = (game.colorChanges or 0) + 1
			end
		end
		if method == "CreateTexture" then
			return function(self)
				local texture = widget()
				if not rawget(self, "textures") then self.textures = {} end
				self.textures[#self.textures + 1] = texture
				return texture
			end
		end
		return function() end
	end })
end

function CreateFrame(_, name)
	local frame = widget()
	game.frames[#game.frames + 1] = frame
	if name then game[name] = frame end
	return frame
end

local function timer(delay, fn, every)
	local t = { at = game.now + delay, fn = fn, every = every, Cancel = function(self) self.cancelled = true end }
	game.timers[#game.timers + 1] = t
	return t
end
C_Timer = {
	After = function(delay, fn) timer(delay, fn) end,
	NewTicker = function(delay, fn) return timer(delay, fn, delay) end,
}

function game.fire(event, ...)
	for _, frame in ipairs(game.frames) do
		if frame.events[event] and frame.handler then frame.handler(frame, event, ...) end
	end
end

-- Runs the clock in small steps and calls watch() after each.
function game.run(seconds, watch)
	local ends = game.now + seconds
	while game.now < ends do
		game.now = game.now + 0.05
		local due = game.timers
		game.timers = {}
		for _, t in ipairs(due) do
			if t.cancelled then -- dropped
			elseif t.at > game.now + 1e-9 then
				game.timers[#game.timers + 1] = t
			else
				t.fn()
				if t.every and not t.cancelled then
					t.at = t.at + t.every
					game.timers[#game.timers + 1] = t
				end
			end
		end
		if watch then watch() end
	end
end

function game.cells()
	local out = {}
	for i, texture in ipairs(game.EdgeHUDStrip.textures) do out[i] = texture.color end
	return table.concat(out)
end

game.player = { name = "Thörnwick", realm = "Testrealm", class = "HUNTER", level = 23, xp = 12345, xpMax = 27400,
	rested = 70000, zone = "Duskwood", subzone = "Raven Hill" }

-- A secret value behaves like the real thing: any operation on it is an error.
local function refuse() error("operation on a secret value") end
local secretMeta = { __eq = refuse, __lt = refuse, __le = refuse, __add = refuse, __sub = refuse, __concat = refuse, __index = refuse, __tostring = refuse, __len = refuse }
local secretValue = setmetatable({}, secretMeta)
function issecretvalue(value) return rawequal(value, secretValue) end
local function get(field)
	if game.secret[field] then return secretValue end
	return game.player[field]
end

function UnitName() return get("name") end
function GetRealmName() return get("realm") end
function UnitClass() return "Localized", get("class"), 3 end
function UnitLevel() return get("level") end
function UnitXP() return get("xp") end
function UnitXPMax() return get("xpMax") end
function GetXPExhaustion() return get("rested") end
function GetZoneText() return get("zone") end
function GetSubZoneText() return get("subzone") end
function GetMaxPlayerLevel() return 60 end
game.money, game.unspent, game.durability = 123456, 2, { [1] = { 40, 100 }, [5] = { 0, 60 }, [16] = { 80, 80 } }
game.bags = { [0] = { 4, 16, 0 }, { 5, 14, 0 }, { 0, 14, 0 }, { 30, 200, 1 }, { 0, 0, 0 } }
function GetMoney() return game.secret.money and secretValue or game.money end
function GetInventoryItemDurability(slot)
	if game.secret.durability then return secretValue, secretValue end
	local d = game.durability[slot]
	if d then return d[1], d[2] end
end
NUM_BAG_SLOTS = 4
C_Container = {
	GetContainerNumFreeSlots = function(bag)
		if game.secret.bags then return secretValue, secretValue end
		return game.bags[bag][1], game.bags[bag][3]
	end,
	GetContainerNumSlots = function(bag) return game.bags[bag][2] end,
}
C_ClassTalents = { HasUnspentTalentPoints = function()
	if game.secret.talents then return secretValue, secretValue, secretValue end
	return game.unspent > 0, game.unspent, 0
end }

-- Each quest: id, title, level, objectives as { text, done, needed }, ready, failed.
game.log = {
	{ header = "Duskwood" },
	{ 56, "The Night Watch", 24, { { "8/15 Skeletal Fiend slain", 8, 15 }, { "3/15 Skeletal Horror slain", 3, 15 } } },
	{ 57, "Wörgen in the Woods", 23, { { "6/6 Nightbane Shadow Weaver slain", 6, 6 } }, true },
	{ 58, "Raven Hill", 22, {} },
	{ 59, "The Missing Diplomat", 28, { { "Escort Bridges to safety", 0, 1 } }, false, true },
}
game.logReads = 0
local function quest(id)
	for _, q in ipairs(game.log) do
		if q[1] == id then return q end
	end
end
C_QuestLog = {
	GetNumQuestLogEntries = function()
		game.logReads = game.logReads + 1
		if game.secret.quests then return secretValue, secretValue end
		return #game.log, #game.log - 1
	end,
	GetInfo = function(i)
		local q = game.log[i]
		return { title = game.secret.titles and secretValue or q.header or q[2], questID = q[1] or 0, level = q[3] or 0, isHeader = q.header ~= nil, isHidden = false }
	end,
	GetQuestObjectives = function(id)
		if game.breakQuests then error("changed API") end
		local out = {}
		for i, o in ipairs(quest(id)[4]) do out[i] = { text = o[1], type = "monster", finished = o[2] >= o[3], numFulfilled = o[2], numRequired = o[3] } end
		return out
	end,
	ReadyForTurnIn = function(id) return quest(id)[5] or false end,
	IsComplete = function(id) return quest(id)[5] or false end,
	IsFailed = function(id) return quest(id)[6] or false end,
}

game.questXp = { [56] = 1500, [57] = 1350, [58] = 90, [59] = 2000 }
function GetQuestLogRewardXP(id)
	if game.secret.quests then return secretValue end
	return game.questXp[id]
end

-- By item id: in the bags, in the bank, in the account bank.
game.items = { [2318] = { 40, 15, 5 }, [2589] = { 0, 70000, 0 }, [4289] = { 3, 0, 0 }, [6948] = { 1, 0, 0 } }
C_Item = { GetItemCount = function(id, bank, _, _, account)
	if game.secret.items then return secretValue end
	local item = game.items[id] or { 0, 0, 0 }
	return item[1] + (bank and item[2] or 0) + (account and item[3] or 0)
end }

-- By spell id.
game.recipes = { [2331] = true, [1297122] = true, [133] = true }
game.side = "Horde"
C_SpellBook = { IsSpellKnown = function(id)
	if game.secret.recipes then return secretValue end
	return game.recipes[id] or false
end }
function UnitFactionGroup() return game.secret.recipes and secretValue or game.side end

-- Cooldowns by item or spell id: { start, duration }. The transmutes 17187 and 17560 share one.
game.home, game.cooldowns = "Darkshire", {}
local function cooldown(id)
	local c = game.cooldowns[id] or { 0, 0 }
	return c[1], c[2]
end
function GetBindLocation() return game.secret.cooldowns and secretValue or game.home end
C_Container.GetItemCooldown = function(id)
	if game.secret.items then return secretValue, secretValue, 1 end
	local start, duration = cooldown(id)
	return start, duration, 1
end
C_Spell = {
	GetSpellName = function(id) return ({ [18560] = "Mooncloth", [17187] = "Transmute: Arcanite", [11479] = "Transmute: Iron to Gold" })[id] end,
	GetSpellCooldown = function(id)
		if game.secret.cooldowns then return { startTime = secretValue, duration = secretValue, isEnabled = true, isActive = true } end
		local start, duration = cooldown(id)
		return { startTime = start, duration = duration, isEnabled = true, isActive = duration > 0 }
	end,
}

-- By slot: name, skill, maximum, id. The second primary one isn't learned.
game.professions = { [3] = { "Skinning", 110, 150, 393 }, [7] = { "Köche", 75, 75, 185 }, [8] = { "Fishing", 1, 75, 356 } }
function GetProfessions()
	if game.professions[3] then return 3, nil, nil, 8, 7 end
end
function GetProfessionInfo(slot)
	local p = game.professions[slot]
	if game.secret.professions then return p[1], 134400, secretValue, secretValue, 1, 0, p[4], 0 end
	return p[1], 134400, p[2], p[3], 1, 0, p[4], 0
end

Enum = { TrainerType = { General = 0, TalentsObsolete = 1, Tradeskills = 2, Pet = 3 } }
-- The open profession window: { base id, parent id }, linked when it is somebody else's.
game.crafting = nil
C_TradeSkillUI = {
	GetBaseProfessionInfo = function()
		if game.secret.professions then return { professionID = secretValue } end
		local open = game.crafting or { 0 }
		return { professionID = open[1], parentProfessionID = open[2] }
	end,
	IsTradeSkillLinked = function() return game.crafting ~= nil and game.crafting.linked == true end,
}

game.trainer = { kind = 0, filters = { available = true, unavailable = true, used = false }, services = {} }
C_Trainer = { GetTrainerType = function() return game.trainer.kind end }
function GetTrainerServiceTypeFilter(filter) return game.trainer.filters[filter] end
local function services()
	local out = {}
	for _, s in ipairs(game.trainer.services) do
		if game.trainer.filters[s[2]] then out[#out + 1] = s end
	end
	return out
end
function GetNumTrainerServices() return #services() end
function GetTrainerServiceInfo(i)
	local s = services()[i]
	return s[1], s[2], 134400, s[3], s[4], "Survival"
end
-- The fifth value of a service is the profession it needs.
function GetTrainerServiceSkillReq(i)
	if game.secret.professions then return secretValue, secretValue, true end
	return services()[i][5], 50, true
end
function GetTrainerTradeskillRankValues()
	local bar = game.trainer.bar or { 0, 0 }
	return bar[1], bar[2], 0
end

-- Outside unless game.dungeon is { name, id, map }.
COMBATLOG_XPGAIN_FIRSTPERSON, UNITDIESOTHER, INSTANCE_RESET_SUCCESS = "%s dies, you gain %d experience.", "%s dies.", "%s has been reset."
function IsInInstance() return game.dungeon ~= nil, game.dungeon and "party" or "none" end
function GetInstanceInfo()
	local d = game.dungeon or { "Azeroth", 0 }
	if game.secret.dungeon then return secretValue, secretValue, 1, "Normal", 5, 0, false, secretValue, 5 end
	return d[1], game.dungeon and "party" or "none", 1, "Normal", 5, 0, false, d[2], 5
end
C_Map = { GetBestMapForUnit = function() return game.dungeon and game.dungeon[3] end }
function UnitIsDeadOrGhost() return game.dead or false end
function game.secretValue() return secretValue end
function time() return 1790000000 + math.floor(game.now) end

function GetPhysicalScreenSize() return 5120, 1440 end
function GetTime() return game.now end
function debugprofilestop() return os.clock() * 1000 end
function print(message) game.printed[#game.printed + 1] = message end
SlashCmdList = {}

function game.load(folder)
	local ns = {}
	for line in io.lines(folder .. "/EdgeHUD.toc") do
		local file = line:match("^([%w]+%.lua)")
		if file then assert(loadfile(folder .. "/" .. file))("EdgeHUD", ns) end
	end
	return ns
end

return game
