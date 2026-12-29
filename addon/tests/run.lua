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
		game.fire("PLAYER_XP_UPDATE")
		game.run(1.5, function()
			local cells = game.cells()
			if cells ~= seen then
				seen, pages = cells, pages + 1
				write(name, " ", cells, "\n")
			end
		end)
	end
	export("sample")
	game.secret = { name = true, class = true, xp = true, zone = true, rested = true }
	export("hidden")
	game.secret = {}
	game.player.zone, game.player.subzone = ("é"):rep(40), ("é"):rep(40)
	game.player.name, game.player.realm, game.player.rested = ("é"):rep(24), ("é"):rep(24), nil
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

local function paintsDuring(seconds, act)
	local last, paints, shortest, previous = game.cells(), 0, math.huge, nil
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

local idle = paintsDuring(20)
check("an idle character only gets the heartbeat (" .. idle .. " paints in 20 s)", idle >= 9 and idle <= 10)

local busy, gap = paintsDuring(10, function()
	game.player.xp = game.player.xp + 1
	game.fire("PLAYER_XP_UPDATE")
end)
check("a flood of events stays within 4 paints a second (" .. busy .. " in 10 s)", busy <= 40 and busy >= 30 and gap > 0.249)

local before = game.cells()
for _ = 1, 50 do game.fire("PLAYER_XP_UPDATE") end
game.run(0.3)
check("events without a change don't paint", game.cells() == before or paintsDuring(0.3) == 0)

game.secret = { name = true, realm = true, class = true, level = true, xp = true, xpMax = true, rested = true, zone = true, subzone = true }
check("secret values cause no error", pcall(function() game.fire("PLAYER_XP_UPDATE"); game.run(3); SlashCmdList.EDGEHUD("status") end))
check("status says unavailable", table.concat(game.printed, "\n"):find("level: unavailable", 1, true) ~= nil)
game.secret = {}

SlashCmdList.EDGEHUD(" OFF ")
check("off hides the strip and stops the timers", not game.EdgeHUDStrip.shown and EdgeHUDDB.enabled == false and paintsDuring(5) == 0)
SlashCmdList.EDGEHUD("on")
game.run(0.5)
check("on brings it back", game.EdgeHUDStrip.shown and EdgeHUDDB.enabled and paintsDuring(5) >= 2)

local started = os.clock()
for i = 1, 2000 do ns.Strip.Paint(ns.Protocol.EncodeCharacter(ns.ReadState()), 1, 1, 0, i % 256) end
write(("      one paint takes %.3f ms here, without the game's own drawing\n"):format((os.clock() - started) / 2))

os.exit(failures == 0 and 0 or 1)
