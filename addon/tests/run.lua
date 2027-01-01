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
		game.run(18, function()
			local cells = game.cells()
			if cells ~= seen then
				seen, pages = cells, pages + 1
				write(name, " ", cells, "\n")
			end
		end)
	end
	export("sample")
	game.recipes[17187], game.recipes[17560], game.recipes[18560], game.items[15846] = true, true, true, { 0, 1, 0 }
	game.cooldowns = { [6948] = { game.now - 600, 3600 }, [17187] = { game.now, 169200 }, [15846] = { game.now, 1.5 } }
	export("cooldowns")
	game.recipes[17187], game.recipes[17560], game.recipes[18560], game.items[15846], game.cooldowns = nil, nil, nil, nil, {}
	game.trainer.services = { { "Serpent Sting", "available", 22, "Rank 3" }, { "Aimed Shot", "available", 20, "(Rank 1)" },
		{ "Scatter Shot", "available", 22, "" }, { "Volley", "unavailable", 40, "Rank 1" } }
	game.fire("TRAINER_SHOW")
	export("trainer")
	EdgeHUDCharDB.trainer = nil
	game.fire("TRAINER_CLOSED")
	game.crafting = { 2948, 393 }
	game.fire("TRADE_SKILL_SHOW")
	export("crafting")
	game.crafting = nil
	game.fire("TRADE_SKILL_CLOSE")
	game.dungeon = { "The Deadmines", 36, 291 }
	game.fire("PLAYER_ENTERING_WORLD")
	game.run(1)
	game.fire("PLAYER_REGEN_DISABLED")
	game.run(2)
	game.fire("ENCOUNTER_END", 2741, "Rhahk'Zor", 1, 5, 1)
	game.fire("CHAT_MSG_COMBAT_XP_GAIN", "Sneed's Shredder dies, you gain 210 experience.")
	game.player.xp, game.money = game.player.xp + 210, game.money + 55
	export("dungeon")
	RXPCData = { currentGuideName = "06-10 Durotar" }
	RXPFrame = { activeSteps = {
		{ index = 3, sticky = true, active = true, elements = { { text = "Kill |cffff0000Boars|r as you go", textOnly = true } } },
		{ index = 114, active = true, elements = {
			{ text = "|Tinterface/worldmap/chatbubble_64grey.blp:20|tTalk to |cRXP_FRIENDLY_Gar'Thok::3139|r", textOnly = true },
			{ text = "Accept Encroachment", completed = true }, { text = " " }, { tooltipText = "hidden" },
			{ text = "Kill Razormane  Quilboars\nQuilboar slain: 1/4" } } },
		{ index = 200, active = true, tip = true, elements = { { text = "A tip" } } },
	} }
	export("step")
	RXPFrame, RXPCData = nil, nil
	game.dungeon = nil
	game.player.xp, game.money = game.player.xp - 210, game.money - 55
	game.secret = { name = true, class = true, xp = true, zone = true, rested = true, money = true, durability = true, bags = true, talents = true, quests = true, professions = true, items = true, recipes = true, cooldowns = true }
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

local function status()
	game.printed = {}
	SlashCmdList.EDGEHUD("status")
	return table.concat(game.printed, "\n")
end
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

local function window(expected, name)
	local text = status():match("open window: (.-)\n")
	check(name .. " (" .. text .. ")", text == expected)
