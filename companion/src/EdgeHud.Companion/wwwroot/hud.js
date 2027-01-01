"use strict";

(() => {
	// Served by the companion the page knows its address; packaged as a widget it doesn't.
	const WIDGET_KEY = ""; // filled in by tools/build-widget.ps1
	const socketUrl = location.protocol.startsWith("http")
		? `ws://${location.host}/ws`
		: `ws://localhost:48710/ws?key=${WIDGET_KEY}`;
	const SILENCE_MS = 3500;
	const RETRY_MS = 1500;

	const CLASSES = {
		WARRIOR: ["Warrior", "#c69b6d"], PALADIN: ["Paladin", "#f48cba"], HUNTER: ["Hunter", "#aad372"],
		ROGUE: ["Rogue", "#fff468"], PRIEST: ["Priest", "#ffffff"], SHAMAN: ["Shaman", "#2f8cff"],
		MAGE: ["Mage", "#3fc7eb"], WARLOCK: ["Warlock", "#a6a4ff"], DRUID: ["Druid", "#ff7c0a"],
	};
	const NOTICES = {
		connecting: ["Connecting", "Looking for the EdgeHUD companion on this PC."],
		disconnected: ["Companion isn't running", "Start EdgeHUD on this PC and this display reconnects."],
		notRunning: ["WoW isn't running", "This display starts when you open the game."],
		waiting: ["Waiting for the addon", "Log in to a character. If you're in the game, type /edgehud on."],
	};

	const $ = id => document.getElementById(id);
	const number = new Intl.NumberFormat("en-US");
	const OBJECTIVES_SHOWN = 4;
	let paceMode = "recent";
	let questPage = 0;
	let questsShown = "";
	let stepShown = "";
	let guide = null;
	let guideShown = "";
	let notesFrom = 0;
	let notesNext = 0;
	// Some characters get their talents five levels early; the guide has both sets of levels.
	let earlyTalents = true;
	try { earlyTalents = localStorage.getItem("talents") !== "standard"; } catch { /* not remembered */ }
	let professionGuides = {};
	let professionShown = "";
	let professionId = 0;
	try { professionId = Number(localStorage.getItem("profession")); } catch { /* not remembered */ }
	const maps = {}; // the pictures by wing, as data addresses
	const CHARACTERS_SHOWN = 6;
	const RANK_PLACES = 4;
	const SECONDARY = [185, 129, 356]; // cooking, first aid and fishing
	let characterPage = 0;
	let charactersShown = "";
	let armedCharacter = null; // tapped once, a second tap forgets it
	let armedTimer = 0;
	let runInstance = null; // of the dungeon the view was opened for
	let tabBefore = "overview";
	let windowShown = null; // the game window the HUD followed last
	let windowTab = null; // and the tab it opened for it
	let wingChosen = null; // by touch, until the game gives another one away
	let wingHere = null;
	let runShown = "";
	let runClock = null;
	let last = null;
	let socket = null;
	let silenceTimer = 0;
	let resetTimer = 0;

	function set(id, text) {
		const element = $(id);
		const missing = text === null || text === undefined;
		element.textContent = missing ? "Unavailable" : text;
		element.classList.toggle("unavailable", missing);
		if (element.classList.contains("figure")) element.classList.toggle("small", element.textContent.length > 8);
	}

	function clock(total) {
		const [h, m, s] = [Math.floor(total / 3600), Math.floor(total / 60) % 60, String(total % 60).padStart(2, "0")];
		return h ? `${h}:${String(m).padStart(2, "0")}:${s}` : `${m}:${s}`;
	}

	const known = value => value !== null && value !== undefined;
	const amount = value => number.format(Math.round(value));

	// Copper to "4g 82s"; the smallest coins only show while there is nothing bigger.
	function coins(copper) {
		const [gold, silver] = [Math.floor(copper / 10000), Math.floor(copper / 100) % 100];
		if (gold >= 1000) return `${amount(gold)}g`;
		if (gold) return `${gold}g ${silver}s`;
		return silver ? `${silver}s ${copper % 100}c` : `${copper}c`;
	}

	function duration(seconds) {
		const minutes = Math.max(1, Math.round(seconds / 60));
		if (minutes < 60) return `${minutes}m`;
		const hours = Math.floor(minutes / 60);
		return hours < 100 ? `${hours}h ${String(minutes % 60).padStart(2, "0")}m` : "100h+";
	}

	// How long until a moment in seconds since 1970, or null when it is there already.
	function until(ready) {
		const left = ready - Date.now() / 1000;
		if (left <= 0) return null;
		return left < 48 * 3600 ? duration(left) : `${Math.floor(left / 86400)}d ${Math.floor(left / 3600) % 24}h`;
	}
	const readyText = ready => (known(ready) ? until(ready) || "Ready" : null);

	// .NET writes a time span as [days.]hh:mm:ss[.fraction].
	function seconds(span) {
		const [, days, h, m, s] = /^(?:(\d+)\.)?(\d+):(\d+):(\d+)/.exec(span);
		return Number(days || 0) * 86400 + Number(h) * 3600 + Number(m) * 60 + Number(s);
	}

	function ago(age) {
		if (age < 60) return `${Math.round(age)} seconds ago`;
		const minutes = Math.round(age / 60);
		return minutes === 1 ? "1 minute ago" : `${number.format(minutes)} minutes ago`;
	}

	function showStatus(status) {
		document.body.dataset.status = status;
		const notice = NOTICES[status];
		if (notice) [$("noticeTitle").textContent, $("noticeText").textContent] = notice;
	}

	function showCharacter(c, rates, questXp) {
		const [className, color] = CLASSES[c.class] || [c.class, ""];
		document.documentElement.style.setProperty("--class", color || "#f1f3f8");
		set("name", c.name);
		set("class", className);
		set("level", known(c.level) ? c.level : "?");
		set("zone", c.zone);
		$("subzone").textContent = c.subzone || "";

		const atCap = c.xpMax === 0 || (known(c.level) && c.level === c.levelCap);
		const hasXp = known(c.xp) && c.xpMax > 0 && !atCap;
		let share = 0;
		if (hasXp) share = Math.min(1, c.xp / c.xpMax);
		else if (atCap) share = 1;
		// Where the bar would be after turning in every finished quest. Rested XP then starts from there.
		const afterQuests = hasXp && questXp > 0 ? (c.xp + questXp) / c.xpMax : share;
		const restedShare = hasXp && known(c.rested) ? Math.min(1, afterQuests + c.rested / c.xpMax) : 0;
		$("barQuests").style.transform = `scaleX(${Math.min(1, afterQuests)})`;
		$("questXp").textContent = afterQuests > share ? `+${amount(questXp)} from quests (${Math.floor(afterQuests * 100)}%)` : "";
		$("barXp").style.transform = `scaleX(${share})`;
		$("barRested").style.transform = `scaleX(${restedShare})`;
		let percentText = "XP unavailable";
		if (hasXp) percentText = `${Math.floor(share * 100)}%`;
		else if (atCap) percentText = "Level cap reached";
		$("percent").textContent = percentText;
		$("xpAmount").textContent = hasXp ? `${amount(c.xp)} / ${amount(c.xpMax)} XP` : "";
		let restedText = "No rested XP";
		if (atCap) restedText = "";
		else if (!known(c.rested)) restedText = "Rested XP unavailable";
		else if (c.rested > 0) restedText = `${amount(c.rested)} rested`;
		$("rested").textContent = restedText;

		if (atCap) set("timeToLevel", "Done");
		else if (!hasXp) set("timeToLevel", null);
		else set("timeToLevel", rates && rates.timeToLevel ? duration(seconds(rates.timeToLevel)) : "–");
		$("toGo").textContent = hasXp ? `${amount(c.xpMax - c.xp)} XP to go` : "";

		const recent = rates && rates.recentPerHour;
		const session = rates && rates.sessionPerHour;
		const [main, other, otherName] = paceMode === "recent" ? [recent, session, "Session"] : [session, recent, "Last 15 min"];
		$("paceLabel").textContent = paceMode === "recent" ? "XP/hour, last 15 min" : "XP/hour, session";
		if (!rates || (!hasXp && !atCap)) set("pace", null);
		else set("pace", known(main) ? amount(main) : "–");
		let otherText = "";
		if (known(other)) otherText = `${otherName}: ${amount(other)}`;
		else if (rates) otherText = "Needs a minute of play";
		$("paceOther").textContent = otherText;

		set("sessionXp", rates ? amount(rates.sessionXp) : null);
		$("sessionTime").textContent = rates ? `in ${seconds(rates.sessionTime) < 60 ? "under a minute" : duration(seconds(rates.sessionTime))}` : "";
		if (rates) {
			set("sessionPace", known(session) ? amount(session) : "–");
			set("recentPace", known(recent) ? amount(recent) : "–");
		} else {
			set("sessionPace", null);
			set("recentPace", null);
		}
		const earned = rates && rates.sessionMoney;
		$("sessionMoneyLabel").textContent = earned < 0 ? "Gold spent" : "Gold gained";
		set("sessionMoney", known(earned) ? coins(Math.abs(earned)) : null);
	}

	// A null state means the addon hasn't sent it yet, which is not the same as unavailable.
	function trainerText(s, advice) {
		if (s.trainerVisited === false) return "Visit once";
		if (!known(s.trainerReady)) return null;
		// With a guide only the spells it says to buy count. Their names can arrive a moment later.
		let ready = s.trainerReady;
		if (advice && ready) ready = advice.spells ? advice.spells.length : null;
		if (ready === null) return "–";
		if (ready) return `${ready} to learn`;
		const next = advice ? advice.nextLevel : s.trainerNextLevel;
		return known(next) ? `At level ${next}` : "Up to date";
	}

	function showVitals(v, advice, cooldowns) {
		function row(id, text, attention) {
			set(id, v ? text : "–");
			$(id).parentElement.classList.toggle("attention", Boolean(v && attention));
		}
		const s = v || {};
		row("money", known(s.money) ? coins(s.money) : null, false);
		let bags = null;
		if (known(s.freeSlots)) bags = known(s.totalSlots) ? `${s.freeSlots} of ${s.totalSlots}` : s.freeSlots;
		row("bags", bags, s.freeSlots <= 3 && known(s.freeSlots));
		let durability = null;
		if (s.brokenItems > 0) durability = `${s.brokenItems} broken`;
		else if (known(s.lowestDurability)) durability = `${s.lowestDurability}%`;
		row("durability", durability, s.brokenItems > 0 || (known(s.lowestDurability) && s.lowestDurability <= 25));
		let talents = null;
		if (known(s.talentPoints)) talents = s.talentPoints ? `${s.talentPoints} to spend` : "All spent";
		row("talents", talents, s.talentPoints > 0);
		const trainer = trainerText(s, advice);
		row("trainer", trainer, /to learn$/.test(trainer));
		set("hearthstone", cooldowns ? readyText(cooldowns.hearthstone) : "–");
	}

	function element(className, text) {
		const e = document.createElement("div");
		e.className = className;
		e.textContent = text;
		return e;
	}

	function questCard(q) {
		let state = "";
		if (q.failed) state = " failed";
		else if (q.ready) state = " ready";
		const card = element(`quest${state}`, "");
		card.append(element("quest-title", `${known(q.level) ? `[${q.level}] ` : ""}${known(q.title) ? q.title : "Unavailable"}`));
		if (q.failed) card.append(element("quest-state", "Failed"));
		else if (q.ready) card.append(element("quest-state", "Ready to turn in"));
		else if (!q.objectives.length) card.append(element("quest-state", "Nothing to count"));
		// Unfinished ones first, so the ones that matter are never behind "more".
		const objectives = [...q.objectives].sort((a, b) => a.finished - b.finished);
		const room = OBJECTIVES_SHOWN - (q.failed || q.ready ? 1 : 0);
		const shown = objectives.length > room ? objectives.slice(0, room - 1) : objectives;
		for (const o of shown) {
			const line = element(`objective${o.finished ? " finished" : ""}`, o.text);
			let share = 0;
			if (o.finished) share = 1;
			else if (o.needed) share = Math.min(1, o.done / o.needed);
			line.style.setProperty("--share", share);
			card.append(line);
		}
		if (shown.length < objectives.length) card.append(element("quest-state", `${objectives.length - shown.length} more`));
		return card;
	}

	// What RestedXP shows in the game. Without it the quests have the page to themselves.
	function showGuideStep(step) {
		const steps = step ? step.steps : [];
		$("guideStep").hidden = !steps.length;
		document.querySelector(".quests").classList.toggle("with-step", steps.length > 0);
		if (!steps.length || $("hud").dataset.tab !== "quests") return; // sizes can only be measured while it is on screen
		const key = JSON.stringify([step, innerWidth, innerHeight]);
		if (key === stepShown) return;
		stepShown = key;
		const main = steps.find(s => !s.meanwhile);
		$("guideStepLabel").textContent = ["RestedXP", step.guide, main && !main.title && `step ${main.index}`].filter(Boolean).join(", ");
		const list = $("stepLines");
		const rows = [];
		for (const s of steps) {
			if (s.meanwhile) rows.push(element("step-heading", s.title || "Meanwhile"));
			else if (s.title) rows.push(element("step-heading", s.title));
			for (const l of s.lines) {
				let className = "step-line";
				if (l.info) className += " info";
				else if (l.done) className += " done";
				if (s.meanwhile) className += " besides";
				rows.push(element(className, l.text));
			}
		}
		list.replaceChildren(...rows);
		fit(list);
		if (list.scrollHeight <= list.clientHeight) return;
		const more = element("step-heading", "More in the game");
		list.append(more);
		while (list.scrollHeight > list.clientHeight && list.childElementCount > 2) more.previousSibling.remove();
	}

	function showQuests(log) {
		const quests = log && log.known ? log.known : [];
		const ready = quests.filter(q => q.ready && !q.failed);
		$("questsReady").textContent = ready.length ? `${ready.length} ready` : "";
		const sorted = [...ready, ...quests.filter(q => q.ready !== true || q.failed)];
		const perPage = $("guideStep").hidden ? 6 : 4;
		const pages = Math.max(1, Math.ceil(sorted.length / perPage));
		questPage = Math.min(questPage, pages - 1);

		$("questGrid").hidden = !sorted.length;
		$("questsEmpty").hidden = sorted.length > 0;
		let emptyText = "No quests in your log";
		if (!log) emptyText = "Waiting for the quest log";
		else if (!log.known) emptyText = "Quest log unavailable";
		else if (log.total) emptyText = "Reading the quest log";
		$("questsEmpty").textContent = emptyText;
		$("pager").hidden = pages === 1;
		$("pageText").textContent = `${questPage + 1} of ${pages}`;
		$("pageUp").disabled = questPage === 0;
		$("pageDown").disabled = questPage === pages - 1;

		const page = sorted.slice(questPage * perPage, (questPage + 1) * perPage);
		const key = JSON.stringify(page);
		if (key === questsShown) return;
		questsShown = key;
		$("questGrid").replaceChildren(...page.map(questCard));
	}

	function entry(now, when, title, ...details) {
		const e = element(`entry${now ? " now" : ""}`, "");
		if (when) e.append(element("entry-when", when));
		if (title) e.append(element("entry-title", title));
		for (const [className, text] of details) if (text) e.append(element(className, text));
		return e;
	}

	// Adds as many entries as fit, at least one, and returns how many that was.
	function fillList(id, entries) {
		const list = $(id);
		list.replaceChildren();
		for (const [i, e] of entries.entries()) {
			list.append(e);
			if (i > 0 && list.scrollHeight > list.clientHeight) {
				e.remove();
				return i;
			}
		}
		return entries.length;
	}

	// Only the next point. There is one point per level, so the unspent ones tell how far along the guide you are.
	function talentEntry(level, unspent) {
		const [from, to] = earlyTalents ? ["from", "to"] : ["laterFrom", "laterTo"];
		const next = level + 1 - (unspent || 0);
		const open = (guide.talents || []).filter(t => t[to] >= next);
		open.sort((a, b) => a[from] - b[from]);
		const talent = open[0];
		if (!talent) return entry(true, "", "All talents are placed");
		const at = Math.max(next, talent[from]);
		const rank = /^(\d+)\/(\d+)$/.exec(talent.rank || "");
		let when = "Now";
		if (at > level) when = `At level ${at}`;
		else if (unspent > 1) when = `Now, ${unspent} points to spend`;
		return entry(true, when, talent.name,
			["entry-rank", rank && `Point ${rank[1] - (talent[to] - at)} of ${rank[2]}`]);
	}

	// Some spells have their rank in the name already.
	const spellName = s => (s.rank > 1 && !/ [IVX]+$/.test(s.name) ? `${s.name} ${s.rank}` : s.name);

	// What the guide says to buy up to your level and you don't have, as [level, spells] with the latest first. Before
	// the first visit nobody knows what you have, so that is everything. Null while it isn't known yet.
	function unlearnedTraining(rows, visited, spells) {
		if (visited === false) {
			const all = rows.filter(r => r.buy).reverse();
			return all.map(r => [r.level, r.buy]);
		}
		if (!visited || !spells) return null;
		const byLevel = new Map();
		for (const s of spells) byLevel.set(s.level, [...(byLevel.get(s.level) || []), spellName(s)]);
		const levels = [...byLevel].sort((a, b) => b[0] - a[0]);
		return levels.map(([level, names]) => [level, names.join(", ")]);
	}

	function showTraining(level, visited, spells) {
		const rows = guide.training || [];
		const reached = rows.filter(r => r.level <= level);
		const latest = reached.length ? reached[reached.length - 1].level : 0;
		const unlearned = latest ? unlearnedTraining(reached, visited, spells) : null;
		const ready = (unlearned || []).map(([at, buy]) => {
			const e = entry(at >= latest, `Level ${at}, ${at >= latest ? "latest" : "missed"}`, buy);
			e.classList.toggle("missed", at < latest);
			return e;
		});
		if (unlearned && !ready.length) ready.push(entry(true, `Up to level ${level}`, "You have it all"));
		const all = [...ready, ...rows.slice(reached.length).map(r => entry(false, `Level ${r.level}`, r.buy || "Nothing you need",
			["entry-skip", r.skip && `Can wait or skip: ${r.skip}`]))];
		const fitted = fillList("guideTraining", all.length ? all : [entry(true, "", "Nothing listed")]);
		let hidden = ready.length - fitted;
		if (hidden <= 0) return;
		const list = $("guideTraining");
		const more = element("entry", "");
		list.append(more);
		for (;;) {
			more.textContent = `${hidden} more missed ${hidden === 1 ? "level" : "levels"}`;
			if (list.scrollHeight <= list.clientHeight || list.childElementCount <= 2) return;
			more.previousSibling.remove();
			hidden++;
		}
	}

	function showGuide(c, vitals, advice) {
		if ($("hud").dataset.tab !== "guide") return; // sizes can only be measured while it is on screen
		const usable = guide && known(c.level);
		const { talentPoints, trainerVisited } = vitals || {};
		const spells = advice && advice.spells;
		const key = JSON.stringify([c.class, Boolean(guide), c.level, talentPoints, trainerVisited, spells, earlyTalents, notesFrom, innerWidth, innerHeight]);
		if (key === guideShown) return;
		guideShown = key;
		for (const card of document.querySelectorAll(".guide .card")) card.hidden = !usable;
		$("guideEmpty").hidden = Boolean(usable);
		$("guideEmpty").textContent = guide ? "Your level is unavailable" : "There is no guide for this class in guides.json";
		if (!usable) return;

		$("talentMode").textContent = earlyTalents ? "Five levels early" : "Standard levels";
		fillList("guideTalents", [talentEntry(c.level, talentPoints)]);
		showTraining(c.level, trainerVisited, spells);
		const notes = guide.notes || [];
		const fitted = fillList("guideNotes", notes.slice(notesFrom).map(n => entry(false, "", n.topic, ["entry-text", n.text])));
		notesNext = notesFrom + fitted < notes.length ? notesFrom + fitted : 0;
		$("moreNotes").hidden = notesFrom === 0 && notesNext === 0;
		$("moreNotes").textContent = notesNext ? "More notes" : "Back to the first";
	}

	// The rank to learn next, and whether it can or must be learned now.
	function nextRank(guide, p, level) {
		const rank = (guide.ranks || []).findLast(r => r.cap <= p.maximum);
		if (!rank || p.maximum >= rank.cap + 75) return null;
		const stuck = p.skill >= p.maximum;
		const reached = known(rank.skill) ? p.skill >= rank.skill : p.skill >= rank.cap - 10;
		const tooLow = known(rank.level) && known(level) && level < rank.level;
		let text = `Next rank: ${rank.name}, before ${rank.cap}`;
		if (stuck) text = `Learn ${rank.name} to get past ${p.maximum}`;
		else if (reached) text = `Learn ${rank.name} before ${rank.cap}`;
		return {
			name: rank.name,
			attention: stuck || (reached && !tooLow),
			text,
			how: rank.how === "Trainer" ? "From a trainer" : rank.how,
			tooLow: tooLow && `Needs character level ${rank.level}`,
			places: (stuck || reached) && !tooLow ? rank.learnFrom || [] : [],
		};
	}

	// Who teaches the next rank, the ones in this zone first. Null until it can be learned.
	function rankEntry(rank, p, side, zone) {
		if (!rank || !rank.places.length) return null;
		const mine = rank.places.filter(place => !side || !place.side || place.side === side);
		const here = mine.filter(place => place.zone === zone);
		const elsewhere = mine.filter(place => place.zone !== zone);
		const sorted = [...here, ...elsewhere];
		const rows = [];
		for (const place of sorted.slice(0, RANK_PLACES)) {
			const where = [place.zone, place.at].filter(Boolean).join(" ");
			const row = element(`rank-place${here.includes(place) ? " here" : ""}`, [place.name, where, !side && place.side].filter(Boolean).join(", "));
			rows.push(row);
		}
		if (!rows.length) return null;
		if (sorted.length > RANK_PLACES) rows.push(element("rank-more", `and ${sorted.length - RANK_PLACES} more`));
		const e = entry(true, "You can learn this now", `${rank.name} ${p.name}`, ["entry-text", rank.how]);
		e.append(...rows);
		return e;
	}

	const needed = (material, share) => Math.ceil(material.count * share - 1e-6);

	// Null while the addon hasn't counted or the guide names no item id.
	function owned(material, materials) {
		if (!materials || !materials.known || !known(material.id)) return null;
		return materials.known.find(i => i.id === material.id) || { bags: 0, bank: 0 };
	}

	function materialRow(material, share, materials) {
		const need = needed(material, share);
		const row = element("material", `${amount(need)} ${material.name}`);
		const have = owned(material, materials);
		if (!have) return row;
		const short = need - have.bags - have.bank;
		const places = [have.bags && `${amount(have.bags)} in bags`, have.bank && `${amount(have.bank)} in bank`].filter(Boolean);
		if (short > 0) places.push(places.length ? `${amount(short)} short` : "None yet");
		row.append(element(`material-have${short > 0 ? "" : " enough"}`, places.join(", ")));
		return row;
	}

	function materialText(material, materials) {
		const have = owned(material, materials);
		const total = have ? have.bags + have.bank : 0;
		const text = `${amount(material.count)} ${material.name}`;
		if (!total) return text;
		if (!have.bank) return `${text} (have ${amount(total)})`;
		const inBank = have.bank === total ? "all" : amount(have.bank);
		return `${text} (have ${amount(total)}, ${inBank} in bank)`;
	}

	// Null when the addon couldn't tell or the guide names no recipe id.
	const hasRecipe = (step, recipes) => recipes && recipes.known && known(step.recipe) ? recipes.known.includes(step.recipe) : null;

	function learnText(step, recipes, most) {
		const side = recipes && recipes.side;
		const all = step.learnFrom || [];
		let mine;
		if (side) mine = all.filter(p => !p.side || p.side === side);
		else mine = all.filter((p, i) => all.findIndex(q => q.side === p.side) === i); // no side known: one of each will do
		const places = [];
		for (const p of mine.slice(0, most)) {
			const where = [p.zone, !side && p.side].filter(Boolean).join(", ");
			places.push(where ? `${p.name} (${where})` : p.name);
		}
		const from = places.length > 1 ? `${places.slice(0, -1).join(", ")} or ${places.at(-1)}` : places[0];
		if (step.source === "Trainer") return `Learn it from ${from || "a trainer"}`;
		return from ? `${step.source}, sold by ${from}` : step.source;
	}
	const stepRange = s => `Skill ${s.from}–${s.to}`;

	function professionButton(p, level) {
		const button = document.createElement("button");
		const guide = professionGuides[p.id];
		const rank = guide && nextRank(guide, p, level);
		button.type = "button";
		button.className = `button profession${rank && rank.attention ? " attention" : ""}`;
		button.setAttribute("aria-pressed", String(p.id === professionId));
		button.append(p.name, element("profession-skill", `${p.skill} of ${p.maximum}${rank && rank.attention ? ", new rank" : ""}`));
		button.addEventListener("click", () => {
			professionId = p.id;
			try { localStorage.setItem("profession", p.id); } catch { /* not remembered */ }
			render();
		});
		return button;
	}

	function professionNow(guide, p, level, materials, recipes) {
		const parts = [element("label", `${p.name} ${p.skill}`)];
		const step = guide && (guide.steps || []).find(s => s.from <= p.skill && p.skill < s.to);
		if (!guide) return [...parts, element("step-note", "There is no guide for this one in professions.json")];
		if (!step) return [...parts, element("step-name", "Finished")];
		parts.push(element(`step-name${step.name.length > 28 ? " long" : ""}`, step.name));
		// The guide's numbers are for the whole step; only the part that is left counts.
		const crafts = step.crafts && Math.ceil(step.crafts * (step.to - p.skill) / (step.to - step.from));
		if (crafts) parts.push(element("", `About ${amount(crafts)} more to reach ${step.to}`));
		else parts.push(element("", `Until ${step.to}`));
		if (step.materials && step.materials.length) {
			const list = element(`step-materials${step.materials.length < 3 ? " single" : ""}`, "");
			list.append(...step.materials.map(m => materialRow(m, crafts ? crafts / step.crafts : 1, materials)));
			parts.push(list);
		}
		if (step.where) parts.push(element("step-source", `Where: ${step.where}`));
		const has = hasRecipe(step, recipes);
		if (step.source && !has) {
			if (has === false) parts.push(element("step-missing", "You don't have this recipe yet"));
			parts.push(element("step-source", learnText(step, recipes, 3)));
		}
		if (step.note) parts.push(element("step-note", step.note));
		const rank = nextRank(guide, p, level);
		if (rank) {
			const more = rank.tooLow || (!rank.places.length && rank.how); // the list on the right says how
			parts.push(element(`rank${rank.attention ? " attention" : ""}`, [rank.text, more].filter(Boolean).join(". ")));
		}
		return parts;
	}

	function showProfessions(professions, level, zone, materials, recipes) {
		if ($("hud").dataset.tab !== "professions") return; // sizes can only be measured while it is on screen
		const list = (professions && professions.known) || [];
		if (list.length && !list.some(p => p.id === professionId)) professionId = list[0].id;
		const key = JSON.stringify([professions, materials, recipes, level, zone, professionId, innerWidth, innerHeight]);
		if (key === professionShown) return;
		professionShown = key;
		for (const id of ["professionList", "professionNow", "professionNext"]) $(id).hidden = !list.length;
		$("professionsEmpty").hidden = list.length > 0;
		let emptyText = "No professions learned yet";
		if (!professions) emptyText = "Waiting for your professions";
		else if (!professions.known) emptyText = "Professions unavailable";
		$("professionsEmpty").textContent = emptyText;
		if (!list.length) return;

		const p = list.find(x => x.id === professionId);
		const guide = professionGuides[p.id];
		$("professionList").replaceChildren(...list.map(x => professionButton(x, level)));
		const now = $("professionNow");
		now.replaceChildren(...professionNow(guide, p, level, materials, recipes));
		now.classList.remove("tight", "tighter");
		for (const size of ["tight", "tighter"]) if (now.scrollHeight > now.clientHeight) now.classList.add(size);
		const later = ((guide && guide.steps) || []).filter(s => s.from > p.skill);
		$("professionNext").hidden = !guide;
		const entries = [];
		const learnRank = guide && rankEntry(nextRank(guide, p, level), p, recipes && recipes.side, zone);
		if (learnRank) entries.push(learnRank);
		for (const s of later) {
			let text = s.where;
			if (s.materials && s.materials.length) text = s.materials.map(m => materialText(m, materials)).join(", ");
			const learn = hasRecipe(s, recipes) === false ? learnText(s, recipes, 1) : "";
			entries.push(entry(false, stepRange(s), s.name, ["entry-text", text], ["entry-learn", learn]));
		}
		if (!entries.length) entries.push(entry(false, "", "Nothing after this"));
		fillList("professionSteps", entries);
	}

	function craftRow(craft) {
		const row = element("craft", "");
		const text = readyText(craft.ready);
		row.append(element("craft-name", craft.name), element(`craft-ready${text === "Ready" ? " ready" : ""}`, text || "Unavailable"));
		return row;
	}

	function lastPlayed(at) {
		const hours = Math.floor((Date.now() / 1000 - at) / 3600);
		if (hours < 1) return "Played within the hour";
		if (hours < 48) return `Played ${hours === 1 ? "an hour" : `${hours} hours`} ago`;
		return `Played ${amount(Math.floor(hours / 24))} days ago`;
	}

	// What the card says, in the order it says it.
	function characterLines(c) {
		const atCap = c.xpMax === 0 || (known(c.level) && c.level === c.levelCap);
		let rested = null;
		if (!atCap && known(c.rested) && c.xpMax) {
			rested = c.rested ? `${Math.round(c.rested / c.xpMax * 100)}% rested` : "Not rested";
		}
		const skills = [...(c.professions || [])].sort((a, b) => SECONDARY.includes(a.id) - SECONDARY.includes(b.id));
		const readyNow = [];
		const waiting = [];
		for (const x of c.crafts || []) {
			if (!known(x.ready)) continue;
			const wait = until(x.ready);
			if (wait) waiting.push(`${x.name} in ${wait}`);
			else readyNow.push(x.name);
		}
		const lines = [
			["character-name", `${c.name}${known(c.level) ? ` ${c.level}` : ""}`],
			["character-main", [known(c.money) && coins(c.money), rested].filter(Boolean).join(", ")],
			["character-skills", skills.map(p => `${p.name} ${p.skill}`).join(", ")],
			["character-crafts", readyNow.length > 0 && `Ready: ${readyNow.join(", ")}`],
			["character-waits", waiting.join(", ")],
			["character-seen", armedCharacter === c.key ? "Tap again to remove" : lastPlayed(c.lastSeen)],
		];
		return lines.filter(([, text]) => text);
	}

	function disarmCharacter() {
		clearTimeout(armedTimer);
		armedCharacter = null;
	}

	function characterCard(c, lines) {
		const card = document.createElement("button");
		card.type = "button";
		card.className = `character${armedCharacter === c.key ? " armed" : ""}`;
		const [, color] = CLASSES[c.class] || [];
		if (color) card.style.setProperty("--class", color);
		card.append(...lines.map(([className, text]) => element(className, text)));
		card.addEventListener("click", () => {
			const again = armedCharacter === c.key;
			disarmCharacter();
			if (again) {
				if (socket && socket.readyState === WebSocket.OPEN) socket.send(`forget:${c.key}`);
			} else {
				armedCharacter = c.key;
				armedTimer = setTimeout(() => { disarmCharacter(); render(); }, 3000);
			}
			render();
		});
		return card;
	}

	function showCharacters(cooldowns, characters) {
		if ($("hud").dataset.tab !== "characters") return;
		const { home, hearthstone } = cooldowns || {};
		set("home", cooldowns ? home : "–");
		const ready = cooldowns ? readyText(hearthstone) : "";
		let homeText = ready;
		if (ready === null) homeText = "Cooldown unavailable";
		else if (ready && ready !== "Ready") homeText = `Ready in ${ready}`;
		$("homeReady").textContent = homeText;
		$("homeReady").classList.toggle("ready", ready === "Ready");
		const crafts = (cooldowns && cooldowns.crafts) || [];
		if (crafts.length) $("crafts").replaceChildren(...crafts.map(craftRow));
		else $("crafts").replaceChildren(element("note", cooldowns ? "None on this character" : "–"));
		fit($("characterNow"));

		const pages = Math.max(1, Math.ceil(characters.length / CHARACTERS_SHOWN));
		characterPage = Math.min(characterPage, pages - 1);
		$("characterGrid").hidden = !characters.length;
		$("charactersEmpty").hidden = characters.length > 0;
		$("characterPager").hidden = pages === 1;
		$("charactersPage").textContent = `${characterPage + 1} of ${pages}`;
		$("charactersUp").disabled = characterPage === 0;
		$("charactersDown").disabled = characterPage === pages - 1;
		const page = characters.slice(characterPage * CHARACTERS_SHOWN, (characterPage + 1) * CHARACTERS_SHOWN).map(c => [c, characterLines(c)]);
		// Only when a text changes, so a touch never lands on a card that is just being replaced.
		const key = JSON.stringify([page.map(([c, lines]) => [c.key, lines]), armedCharacter]);
		if (key === charactersShown) return;
		charactersShown = key;
		$("characterGrid").replaceChildren(...page.map(([c, lines]) => characterCard(c, lines)));
	}

	function openTab(name) {
		$("hud").dataset.tab = name;
		for (const tab of document.querySelectorAll(".tab")) tab.setAttribute("aria-selected", String(tab.dataset.tab === name));
		disarmReset();
		disarmCharacter();
		guideShown = professionShown = runShown = stepShown = "";
	}

	// Opens the dungeon view on the way in and goes back on the way out. In between touch decides.
	function followDungeon(run) {
		const now = run ? run.instance : null;
		if (now === runInstance) return;
		const tab = $("hud").dataset.tab;
		runInstance = now;
		wingChosen = wingHere = null;
		$("dungeonTab").hidden = !run;
		$("tabs").classList.toggle("crowded", Boolean(run));
		if (run) {
			if (tab !== "dungeon") tabBefore = tab;
			openTab("dungeon");
		} else if (tab === "dungeon") openTab(tabBefore);
	}

	// Opens the tab that goes with a window in the game and goes back when it closes, unless another tab was tapped since.
	function followWindow(open, professions, run) {
		let tab = null;
		let profession = 0;
		if (open && open.kind === "trainer") tab = "guide";
		if (open && open.kind === "profession") {
			const known = (professions && professions.known) || [];
			if (known.some(p => p.id === open.profession)) {
				tab = "professions";
				profession = open.profession;
			}
		}
		const now = tab && `${tab} ${profession}`;
		if (now === windowShown) return;
		windowShown = now;
		if (tab) {
			if (profession) professionId = profession;
			windowTab = tab;
			openTab(tab);
			return;
		}
		if ($("hud").dataset.tab === windowTab) openTab(run ? "dungeon" : "overview");
		windowTab = null;
	}

	function tickRun() {
		if (!runClock) return;
		const { started, finishedAfter } = runClock;
		$("runTimeLabel").textContent = known(finishedAfter) ? "Finished in" : "Since first pull";
		let time = "–";
		if (known(finishedAfter)) time = clock(finishedAfter);
		else if (known(started)) time = clock(Math.max(0, Math.floor(Date.now() / 1000) - started));
		set("runTime", time);
	}

	// Shrinks the text in steps until everything fits.
	function fit(list) {
		const full = () => list.scrollHeight > list.clientHeight || list.scrollWidth > list.clientWidth;
		list.classList.remove("tight", "tighter");
		for (const size of ["tight", "tighter"]) if (full()) list.classList.add(size);
	}

	function bossRow(boss, number) {
		const row = document.createElement("li");
		row.className = `boss${known(boss.killedAfter) ? " dead" : ""}`;
		const name = element("boss-name", boss.name);
		if (boss.rare) name.append(element("boss-rare", "rare"));
		row.append(element("boss-number", number), name, element("boss-time", known(boss.killedAfter) ? clock(boss.killedAfter) : ""));
		return row;
	}

	function pin(className, text, spot) {
		const e = element(`pin ${className}`, text);
		e.style.left = `${spot.x * 100}%`;
		e.style.top = `${spot.y * 100}%`;
		return e;
	}

	function showDungeon(run, log) {
		if (!run || $("hud").dataset.tab !== "dungeon") return;
		if (run.here !== wingHere) {
			wingHere = run.here;
			wingChosen = null;
		}
		const wing = run.wings.find(w => w.key === (wingChosen || run.here)) || run.wings[0];
		const quests = log && log.known ? log.known.filter(q => wing && wing.quests.includes(q.id)) : [];
		runClock = { started: run.started, finishedAfter: wing ? wing.finishedAfter : null };
		tickRun();
		const key = JSON.stringify([run, wing && wing.key, quests, !log || log.total, Boolean(wing && maps[wing.key]), innerWidth, innerHeight]);
		if (key === runShown) return;
		runShown = key;

		$("runName").textContent = (wing ? wing.name : run.name) || "Dungeon name unavailable";
		$("runName").disabled = run.wings.length < 2;
		if (run.wings.length > 1) $("runName").append(element("run-hint", wingChosen || run.here ? "Tap for another wing" : "Tap if it is another wing"));
		set("runXp", known(run.xp) ? amount(run.xp) : null);
		set("runMoney", known(run.money) ? coins(run.money) : null);

		const bosses = wing ? wing.bosses : [];
		$("bossesLabel").textContent = wing ? `Bosses, ${bosses.filter(b => known(b.killedAfter)).length} of ${bosses.length}` : "No boss list for this dungeon";
		$("bossList").replaceChildren(...bosses.map((b, i) => bossRow(b, i + 1)));
		document.querySelector(".dungeon").classList.toggle("many", bosses.length > 18);
		fit($("bossList"));

		// What is still to do comes first.
		quests.sort((a, b) => a.ready - b.ready);
		let questsText = "Quests are on the Quests tab";
		if (quests.length) questsText = `Quests, ${quests.filter(q => q.ready && !q.failed).length} of ${quests.length} done`;
		else if (!log) questsText = "Waiting for the quest log";
		else if (!log.known) questsText = "Quest log unavailable";
		else if (wing) questsText = "No quests for this dungeon in your log";
		$("runQuestsLabel").textContent = questsText;
		const list = $("runQuests");
		list.replaceChildren(...quests.map(questCard));
		fit(list);
		for (let hidden = 1; list.scrollHeight > list.clientHeight && list.childElementCount > 2; hidden++) {
			if (hidden > 1) list.lastChild.remove();
			list.lastChild.remove();
			list.append(element("quest-state", `${hidden} more on the Quests tab`));
		}

		const map = wing && wing.map && maps[wing.key];
		$("runMap").hidden = !map;
		if (!map) return;
		$("mapPicture").src = map;
		const box = $("map");
		const room = getComputedStyle($("runMap"));
		const [w, h] = [$("runMap").clientWidth - 2 * parseFloat(room.paddingLeft), $("runMap").clientHeight - 2 * parseFloat(room.paddingTop)];
		const scale = Math.min(w / wing.map.width, h / wing.map.height);
		box.style.width = `${wing.map.width * scale}px`;
		box.style.height = `${wing.map.height * scale}px`;
		// The ones still alive go last, so they are on top.
		const dead = [];
		const alive = [];
		bosses.forEach((b, i) => {
			if (!known(b.x)) return;
			if (known(b.killedAfter)) dead.push(pin("dead", i + 1, b));
			else alive.push(pin("", i + 1, b));
		});
		const pins = [...dead, ...alive];
		if (wing.entrance) pins.unshift(pin("entrance", "In", wing.entrance));
		$("mapPins").replaceChildren(...pins);
	}

	function render() {
		if (!last) return;
		showStatus(last.status);
		$("simulated").hidden = !last.simulated;
		if (last.character) {
			// These two first, because the rest only draws what is on screen.
			followDungeon(last.dungeon);
			followWindow(last.window, last.professions, last.dungeon);
			showCharacter(last.character, last.rates, last.quests && last.quests.readyXp);
			showVitals(last.vitals, last.advice, last.cooldowns);
			showGuideStep(last.step);
			showQuests(last.quests);
			showGuide(last.character, last.vitals, last.advice);
			showDungeon(last.dungeon, last.quests);
			showProfessions(last.professions, last.character.level, last.character.zone, last.materials, last.recipes);
			showCharacters(last.cooldowns, last.characters || []);
		}
		if (last.status === "stale") $("banner").textContent = `Not live. Last update ${ago(last.ageSeconds)}`;
	}

	function connect() {
		const mine = new WebSocket(socketUrl);
		socket = mine;
		const lost = () => {
			if (socket !== mine) return;
			socket = null;
			last = null;
			clearTimeout(silenceTimer);
			mine.close();
			showStatus("disconnected");
			setTimeout(connect, RETRY_MS);
		};
		const heard = () => {
			clearTimeout(silenceTimer);
			silenceTimer = setTimeout(lost, SILENCE_MS);
		};
		heard();
		mine.onmessage = event => {
			if (socket !== mine) return;
			heard();
			const message = JSON.parse(event.data);
			if ("guideClass" in message) {
				guide = message.guide;
				guideShown = "";
				notesFrom = 0;
				return;
			}
			if ("professionGuides" in message) {
				professionGuides = message.professionGuides;
				professionShown = "";
				return;
			}
			if ("mapOf" in message) {
				maps[message.mapOf] = message.picture;
				runShown = "";
				return;
			}
			last = message;
			render();
		};
		mine.onclose = lost;
	}

	$("paceCard").addEventListener("click", () => {
		paceMode = paceMode === "recent" ? "session" : "recent";
		render();
	});

	for (const tab of document.querySelectorAll(".tab"))
		tab.addEventListener("click", () => {
			openTab(tab.dataset.tab);
			render();
		});
	$("runName").addEventListener("click", () => {
		const wings = last && last.dungeon ? last.dungeon.wings : [];
		if (wings.length < 2) return;
		const now = wings.findIndex(w => w.key === (wingChosen || last.dungeon.here));
		wingChosen = wings[(Math.max(0, now) + 1) % wings.length].key;
		render();
	});
	setInterval(tickRun, 1000);
	$("talentMode").addEventListener("click", () => {
		earlyTalents = !earlyTalents;
		try { localStorage.setItem("talents", earlyTalents ? "early" : "standard"); } catch { /* not remembered */ }
		render();
	});
	$("moreNotes").addEventListener("click", () => {
		notesFrom = notesNext;
		render();
	});
	for (const [id, step] of [["pageUp", -1], ["pageDown", 1]])
		$(id).addEventListener("click", () => {
			questPage = Math.max(0, questPage + step);
			render();
		});

	for (const [id, step] of [["charactersUp", -1], ["charactersDown", 1]])
		$(id).addEventListener("click", () => {
			characterPage = Math.max(0, characterPage + step);
			render();
		});

	function disarmReset() {
		clearTimeout(resetTimer);
		$("reset").classList.remove("armed");
		$("reset").textContent = "Reset session";
	}
	$("reset").addEventListener("click", () => {
		if (!$("reset").classList.contains("armed")) {
			$("reset").classList.add("armed");
			$("reset").textContent = "Tap again to reset";
			resetTimer = setTimeout(disarmReset, 3000);
			return;
		}
		disarmReset();
		if (socket && socket.readyState === WebSocket.OPEN) socket.send("resetSession");
	});

	document.addEventListener("contextmenu", event => event.preventDefault());
	showStatus("connecting");
	connect();
})();
