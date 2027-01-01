-- The strip format, shared with the companion's Protocol.cs. See docs/protocol.md.
-- Uses no game API, so the tests run it as it is.
local _, ns = ...

local band, bor, bxor, lshift, rshift = bit.band, bit.bor, bit.bxor, bit.lshift, bit.rshift
local floor, min, max, ceil = math.floor, math.min, math.max, math.ceil

local P = {}
ns.Protocol = P

P.COLUMNS, P.ROWS, P.CELL = 132, 3, 3
P.MARGIN_LEFT = 24
P.CHARACTER, P.STATUS, P.QUEST, P.QUEST_LIST, P.TRAINER, P.PROFESSIONS, P.MATERIALS, P.RECIPES, P.RUN, P.KILLS, P.STEP, P.COOLDOWNS, P.WINDOW = 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13

-- Black, white, red, green, blue, cyan, magenta, yellow. Bit 2 is red, bit 0 is blue.
P.REFERENCES = { 0, 7, 4, 2, 1, 3, 5, 6 }

local VERSION = 1
local CELLS = P.COLUMNS * P.ROWS
local DATA_CELLS = CELLS - #P.REFERENCES
local FRAME_BYTES = floor(DATA_CELLS * 3 / 8)
local HEADER = 7
local MAX_PAYLOAD = FRAME_BYTES - HEADER - 2
local MAX_TEXT, MAX_OBJECTIVE, MAX_LINE = 48, 80, 160
P.MAX_QUESTS, P.MAX_SPELLS = 60, 80

local crcTable = {}
for i = 0, 255 do
	local crc = lshift(i, 8)
	for _ = 1, 8 do
		crc = band(band(crc, 0x8000) ~= 0 and bxor(lshift(crc, 1), 0x1021) or lshift(crc, 1), 0xFFFF)
	end
	crcTable[i] = crc
end

-- CRC-16/CCITT-FALSE over bytes[1..n].
local function crc16(bytes, n)
	local crc = 0xFFFF
	for i = 1, n do
		crc = bxor(band(lshift(crc, 8), 0xFFFF), crcTable[bxor(rshift(crc, 8), bytes[i])])
	end
	return crc
end

local char = string.char

-- Shortens text without splitting a UTF-8 character.
local function cut(value, limit)
	local n = #value
	if n <= limit then return value end
	n = limit
	while n > 0 and band(value:byte(n + 1), 0xC0) == 0x80 do n = n - 1 end
	return value:sub(1, n)
end

