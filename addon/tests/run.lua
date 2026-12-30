-- Run from the repository root: luajit addon/tests/run.lua [export]
-- With "export" it prints the strip's cells for a set of characters, for the companion's tests.
package.path = "addon/tests/?.lua;" .. package.path
local write = io.write
local game = require("game")
local ns = game.load("addon/EdgeHUD")

local function login()
	game.fire("PLAYER_LOGIN")
	game.fire("PLAYER_ENTERING_WORLD")
	game.run(0.5)
end

if arg[1] == "export" then
	login()
	local function export(name)
		local seen, pages = nil, 0
		game.fire("PLAYER_ENTERING_WORLD")
		-- Long enough for a whole round of refreshes.
		game.run(12, function()
			local cells = game.cells()
			if cells ~= seen then
				seen, pages = cells, pages + 1
				write(name, " ", cells, "\n")
			end
		end)
	end
	export("sample")
	game.trainer.services = { { "Serpent Sting", "available", 22, "Rank 3" }, { "Aimed Shot", "available", 20, "(Rank 1)" },
		{ "Scatter Shot", "available", 22, "" }, { "Volley", "unavailable", 40, "Rank 1" } }
	game.fire("TRAINER_SHOW")
	export("trainer")
	EdgeHUDCharDB.trainer = nil
	game.secret = { name = true, class = true, xp = true, zone = true, rested = true, money = true, durability = true, bags = true, talents = true, quests = true, professions = true, items = true, recipes = true }
	export("hidden")
	game.secret = {}
	game.player.zone, game.player.subzone = ("é"):rep(40), ("é"):rep(40)
	game.player.name, game.player.realm, game.player.rested = ("é"):rep(24), ("é"):rep(24), nil
	game.professions, game.items, game.recipes, game.side = {}, {}, {}, "Neutral"
	game.log = { { 90, ("é"):rep(30), 60, {} } }
	for i = 1, 6 do game.log[1][4][i] = { i .. ("é"):rep(60), i, 300 } end
	export("long")
	return
end

local failures = 0
local function check(name, ok)
	if not ok then failures = failures + 1 end
	write(ok and "ok    " or "FAIL  ", name, "\n")
end