end
window("none", "no window after the trainer")
T.services = { { "Bows", "available", 0, "" } }
game.fire("TRAINER_SHOW")
window("none", "a weapon master doesn't open the guide")
T.services = { { "Volley", "unavailable", 40, "Rank 1" } }
game.fire("TRAINER_SHOW")
window("trainer", "the class trainer does")
T.services = {}
game.fire("TRAINER_UPDATE")
window("trainer", "also with nothing left to learn")
T.kind = 2
game.fire("TRAINER_SHOW")
window("none", "a profession trainer with nothing to go by doesn't")
T.services = { { "Gold Bar", "available", 0, "", "Mining" } }
game.fire("TRAINER_SHOW")
window("none", "nor does one for a profession I don't know")
T.services = { { "Minor Healing Potion", "available", 0, "" }, { "Spiced Wolf Meat", "available", 0, "", "Köche" } }
game.secret = { professions = true }
game.fire("TRAINER_SHOW")
window("none", "a secret requirement is no profession")
game.secret = {}
game.fire("TRAINER_UPDATE")
window("profession 185", "a profession trainer names his profession")
T.services = {}
game.fire("TRAINER_UPDATE")
window("profession 185", "buying the last recipe changes nothing")
game.crafting = { 356 }
game.fire("TRADE_SKILL_SHOW")
window("profession 356", "a profession opened at the trainer comes first")
game.crafting = nil
game.fire("TRADE_SKILL_CLOSE")
game.fire("TRAINER_CLOSED")
window("none", "leaving the profession trainer clears it")
T.bar = { 110, 150 }
game.fire("TRAINER_SHOW")
window("profession 393", "with nothing left to learn the skill bar tells")
T.bar, T.kind = nil, 0
game.fire("TRAINER_SHOW")
window("trainer", "going straight to the class trainer")
game.fire("TRAINER_CLOSED")
game.crafting = { 186 }
game.fire("TRADE_SKILL_SHOW")
window("profession 186", "an open profession is named")
game.run(6)
-- the new one opens before the old one closes
game.crafting = { 2948, 393 }
game.fire("TRADE_SKILL_SHOW")
game.fire("TRADE_SKILL_CLOSE")
game.fire("TRADE_SKILL_LIST_UPDATE")
window("profession 393", "switching inside the window names the new one")
local sent
game.run(0.6, function() if messageType() == 13 then sent = true end end)
check("the window goes out within half a second", sent == true)
game.crafting.linked = true
window("none", "somebody else's profession doesn't count")
game.secret = { professions = true }
window("none", "a secret profession is no window")
game.secret, game.crafting = {}, nil
game.fire("TRADE_SKILL_CLOSE")
window("none", "closing it clears it")
game.run(3.4) -- 10 s in all, the checks further down count on the heartbeat

local quiet = paintsDuring(4, function() game.fire("PLAYER_XP_UPDATE") end)
check("events without a change add no paints (" .. quiet .. " in 4 s)", quiet <= 8)

game.secret = { name = true, realm = true, class = true, level = true, xp = true, xpMax = true, rested = true, zone = true, subzone = true,
	money = true, durability = true, bags = true, talents = true, titles = true }
check("secret values cause no error", pcall(function()
	game.fire("PLAYER_XP_UPDATE")
	game.run(12)
	SlashCmdList.EDGEHUD("status")
end))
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

check("no step without RestedXP", status():find("RestedXP step: none", 1, true) ~= nil)
RXPFrame = { activeSteps = {} }
check("nor without a guide", status():find("RestedXP step: none", 1, true) ~= nil)
RXPFrame.activeSteps[1] = { index = 5, active = true, elements = { { text = "Grind to level 4" } } }
game.run(14)
local before5, stepPaint = ns.Protocol.EncodeStep(game.player.name, ns.ReadGuideStep()), nil
RXPFrame.activeSteps[1].elements[1].completed = true
last = game.cells()
game.run(1.2, function()
	if game.cells() ~= last then
		last = game.cells()
		stepPaint = stepPaint or messageType() == 11
	end
end)
check("a finished line shows without any event", stepPaint and before5 ~= ns.Protocol.EncodeStep(game.player.name, ns.ReadGuideStep()))
for i = 1, 40 do RXPFrame.activeSteps[1].elements[i] = { text = ("long "):rep(100) } end
check("a huge step stays small enough", ns.Protocol.PageCount(ns.Protocol.EncodeStep("x", ns.ReadGuideStep())) <= 16)
RXPFrame.activeSteps = { 1, "x", { active = true, elements = 5 } }
check("a changed RestedXP is no error", status():find("RestedXP step: unavailable", 1, true) ~= nil and pcall(game.run, 3))
RXPFrame.activeSteps = { { index = 5, active = true, elements = { { text = game.secretValue() } } } }
check("neither is a secret text", status():find("RestedXP step: none", 1, true) ~= nil and pcall(game.run, 3))
RXPFrame = nil