-- A field whose value is nil is left out, which the HUD shows as unavailable.
local function text(id, value)
	if value == nil then return "" end
	value = cut(value, MAX_TEXT)
	return char(id, #value) .. value
end

local function whole(value, limit) return max(0, min(limit, floor(value))) end

local function u8(id, value)
	if value == nil then return "" end
	return char(id, 1, whole(value, 255))
end

local function u16bytes(value)
	value = whole(value, 65535)
	return char(floor(value / 256), value % 256)
end

local function u32bytes(value)
	value = whole(value, 4294967295)
	return char(floor(value / 16777216), floor(value / 65536) % 256, floor(value / 256) % 256, value % 256)
end

local function u32(id, value)
	if value == nil then return "" end
	return char(id, 4) .. u32bytes(value)
end

function P.EncodeCharacter(c)
	return text(1, c.name) .. text(2, c.realm) .. text(3, c.class) .. u8(4, c.level) .. u32(5, c.xp)
		.. u32(6, c.xpMax) .. u32(7, c.rested) .. text(8, c.zone) .. text(9, c.subzone) .. u8(10, c.levelCap)
end

function P.EncodeStatus(s)
	return text(1, s.name) .. u32(2, s.money) .. u8(3, s.freeSlots) .. u8(4, s.totalSlots) .. u8(5, s.durability)
		.. u8(6, s.broken) .. u8(7, s.talentPoints) .. u8(8, s.trainerVisited) .. u8(9, s.trainerReady) .. u8(10, s.trainerNext)
end

function P.EncodeQuest(q)
	local parts = { u32(1, q.id), text(2, q.title), u8(3, q.level), u8(4, (q.ready and 1 or 0) + (q.failed and 2 or 0)), u32(6, q.xp) }
	for _, o in ipairs(q.objectives) do
		local value = u16bytes(o.done) .. u16bytes(o.needed) .. char(o.finished and 1 or 0) .. cut(o.text, MAX_OBJECTIVE)
		parts[#parts + 1] = char(5, #value) .. value
	end
	return table.concat(parts)
end

-- The spells the trainer can teach right now. Rank 0 means the trainer didn't name one.
function P.EncodeTrainer(name, spells)
	local parts = { text(1, name) }
	for i = 1, min(#spells, P.MAX_SPELLS) do
		local spell = spells[i]
		local value = char(whole(spell.level, 255), whole(spell.rank, 255)) .. cut(spell.name, MAX_TEXT)
		parts[#parts + 1] = char(2, #value) .. value
	end
	return table.concat(parts)
end

-- professions is nil when they could not be read. The count tells that apart from having none.
function P.EncodeProfessions(name, professions)
	if not professions then return text(1, name) end
	local parts = { text(1, name), u8(2, #professions) }
	for _, p in ipairs(professions) do
		local value = u16bytes(p.id) .. u16bytes(p.skill) .. u16bytes(p.maximum) .. cut(p.name, MAX_TEXT)
		parts[#parts + 1] = char(3, #value) .. value
	end
	return table.concat(parts)
end

-- Like the professions: materials is nil when they could not be read.
function P.EncodeMaterials(name, materials)
	if not materials then return text(1, name) end
	local parts = { text(1, name), u8(2, #materials) }
	for _, m in ipairs(materials) do parts[#parts + 1] = char(3, 8) .. u32bytes(m.id) .. u16bytes(m.bags) .. u16bytes(m.bank) end
	return table.concat(parts)
end

-- known is nil when the recipes could not be read, side when that is unknown.
function P.EncodeRecipes(name, side, known)
	local parts = { text(1, name) }
	if side then parts[#parts + 1] = u8(4, side == "Alliance" and 1 or 2) end
	if known then parts[#parts + 1] = u8(2, #known) end
	for _, id in ipairs(known or {}) do parts[#parts + 1] = char(3, 4) .. u32bytes(id) end
	return table.concat(parts)
end

-- run is nil outside of dungeons. Before the first pull there is no start time.
function P.EncodeRun(name, run)
	if not run then return text(1, name) end
	return text(1, name) .. u32(2, run.id) .. text(3, run.name) .. u32(4, run.map) .. u32(5, run.started) .. u32(6, run.xp) .. u32(7, run.money)
end

-- What died and how many seconds after the first pull: encounters by id, everything else by the sum of its name.
function P.EncodeKills(name, run)
	if not (run and run.started) then return text(1, name) end
	local parts = { text(1, name), u32(2, run.id), u32(5, run.started) }
	for _, kill in ipairs(run.kills) do parts[#parts + 1] = char(8, 6) .. u32bytes(kill[1]) .. u16bytes(kill[2]) end
	for _, kill in ipairs(run.names) do parts[#parts + 1] = char(9, 6) .. u32bytes(kill[1]) .. u16bytes(kill[2]) end
	return table.concat(parts)
end

-- found is nil without a guide addon. Each step is followed by its lines.
function P.EncodeStep(name, found)
	if not found then return text(1, name) end
	local parts = { text(1, name), text(2, found.guide) }
	for _, step in ipairs(found.steps) do
		local value = u16bytes(step.index) .. char(step.meanwhile and 1 or 0) .. cut(step.title or "", MAX_TEXT)
		parts[#parts + 1] = char(3, #value) .. value
		for _, line in ipairs(step.lines) do
			value = char((line.done and 1 or 0) + (line.info and 2 or 0)) .. cut(line.text, MAX_LINE)
			parts[#parts + 1] = char(4, #value) .. value
		end
	end
	return table.concat(parts)
end

-- found is nil when nothing could be read. A craft whose cooldown is hidden goes without a time.
function P.EncodeCooldowns(name, found)
	if not found then return text(1, name) end
	local parts = { text(1, name), text(2, found.home), u32(3, found.hearthstone) }
	for _, craft in ipairs(found.crafts) do
		local value = u32bytes(craft.id) .. u32bytes(craft.ready or 1) .. cut(craft.name, MAX_TEXT)
		parts[#parts + 1] = char(4, #value) .. value
	end
	return table.concat(parts)
end

-- kind is nil when no window the HUD cares about is open.
function P.EncodeWindow(name, kind, profession)
	local code = 0
	if kind == "profession" then code = 1 end
	if kind == "trainer" then code = 2 end
	return text(1, name) .. u8(2, code) .. u32(3, profession)
end

-- quests is nil when the log could not be read, which is not the same as an empty one.
function P.EncodeQuestList(name, quests)
	if not quests then return text(1, name) end
	local ids = {}
	for i, quest in ipairs(quests) do ids[i] = u32bytes(quest.id) end
	return text(1, name) .. char(2, #ids * 4) .. table.concat(ids)
end

function P.PageCount(payload) return max(1, ceil(#payload / MAX_PAYLOAD)) end

local bytes = {}

-- Fills cells[1..CELLS] with the 3-bit colors of one page. Pages count from 0.
function P.EncodePage(cells, payload, messageType, messageId, page, sequence)
	local first = page * MAX_PAYLOAD
	local n = min(MAX_PAYLOAD, #payload - first)
	bytes[1], bytes[2], bytes[3], bytes[4] = VERSION, sequence, messageType, messageId
	bytes[5], bytes[6], bytes[7] = page, P.PageCount(payload), n
	for i = 1, n do bytes[HEADER + i] = payload:byte(first + i) end
	local used = HEADER + n
	local crc = crc16(bytes, used)
	bytes[used + 1], bytes[used + 2] = rshift(crc, 8), band(crc, 0xFF)
	-- One byte past the end, because the last cell is only partly used.
	for i = used + 3, FRAME_BYTES + 1 do bytes[i] = 0 end

	for i = 1, #P.REFERENCES do cells[i] = P.REFERENCES[i] end
	-- Three bytes are exactly eight cells.
	local cell = #P.REFERENCES
	for i = 1, FRAME_BYTES + 1, 3 do
		local group = bor(lshift(bytes[i], 16), lshift(bytes[i + 1] or 0, 8), bytes[i + 2] or 0)
		for shift = 21, 0, -3 do
			cell = cell + 1
			if cell <= CELLS then cells[cell] = band(rshift(group, shift), 7) end
		end
	end
	return cells
end
