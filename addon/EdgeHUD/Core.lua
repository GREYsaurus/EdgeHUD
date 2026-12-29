-- Decides when to paint: on changes, at most four times a second, plus a slow heartbeat.
local _, ns = ...

local P, Strip = ns.Protocol, ns.Strip

local MIN_INTERVAL = 0.25
local HEARTBEAT = 2

local EVENTS = {
	"PLAYER_ENTERING_WORLD", "PLAYER_XP_UPDATE", "PLAYER_LEVEL_UP", "UPDATE_EXHAUSTION", "PLAYER_UPDATE_RESTING",
	"ZONE_CHANGED", "ZONE_CHANGED_INDOORS", "ZONE_CHANGED_NEW_AREA",
}

local events = CreateFrame("Frame")
local heartbeat
local running, scheduled, debugging = false, false, false
local payload, nextPage, pageCount = nil, 0, 0
local sequence, messageId = math.random(0, 255), math.random(0, 255)
local lastPaint = 0
local stats = { paints = 0, changes = 0, slowest = 0 }

local function say(message, ...) print("|cffa24be0EdgeHUD:|r " .. message:format(...)) end

local schedule

local function paint()
	local started = debugprofilestop()
	sequence = (sequence + 1) % 256
	Strip.Paint(payload, P.CHARACTER, messageId, nextPage, sequence)
	nextPage = nextPage + 1
	lastPaint = GetTime()
	stats.paints = stats.paints + 1
	stats.slowest = math.max(stats.slowest, debugprofilestop() - started)
	-- A message that needs several pages shows them one after another.
	if nextPage < pageCount then schedule() end
end

local function begin(newPayload)
	payload, nextPage, pageCount = newPayload, 0, P.PageCount(newPayload)
	messageId = (messageId + 1) % 256
	paint()
end

local function update()
	scheduled = false
	if not running then return end
	if payload and nextPage < pageCount then return paint() end
	local current = P.EncodeCharacter(ns.ReadState())
	if current ~= payload then
		stats.changes = stats.changes + 1
		if debugging then say("sending %d bytes in %d page(s)", #current, P.PageCount(current)) end
		begin(current)
	end
end

function schedule()
	if scheduled or not running then return end
	scheduled = true
	C_Timer.After(math.max(0, lastPaint + MIN_INTERVAL - GetTime()), update)
end

local function beat()
	if scheduled or GetTime() - lastPaint < MIN_INTERVAL then return end
	-- Reads everything again as well, in case a change came without an event.
	begin(P.EncodeCharacter(ns.ReadState()))
end

local function start()
	if running then return end
	running = true
	Strip.SetShown(true)
	-- Registering an event the client doesn't know is an error; the heartbeat covers for a missing one.
	for _, event in ipairs(EVENTS) do pcall(events.RegisterEvent, events, event) end
	heartbeat = C_Timer.NewTicker(HEARTBEAT, beat)
	schedule()
end

local function stop()
	if not running then return end
	running = false
	for _, event in ipairs(EVENTS) do pcall(events.UnregisterEvent, events, event) end
	heartbeat:Cancel()
	payload, nextPage, pageCount = nil, 0, 0
	Strip.SetShown(false)
end

events:RegisterEvent("PLAYER_LOGIN")
events:SetScript("OnEvent", function(_, event)
	if event ~= "PLAYER_LOGIN" then return schedule() end
	if type(EdgeHUDDB) ~= "table" then EdgeHUDDB = {} end
	if EdgeHUDDB.enabled == nil then EdgeHUDDB.enabled = true end
	if EdgeHUDDB.enabled then start() end
end)

local FIELDS = { "name", "realm", "class", "level", "xp", "xpMax", "rested", "zone", "subzone", "levelCap" }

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
		say("%s. %d paints, %d changes, slowest paint %.2f ms.", running and "On" or "Off", stats.paints, stats.changes, stats.slowest)
		local state = ns.ReadState()
		for _, field in ipairs(FIELDS) do
			local value = state[field]
			print(("   %s: %s"):format(field, value == nil and "unavailable" or tostring(value)))
		end
	end,
	debug = function()
		debugging = not debugging
		say("debug messages %s.", debugging and "on" or "off")
	end,
}

SLASH_EDGEHUD1 = "/edgehud"
SlashCmdList.EDGEHUD = function(input)
	local command = commands[(input or ""):lower():match("^%s*(%S*)")]
	if command then command() else say("/edgehud on | off | status | debug") end
end