local function cooling() return table.concat({ status():match("hearthstone: [^\n]*"), status():match("cooldown: .*\n   dungeon") }, "\n") end
check("the hearthstone is ready and no craft has a cooldown", status():find("hearthstone: Darkshire, ready\n   dungeon", 1, true) ~= nil)
game.cooldowns[6948] = { game.now - 600, 3600 }
check("a used hearthstone counts down (" .. cooling() .. ")", cooling():match("ready in (%d+) s") + 0 >= 2999 and cooling():match("ready in (%d+) s") + 0 <= 3001)
local first, changes = ns.ReadCooldowns(game.player.name).hearthstone, 0
game.run(20, function()
	if ns.ReadCooldowns(game.player.name).hearthstone ~= first then changes = changes + 1 end
end)
check("the moment it is ready doesn't jitter", changes == 0)
game.cooldowns[6948] = { game.now + 2 ^ 32 / 1000 - 600, 3600 }
check("nor does the game's clock starting over matter", math.abs(ns.ReadCooldowns(game.player.name).hearthstone - time() - 3000) <= 1)
game.cooldowns[6948] = { game.now, 1.5 }
check("the global cooldown doesn't count", status():find("hearthstone: Darkshire, ready\n", 1, true) ~= nil)
game.recipes[17187] = true
check("one transmute goes by its own name", status():find("cooldown: Transmute: Arcanite, ready\n", 1, true) ~= nil)
game.recipes[17560], game.recipes[11479] = true, true
check("several that share a cooldown count once", status():find("cooldown: Transmutes, ready\n   cooldown: Transmute: Iron to Gold, ready\n   dungeon", 1, true) ~= nil)
game.cooldowns[17187] = { game.now, 169200 }
status()
game.secret = { cooldowns = true }
check("hidden in combat, the last known moment holds", status():find("hearthstone: unavailable, ready\n   cooldown: Transmutes, ready in 1692", 1, true) ~= nil and pcall(game.run, 3))
ns.ReadCooldowns("Somebody else")
check("but not another character's", status():find("cooldown: Transmutes, unavailable", 1, true) ~= nil)
game.secret = {}
C_Spell, game.keep = nil, C_Spell
C_Container.GetItemCooldown, game.keep2 = nil, C_Container.GetItemCooldown
check("a client without these calls is fine", status():find("hearthstone: Darkshire, unavailable", 1, true) ~= nil and pcall(game.run, 3))
C_Spell, C_Container.GetItemCooldown = game.keep, game.keep2
game.recipes[17187], game.recipes[17560], game.recipes[11479], game.cooldowns = nil, nil, nil, {}

local function run(expected, name)
	game.run(1)
	local text = status():match("dungeon: ([^\n]*)")
	check(name .. " (" .. text .. ")", text:find(expected, 1, true) ~= nil)
end
local function enter(name, id, map)
	game.dungeon = name and { name, id, map }
	game.fire("PLAYER_ENTERING_WORLD")
	game.run(1)