login()
check("one unit is one physical pixel", math.abs(game.EdgeHUDStrip.scale - 768 / 1440) < 1e-9)
check("every cell is painted", #game.cells() == 396)

local last
local function paintsDuring(seconds, act)
	local paints, shortest, previous = 0, math.huge, nil
	last = game.cells()
	game.run(seconds, function()
		if act then act() end
		local cells = game.cells()
		if cells ~= last then
			last, paints = cells, paints + 1
			if previous then shortest = math.min(shortest, game.now - previous) end
			previous = game.now
		end
	end)
	return paints, shortest
end

local idle, idleGap = paintsDuring(20)
check("an idle character only gets the heartbeat (" .. idle .. " paints in 20 s)", idle >= 28 and idle <= 40 and idleGap > 0.249)

local busy, gap = paintsDuring(10, function()
	game.player.xp = game.player.xp + 1
	game.fire("PLAYER_XP_UPDATE")
end)
check("a flood of events stays within 4 paints a second (" .. busy .. " in 10 s)", busy <= 40 and busy >= 30 and gap > 0.249)

game.logReads = 0
game.run(10, function() game.fire("QUEST_LOG_UPDATE") end)
check("a flood of quest events reads the log at most twice a second (" .. game.logReads .. " in 10 s)", game.logReads <= 20)

-- A type byte sits in the third frame byte; the cells carry three bits each after eight references.
local function messageType()
	local bits = 0
	for i = 1, 8 do
		local bit24 = 16 + i - 1
		local cell = game.EdgeHUDStrip.textures[8 + math.floor(bit24 / 3) + 1].color
		bits = bits * 2 + math.floor(cell / 2 ^ (2 - bit24 % 3)) % 2
	end
	return bits
end
game.run(1)
game.log[2][4][1] = { ("x"):rep(80), 9, 15 }
for i = 3, 8 do game.log[2][4][i] = { ("y"):rep(80), i, 15 } end
game.fire("QUEST_LOG_UPDATE")
local kinds = {}
game.run(2.4, function()
	if #kinds == 0 and messageType() == 3 then
		game.player.xp = game.player.xp + 1
		game.fire("PLAYER_XP_UPDATE")
	end
	if game.cells() ~= last then
		last = game.cells()
		kinds[#kinds + 1] = messageType()
	end
end)
local order = table.concat(kinds)
check("XP doesn't wait for a long quest (" .. order .. ")", order:find("^31.*3") ~= nil)
for i = 8, 3, -1 do game.log[2][4][i] = nil end

local function status() game.printed = {} SlashCmdList.EDGEHUD("status") return table.concat(game.printed, "\n") end
check("status reads the supplies", status():find("freeSlots: 9\n   totalSlots: 44\n   durability: 0\n   broken: 1\n   talentPoints: 2", 1, true) ~= nil)
check("headers don't count as quests", status():find("quests: 4", 1, true) ~= nil)
game.breakQuests = true
check("a broken quest call only costs the quests", status():find("quests: 4", 1, true) ~= nil and pcall(game.run, 3))
game.breakQuests = false
C_QuestLog.GetNumQuestLogEntries, game.keep = error, C_QuestLog.GetNumQuestLogEntries
check("a failing quest log is unavailable", status():find("quests: unavailable", 1, true) ~= nil and pcall(game.run, 12))
C_QuestLog.GetNumQuestLogEntries = game.keep

local function trainer(expected, name)
	local text = status():match("trainerVisited: (.-)\n   quests"):gsub("\n   %w+: ", " ")
	check(name .. " (" .. text .. ")", text == expected)
end
local T = game.trainer
trainer("0 unavailable unavailable", "no reminder before the first visit")
T.kind, T.services = 2, { { "Expert Cook", "available", 10, "" } }
game.fire("TRAINER_SHOW")
trainer("0 unavailable unavailable", "a cooking trainer isn't the class trainer")
T.kind, T.services = 0, { { "Bows", "available", 0, "" } }
game.fire("TRAINER_SHOW")
trainer("0 unavailable unavailable", "neither is a weapon master")
game.fire("TRAINER_CLOSED")
T.services = { { "Aimed Shot", "available", 20, "Rank 1" }, { "Scatter Shot", "available", 22, "" }, { "Volley", "unavailable", 40, "Rank 1" }, { "Trap", "used", 16, "" } }
T.filters.unavailable = false
game.fire("TRAINER_SHOW")
trainer("0 unavailable unavailable", "a filtered list isn't trusted")
T.filters.unavailable = true
game.fire("TRAINER_UPDATE")
trainer("1 2 40", "the class trainer's list is remembered")
T.services[1][2] = "used"
game.fire("TRAINER_UPDATE")
trainer("1 1 40", "buying a spell takes it off the list")
T.services[2][2] = "used"
game.fire("TRAINER_UPDATE")
game.fire("TRAINER_CLOSED")
trainer("1 0 40", "nothing left until the next level that brings one")
game.player.level = 40
trainer("1 1 unavailable", "that level brings the reminder back")
T.services[3][2] = "used"
T.services[4] = { "Wyvern Sting", "unavailable", 50, "" }
T.filters.used = true
game.fire("TRAINER_SHOW")
trainer("1 0 50", "a later visit replaces what was learned elsewhere")
game.fire("TRAINER_CLOSED")
game.player.level = 23

local quiet = paintsDuring(4, function() game.fire("PLAYER_XP_UPDATE") end)
check("events without a change add no paints (" .. quiet .. " in 4 s)", quiet <= 8)

game.secret = { name = true, realm = true, class = true, level = true, xp = true, xpMax = true, rested = true, zone = true, subzone = true,
	money = true, durability = true, bags = true, talents = true, titles = true }
check("secret values cause no error", pcall(function() game.fire("PLAYER_XP_UPDATE"); game.run(12); SlashCmdList.EDGEHUD("status") end))
check("status says unavailable", status():find("money: unavailable", 1, true) ~= nil and table.concat(game.printed, "\n"):find("level: unavailable", 1, true) ~= nil)
game.secret = { quests = true }
check("a secret quest log is unavailable", status():find("quests: unavailable", 1, true) ~= nil)
game.secret = {}

check("professions show skill and maximum", status():find("Skinning: 110 of 150\n   Fishing: 1 of 75\n   Köche: 75 of 75", 1, true) ~= nil)
game.secret = { professions = true }
check("secret professions are unavailable", status():find("professions: unavailable", 1, true) ~= nil and pcall(game.run, 3))
game.secret = {}
check("only materials you have are counted", status():find("materials: 3 kinds", 1, true) ~= nil)
check("only recipes you know are counted", status():find("recipes: 2 known, side: Horde", 1, true) ~= nil)
game.secret = { recipes = true }
check("secret recipes are unavailable", status():find("recipes: unavailable known, side: unavailable", 1, true) ~= nil and pcall(game.run, 3))
game.secret = { items = true }
check("secret item counts are unavailable", status():find("materials: unavailable", 1, true) ~= nil and pcall(game.run, 3))
game.secret = {}
GetProfessions, game.keep = nil, GetProfessions
check("a client without professions is fine", status():find("professions: unavailable", 1, true) ~= nil and pcall(game.run, 3))
GetProfessions = game.keep

SlashCmdList.EDGEHUD(" OFF ")
check("off hides the strip and stops the timers", not game.EdgeHUDStrip.shown and EdgeHUDDB.enabled == false and paintsDuring(5) == 0)
SlashCmdList.EDGEHUD("on")
game.run(0.5)
check("on brings it back", game.EdgeHUDStrip.shown and EdgeHUDDB.enabled and paintsDuring(5) >= 2)

local started = os.clock()
for i = 1, 2000 do ns.Strip.Paint(ns.Protocol.EncodeCharacter(ns.ReadState()), 1, 1, 0, i % 256) end
write(("      one paint takes %.3f ms here, without the game's own drawing\n"):format((os.clock() - started) / 2))
started = os.clock()
for _ = 1, 2000 do ns.ReadQuests() end
started = os.clock()
for _ = 1, 2000 do ns.ReadMaterials() ns.ReadRecipes() end
write(("      reading the materials and recipes takes %.3f ms here\n"):format((os.clock() - started) / 2))
started = os.clock()
for _ = 1, 2000 do ns.ReadQuests() end
write(("      one read of %d quests takes %.3f ms here\n"):format(#ns.ReadQuests(), (os.clock() - started) / 2))

os.exit(failures == 0 and 0 or 1)
