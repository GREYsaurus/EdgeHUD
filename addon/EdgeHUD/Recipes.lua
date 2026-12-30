-- Which of the recipes in profession guides you know.
local _, ns = ...

-- Spell ids of the recipes. As with the materials, the addon has to know what to look for.
local RECIPES = {
	2152, 2167, 2331, 2334, 2385, 2397, 2402, 2660, 2661, 2666, 2668, 2672, 2674, 2881, 2963, 2964,
	3171, 3173, 3275, 3276, 3277, 3278, 3320, 3452, 3501, 3506, 3756, 3763, 3766, 3770, 3778, 3816,
	3818, 3839, 3848, 3865, 3871, 3918, 3922, 3923, 3929, 3931, 3938, 3942, 3953, 3955, 3973, 3978,
	6690, 7135, 7151, 7156, 7183, 7223, 7421, 7426, 7430, 7457, 7751, 7753, 7755, 7795, 7928, 7929,
	8760, 8764, 8768, 8770, 8776, 9928, 9931, 9959, 9961, 9968, 9985, 10001, 10013, 10487, 10548, 10840,
	10841, 11448, 11449, 11459, 11460, 12048, 12053, 12061, 12585, 12589, 12590, 12591, 12599, 12619, 13419, 13501,
	13536, 13628, 13661, 13702, 13746, 13815, 13836, 13858, 14293, 14807, 16640, 16969, 17553, 18238, 18246, 18401,
	18402, 18409, 18423, 18629, 18630, 19048, 19049, 19058, 19088, 19666, 19669, 19788, 19791, 19795, 20015, 20017,
	20051, 20916, 23662, 25127, 1231583, 1245250, 1252365, 1257487, 1297120, 1297121, 1297122,
}

-- The ones you know, or nil when that can't be read.
function ns.ReadRecipes()
	local isKnown = C_SpellBook and C_SpellBook.IsSpellKnown
	if type(isKnown) ~= "function" then return nil end
	local found = {}
	for _, id in ipairs(RECIPES) do
		local ok, value = pcall(isKnown, id)
		value = ok and ns.Plain(value, "boolean")
		if not ok or value == nil then return nil end
		if value then found[#found + 1] = id end
	end
	return found
end

-- "Alliance" or "Horde": the two have different trainers. Nil when unknown or not chosen yet.
function ns.ReadSide()
	local ok, side = pcall(UnitFactionGroup, "player")
	side = ok and ns.Plain(side, "string")
	return (side == "Alliance" or side == "Horde") and side or nil
end