end
game.fire("ENCOUNTER_END", 1, "World boss", 1, 5, 1)
run("none", "no run outside")
enter("The Deadmines", 36, 291)
run("The Deadmines (36), map 291, nothing pulled yet, 0 XP, 0 copper (at most 0 at once), 0 encounters and 0 kinds", "a run starts at the door")
game.fire("PLAYER_REGEN_DISABLED")
game.run(10)
game.player.xp, game.money = game.player.xp + 100, game.money + 30
game.fire("CHAT_MSG_COMBAT_XP_GAIN", "Defias Miner dies, you gain 100 experience. (+10 group bonus)")
game.fire("CHAT_MSG_COMBAT_HOSTILE_DEATH", "Defias Miner dies.")
run("11 s since the first pull, 100 XP, 30 copper (at most 30 at once), 0 encounters and 1 kinds", "a kill counts once with its XP and money")
game.fire("ENCOUNTER_START", 2741, "Rhahk'Zor", 1, 5)
game.fire("ENCOUNTER_END", 2741, "Rhahk'Zor", 1, 5, 0)
run("0 encounters", "a wipe is no kill")
game.fire("ENCOUNTER_START", 2741, "Rhahk'Zor", 1, 5)
game.fire("ENCOUNTER_END", 2741, "Rhahk'Zor", 1, 5, 1)
game.fire("BOSS_KILL", 2741, "Rhahk'Zor")
run("1 encounters", "both boss events count one kill")
game.money = game.money - 500
game.fire("PLAYER_MONEY")
game.run(1)
game.money = game.money + 20
game.fire("PLAYER_MONEY")
game.run(1)
local purse = game.money
game.money = 0
game.fire("PLAYER_ENTERING_WORLD")
game.run(3)
game.money = purse
game.fire("PLAYER_MONEY")
run("50 copper (at most 30 at once)", "a moment without the real amount is no gain")
local kept = game.player.xp
game.player.level, game.player.xp, game.player.xpMax = 24, 50, 30000
game.fire("PLAYER_XP_UPDATE")
run(("%d XP, 50 copper"):format(100 + 27400 - kept + 50), "XP goes on over a level-up, spending doesn't count")
local before = status():match("dungeon: .- pulled?[^,]*") or status():match("first pull, ([^\n]*)")
game.dead = true
enter(nil)
game.player.xp = game.player.xp + 1000
game.fire("PLAYER_XP_UPDATE")
run("none", "outside the run is hidden")
game.dead = false
enter("The Deadmines", 36, 292)
check("running back from the graveyard goes on without what happened outside", status():find(before, 1, true) ~= nil)
SlashCmdList.EDGEHUD("off")
SlashCmdList.EDGEHUD("on")
run(before, "so does a reload")
enter(nil)
enter("The Deadmines", 36, 291)
game.fire("ENCOUNTER_START", 2741, "Rhahk'Zor", 1, 5)
run("0 XP, 0 copper (at most 0 at once), 0 encounters", "a boss that is alive again means a new run")
enter(nil)
enter("The Deadmines", 36, 300)
run("nothing pulled yet", "another door is another run")
game.fire("PLAYER_REGEN_DISABLED")
enter(nil)
game.run(1900)
enter("The Deadmines", 36, 300)
run("nothing pulled yet", "so is coming back half an hour later")
game.fire("PLAYER_REGEN_DISABLED")
enter(nil)
game.fire("CHAT_MSG_SYSTEM", "The Deadmines has been reset.")
enter("The Deadmines", 36, 300)
run("nothing pulled yet", "so is a reset")
game.fire("PLAYER_REGEN_DISABLED")
SlashCmdList.EDGEHUD("newrun")
run("nothing pulled yet", "newrun starts over")
enter("Wailing Caverns", 43, 279)
run("Wailing Caverns (43)", "another dungeon is another run")
check("secret boss events cause no error", pcall(function()
	local s = game.secretValue()
	for _, event in ipairs({ "ENCOUNTER_START", "ENCOUNTER_END", "BOSS_KILL", "CHAT_MSG_COMBAT_XP_GAIN", "CHAT_MSG_COMBAT_HOSTILE_DEATH", "CHAT_MSG_SYSTEM" }) do game.fire(event, s, s, s, s, s) end
end))
run("0 encounters and 0 kinds", "and count nothing")
enter(nil)
game.secret = { dungeon = true }
enter("Wailing Caverns", 43, 279)
run("unavailable (0)", "a secret dungeon has no name")
game.secret = {}
for i = 1, 100 do game.fire("CHAT_MSG_COMBAT_HOSTILE_DEATH", "Creature " .. i .. " dies.") end
run("80 kinds", "the list of enemies has an end")
enter(nil)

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
for _ = 1, 2000 do
	ns.ReadMaterials()
	ns.ReadRecipes()
end
write(("      reading the materials and recipes takes %.3f ms here\n"):format((os.clock() - started) / 2))
started = os.clock()
for _ = 1, 2000 do ns.ReadQuests() end
write(("      one read of %d quests takes %.3f ms here\n"):format(#ns.ReadQuests(), (os.clock() - started) / 2))

os.exit(failures == 0 and 0 or 1)
