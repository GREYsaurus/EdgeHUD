-- What the RestedXP guide addon shows as the current step. Only looks at its list of active steps; nothing here
-- calls or changes it. Without RestedXP, or without a guide in it, there is no step.
local _, ns = ...

local plain = ns.Plain

local MAX_LINES = 12

-- Takes out colors, pictures, links and the ids of characters.
local function clean(text)
	text = plain(text, "string")
	if not text then return nil end
	text = text:gsub("|T.-|t", ""):gsub("|A.-|a", ""):gsub("|H.-|h(.-)|h", "%1"):gsub("|cRXP_%u+_", ""):gsub("|c%x%x%x%x%x%x%x%x", "")
		:gsub("|r", ""):gsub("|n", "\n"):gsub("npc:(.-):%d+", "%1"):gsub("::%d+", "")
	text = text:gsub("[ \t]+", " "):gsub(" ?\n ?", "\n"):gsub("\n+", "\n"):match("^%s*(.-)%s*$")
	return text ~= "" and text or nil
end

local function readStep(step, room)
	local lines = {}
	for _, element in ipairs(step.elements or {}) do
		local text = #lines < room and clean(element.text)
		if text then
			lines[#lines + 1] = { text = text, info = element.textOnly and true or false,
				done = not element.textOnly and (element.completed or element.skip) and true or false }
		end
	end
	if #lines == 0 then return nil end
	return { index = plain(step.index, "number") or 0, title = clean(step.title), meanwhile = step.sticky and true or false, lines = lines }
end

-- The guide's name and its steps, or nil. The step you are on comes first, then what goes on besides it.
function ns.ReadGuideStep()
	local active = type(RXPFrame) == "table" and RXPFrame.activeSteps
	if type(active) ~= "table" then return nil end
	local steps, room = {}, MAX_LINES
	for _, besides in ipairs({ false, true }) do
		for _, step in ipairs(active) do
			if not (step.tip or step.hidewindow or step.hidetip) and step.active and (step.sticky and true or false) == besides and room > 0 then
				local found = readStep(step, room)
				if found then
					steps[#steps + 1] = found
					room = room - #found.lines
				end
			end
		end
	end
	if #steps == 0 then return nil end
	return { guide = type(RXPCData) == "table" and clean(RXPCData.currentGuideName) or nil, steps = steps }
end
