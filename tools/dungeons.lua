-- Prints the dungeon data of an installed OneForAll as JSON, for build-dungeons.py. Only reads it.
-- luajit tools/dungeons.lua <folder of the OneForAll addon>
local root = arg[1]
local FLT = { DUNGEON_REGISTRY = {}, L = setmetatable({}, { __index = function(_, text) return text end }) }
local registry = FLT.DUNGEON_REGISTRY

for line in io.lines(root .. "/OneForAll.toc") do
	local file = line:gsub("\r", ""):gsub("\\", "/")
	if file:match("^Data/Dungeon") then
		local chunk = assert(loadfile(root .. "/" .. file))
		local ok, problem = pcall(chunk, "OneForAll", FLT)
		if not ok then io.stderr:write(file, ": ", tostring(problem), "\n") end
	end
end

-- The ids sit in a local table of a file that also needs the game, so they are read as text.
local ids = {}
for line in io.lines(root .. "/DungeonData.lua") do
	local name, key = line:match('^%s*%["(.-)"%]%s*=%s*{key="(%w+)"')
	if name then
		local maps = {}
		for id in (line:match("uiMaps={([%d,%s]*)}") or ""):gmatch("%d+") do maps[#maps + 1] = tonumber(id) end
		ids[name] = { key = key, instance = tonumber(line:match("instanceID=(%d+)")), maps = maps }
	end
end

local function json(value)
	local kind = type(value)
	if kind == "string" then
		return '"' .. value:gsub('[%c"\\]', function(c) return ("\\u%04x"):format(c:byte()) end) .. '"'
	elseif kind ~= "table" then
		return tostring(value)
	end
	local out = {}
	if #value > 0 or next(value) == nil then
		for i, v in ipairs(value) do out[i] = json(v) end
		return "[" .. table.concat(out, ",") .. "]"
	end
	for k, v in pairs(value) do out[#out + 1] = json(tostring(k)) .. ":" .. json(v) end
	return "{" .. table.concat(out, ",") .. "}"
end

local dungeons = {}
for name, d in pairs(registry) do
	local id = ids[name]
	if id and id.instance then
		local bosses, quests = {}, {}
		for i, b in ipairs(d.bosses or {}) do
			local encounters = {}
			for encounter, e in pairs(FLT.DUNGEON_ENCOUNTERS) do
				local mine = e[2] == b.name
				for _, other in ipairs(e.also or {}) do mine = mine or other == b.name end
				if e[1] == id.key and mine then encounters[#encounters + 1] = encounter end
			end
			table.sort(encounters)
			bosses[i] = { name = b.name, rare = b.rare or b.optional or false, side = b.factionOnly, encounters = encounters }
		end
		for _, q in ipairs(d.quests or {}) do quests[#quests + 1] = q.id end
		dungeons[id.key] = { name = name, instance = id.instance, maps = id.maps, bosses = bosses, quests = quests, map = (FLT.DUNGEON_MAPS or {})[name] }
	end
end
print(json({ dungeons = dungeons, maps = FLT.DUNGEON_MAP_DATA }))
