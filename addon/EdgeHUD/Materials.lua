-- Counts crafting materials in the bags and in the bank.
local _, ns = ...

-- Item ids of what profession guides ask for. The HUD can't ask the addon anything, so the addon has to
-- know what to count.
local ITEMS = {
	730, 765, 783, 785, 1206, 1210, 1529, 2318, 2319, 2320, 2321, 2324, 2325, 2447, 2449, 2450,
	2589, 2592, 2605, 2692, 2835, 2836, 2838, 2840, 2841, 2842, 2880, 2934, 2996, 2997, 3182, 3356,
	3358, 3371, 3372, 3389, 3466, 3470, 3478, 3486, 3575, 3713, 3820, 3821, 3859, 3860, 3864, 4233,
	4234, 4235, 4236, 4246, 4289, 4291, 4304, 4305, 4306, 4338, 4339, 4340, 4357, 4359, 4364, 4371,
	4375, 4377, 4382, 4470, 4603, 4625, 5500, 6037, 6217, 6260, 6261, 6289, 6291, 6308, 6338, 7067,
	7068, 7069, 7070, 7076, 7082, 7910, 7912, 7966, 7971, 8170, 8343, 8365, 8831, 8836, 8838, 8839,
	8925, 9262, 10505, 10560, 10561, 10938, 10940, 10998, 11082, 11083, 11128, 11135, 11137, 11144, 11176, 12359,
	12360, 12365, 12644, 12799, 12803, 13466, 13893, 13926, 14047, 14048, 14227, 14341, 14343, 14344, 15407, 15408,
	16203, 16204, 16206, 247786, 249726,
}

local function count(fn, id, bank)
	-- bank, charges, reagent bank, account bank
	local ok, value = pcall(fn, id, bank, false, bank, bank)
	return ok and ns.Plain(value, "number") or nil
end

-- Only what you have, or nil when it can't be read.
function ns.ReadMaterials()
	local fn = C_Item and C_Item.GetItemCount
	if type(fn) ~= "function" then return nil end
	local found = {}
	for _, id in ipairs(ITEMS) do
		local bags, all = count(fn, id, false), count(fn, id, true)
		if not bags or not all then return nil end
		if all > 0 or bags > 0 then found[#found + 1] = { id = id, bags = bags, bank = math.max(0, all - bags) } end
	end
	return found
end
