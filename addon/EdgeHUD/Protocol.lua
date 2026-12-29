-- The strip format, shared with the companion's Protocol.cs. See docs/protocol.md.
-- Uses no game API, so the tests run it as it is.
local _, ns = ...

local band, bor, bxor, lshift, rshift = bit.band, bit.bor, bit.bxor, bit.lshift, bit.rshift
local floor, min, max, ceil = math.floor, math.min, math.max, math.ceil

local P = {}
ns.Protocol = P

P.COLUMNS, P.ROWS, P.CELL = 132, 3, 3
P.MARGIN_LEFT = 24
P.CHARACTER = 1

-- Black, white, red, green, blue, cyan, magenta, yellow. Bit 2 is red, bit 0 is blue.
P.REFERENCES = { 0, 7, 4, 2, 1, 3, 5, 6 }

local VERSION = 1
local CELLS = P.COLUMNS * P.ROWS
local DATA_CELLS = CELLS - #P.REFERENCES
local FRAME_BYTES = floor(DATA_CELLS * 3 / 8)
local HEADER = 7
local MAX_PAYLOAD = FRAME_BYTES - HEADER - 2
local MAX_TEXT = 48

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

-- A field whose value is nil is left out, which the HUD shows as unavailable.
local function text(id, value)
	if value == nil then return "" end
	local n = #value
	if n > MAX_TEXT then
		n = MAX_TEXT
		while n > 0 and band(value:byte(n + 1), 0xC0) == 0x80 do n = n - 1 end
	end
	return char(id, n) .. value:sub(1, n)
end

local function whole(value, limit) return max(0, min(limit, floor(value))) end

local function u8(id, value)
	if value == nil then return "" end
	return char(id, 1, whole(value, 255))
end

local function u32(id, value)
	if value == nil then return "" end
	value = whole(value, 4294967295)
	return char(id, 4, floor(value / 16777216), floor(value / 65536) % 256, floor(value / 256) % 256, value % 256)
end

function P.EncodeCharacter(c)
	return text(1, c.name) .. text(2, c.realm) .. text(3, c.class) .. u8(4, c.level) .. u32(5, c.xp)
		.. u32(6, c.xpMax) .. u32(7, c.rested) .. text(8, c.zone) .. text(9, c.subzone) .. u8(10, c.levelCap)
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
