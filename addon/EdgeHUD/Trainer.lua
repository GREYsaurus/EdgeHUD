-- remembers what the class trainer still has to teach. the game only tells while the window is open, so I save it then
local _, ns = ...

local plain, first = ns.Plain, ns.First

local atClassTrainer = false
local atProfessionTrainer = false
local taught -- the profession this trainer teaches, once it is known
local seen -- what this trainer has listed since the window opened

local function isClassTrainer()
	local kind = C_Trainer and plain(first(C_Trainer.GetTrainerType), "number")
	local kinds = Enum and Enum.TrainerType
	return kind ~= nil and kinds ~= nil and kind ~= kinds.Tradeskills and kind ~= kinds.Pet
end

-- Spells this trainer lists as not learned yet, as "name|rank" = level. Nil when that can't be told.
local function read()
	-- With one of these filters off the list would look shorter than it is.
	for _, filter in ipairs({ "available", "unavailable" }) do
		if not plain(first(GetTrainerServiceTypeFilter, filter), "boolean") then return nil end
	end
	local count = plain(first(GetNumTrainerServices), "number")
	if not count then return nil end
	local unlearned, listed = {}, {}
	for i = 1, count do
		local ok, name, kind, _, level, rank = pcall(GetTrainerServiceInfo, i)
		name, kind, level, rank = ok and plain(name, "string"), plain(kind, "string"), plain(level, "number"), plain(rank, "string")
		-- Weapon masters teach without a level and share this window; they are left out this way.
		if name and name ~= "" and level and level > 1 then
			local key = name .. "|" .. (rank or "")
			listed[key] = true
			if kind == "available" or kind == "unavailable" then unlearned[key] = level end
		end
	end
	return unlearned, listed
end

-- Weapon masters have the same kind, but nothing they teach needs a level. An empty list is a trainer with nothing left.
local function looksLikeClassTrainer()
	if not isClassTrainer() then return false end
	local count = plain(first(GetNumTrainerServices), "number") or 0
	for i = 1, count do
		local ok, _, _, _, level = pcall(GetTrainerServiceInfo, i)
		level = ok and plain(level, "number")
		if level and level > 1 then return true end
	end
	return count == 0
end

function ns.AtClassTrainer() return atClassTrainer end

local function isProfessionTrainer()
	local kind = C_Trainer and plain(first(C_Trainer.GetTrainerType), "number")
	local kinds = Enum and Enum.TrainerType
	return kind ~= nil and kinds ~= nil and kind == kinds.Tradeskills
end

-- The game doesn't say which profession a trainer teaches, but what he sells needs skill in it.
local function findTaught()
	local professions = ns.ReadProfessions()
	if not professions then return nil end
	local count = plain(first(GetNumTrainerServices), "number")
	if not count then return nil end
	for i = 1, count do
		local skill = plain(first(GetTrainerServiceSkillReq, i), "string")
		for _, p in ipairs(professions) do
			if skill == p.name then return p.id end
		end
	end
	if count > 0 then return nil end
	-- Nothing listed, so go by the skill bar at the top of the window. Only when a single profession has those numbers.
	local ok, rank, maximum = pcall(GetTrainerTradeskillRankValues)
	rank, maximum = ok and plain(rank, "number"), plain(maximum, "number")
	local match
	for _, p in ipairs(professions) do
		if p.skill == rank and p.maximum == maximum then
			if match then return nil end
			match = p.id
		end
	end
	return match
end

-- The skill line of the profession trainer's profession, or nil. Kept until the window closes, buying changes the list.
function ns.TrainerProfession()
	if atProfessionTrainer and not taught then taught = findTaught() end
	return taught
end

-- Returns true when the saved list changed.
local function update()
	if not isClassTrainer() or type(EdgeHUDCharDB) ~= "table" then return false end
	local unlearned, listed = read()
	if not unlearned or not next(listed) then
		-- The last spell was just bought: everything seen a moment ago is learned.
		if not (unlearned and seen and next(seen)) then return false end
	end
	local saved = EdgeHUDCharDB.trainer
	if not seen then
		-- Another visit to the same kind of trainer: this list is newer than the saved one.
		for key in pairs(listed) do
			if saved and saved[key] then saved = nil end
		end
		seen = {}
	end
	saved = saved or {}
	for key in pairs(seen) do
		if not unlearned[key] then saved[key] = nil end
	end
	for key, level in pairs(unlearned) do saved[key], seen[key] = level, true end
	EdgeHUDCharDB.trainer = saved
	return true
end

-- Returns true when the reminder may have changed.
function ns.OnTrainerEvent(event)
	if event == "TRAINER_CLOSED" then
		seen, atClassTrainer = nil, false
		taught, atProfessionTrainer = nil, false
		return false
	end
	if event == "TRAINER_SHOW" then seen, taught = nil, nil end
	atClassTrainer = looksLikeClassTrainer()
	atProfessionTrainer = isProfessionTrainer()
	return update()
end

-- Has a trainer been seen (1 or 0), how many spells are waiting, and the next level that brings one.
function ns.TrainerStatus(level)
	local saved = type(EdgeHUDCharDB) == "table" and EdgeHUDCharDB.trainer
	if type(saved) ~= "table" then return 0 end
	if not level then return 1 end
	local ready, nextLevel = 0, nil
	for _, needed in pairs(saved) do
		if needed <= level then
			ready = ready + 1
		elseif not nextLevel or needed < nextLevel then
			nextLevel = needed
		end
	end
	return 1, ready, nextLevel
end

-- The spells behind that count, or nil when no trainer has been seen. Sorted, so the same list always looks the same.
function ns.TrainerSpells(level)
	local saved = type(EdgeHUDCharDB) == "table" and EdgeHUDCharDB.trainer
	if type(saved) ~= "table" or not level then return nil end
	local spells = {}
	for key, needed in pairs(saved) do
		if needed <= level then
			local name, rank = key:match("^(.*)|(.*)$")
			spells[#spells + 1] = { key = key, name = name, rank = tonumber(rank:match("Rank (%d+)")) or 0, level = needed }
		end
	end
	table.sort(spells, function(a, b)
		if a.level ~= b.level then return a.level < b.level end
		return a.key < b.key
	end)
	return spells
end
