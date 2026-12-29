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
		if method == "SetColorTexture" then return function(self, r, g, b)
			self.color = r * 4 + g * 2 + b
			game.colorChanges = (game.colorChanges or 0) + 1
		end end
		if method == "CreateTexture" then return function(self)
			local texture = widget()
			if not rawget(self, "textures") then self.textures = {} end
			self.textures[#self.textures + 1] = texture
			return texture
		end end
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

function game.fire(event)
	for _, frame in ipairs(game.frames) do
		if frame.events[event] and frame.handler then frame.handler(frame, event) end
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
			elseif t.at > game.now + 1e-9 then game.timers[#game.timers + 1] = t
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
local function get(field) if game.secret[field] then return secretValue end return game.player[field] end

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
