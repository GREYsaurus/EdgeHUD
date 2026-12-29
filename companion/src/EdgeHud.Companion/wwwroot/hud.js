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
	const QUESTS_PER_PAGE = 6;
	const OBJECTIVES_SHOWN = 4;
	let paceMode = "recent";
	let questPage = 0;
	let questsShown = "";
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

	function showCharacter(c, rates) {
		const [className, color] = CLASSES[c.class] || [c.class, ""];
		document.documentElement.style.setProperty("--class", color || "#f1f3f8");
		set("name", c.name);
		set("class", className);
		set("level", known(c.level) ? c.level : "?");
		set("zone", c.zone);
		$("subzone").textContent = c.subzone || "";

		const atCap = c.xpMax === 0 || (known(c.level) && c.level === c.levelCap);
		const hasXp = known(c.xp) && c.xpMax > 0 && !atCap;
		const share = hasXp ? Math.min(1, c.xp / c.xpMax) : atCap ? 1 : 0;
		const restedShare = hasXp && known(c.rested) ? Math.min(1, share + c.rested / c.xpMax) : 0;
		$("barXp").style.transform = `scaleX(${share})`;
		$("barRested").style.transform = `scaleX(${restedShare})`;
		$("percent").textContent = hasXp ? `${Math.floor(share * 100)}%` : atCap ? "Level cap reached" : "XP unavailable";
		$("xpAmount").textContent = hasXp ? `${amount(c.xp)} / ${amount(c.xpMax)} XP` : "";
		$("rested").textContent = atCap ? "" : !known(c.rested) ? "Rested XP unavailable" : c.rested > 0 ? `${amount(c.rested)} rested` : "No rested XP";

		if (atCap) set("timeToLevel", "Done");
		else if (!hasXp) set("timeToLevel", null);
		else set("timeToLevel", rates && rates.timeToLevel ? duration(seconds(rates.timeToLevel)) : "–");
		$("toGo").textContent = hasXp ? `${amount(c.xpMax - c.xp)} XP to go` : "";

		const recent = rates && rates.recentPerHour;
		const session = rates && rates.sessionPerHour;
		const [main, other, otherName] = paceMode === "recent" ? [recent, session, "Session"] : [session, recent, "Last 15 min"];
		$("paceLabel").textContent = paceMode === "recent" ? "XP/hour, last 15 min" : "XP/hour, session";
		set("pace", !rates || (!hasXp && !atCap) ? null : known(main) ? amount(main) : "–");
		$("paceOther").textContent = known(other) ? `${otherName}: ${amount(other)}` : rates ? "Needs a minute of play" : "";

		set("sessionXp", rates ? amount(rates.sessionXp) : null);
		$("sessionTime").textContent = rates ? `in ${seconds(rates.sessionTime) < 60 ? "under a minute" : duration(seconds(rates.sessionTime))}` : "";
		set("sessionPace", !rates ? null : known(session) ? amount(session) : "–");
		set("recentPace", !rates ? null : known(recent) ? amount(recent) : "–");
		const earned = rates && rates.sessionMoney;
		$("sessionMoneyLabel").textContent = earned < 0 ? "Gold spent" : "Gold gained";
		set("sessionMoney", known(earned) ? coins(Math.abs(earned)) : null);
	}

	// A null state means the addon hasn't sent it yet, which is not the same as unavailable.
	function showVitals(v) {
		function row(id, text, attention) {
			set(id, v ? text : "–");
			$(id).parentElement.classList.toggle("attention", Boolean(v && attention));
		}
		const s = v || {};
		row("money", known(s.money) ? coins(s.money) : null, false);
		row("bags", known(s.freeSlots) ? known(s.totalSlots) ? `${s.freeSlots} of ${s.totalSlots}` : s.freeSlots : null, s.freeSlots <= 3 && known(s.freeSlots));
		row("durability", s.brokenItems > 0 ? `${s.brokenItems} broken` : known(s.lowestDurability) ? `${s.lowestDurability}%` : null,
			s.brokenItems > 0 || (known(s.lowestDurability) && s.lowestDurability <= 25));
		row("talents", known(s.talentPoints) ? s.talentPoints ? `${s.talentPoints} to spend` : "All spent" : null, s.talentPoints > 0);
		row("trainer", s.trainerVisited === false ? "Visit once" : !known(s.trainerReady) ? null
			: s.trainerReady ? `${s.trainerReady} to learn` : known(s.trainerNextLevel) ? `At level ${s.trainerNextLevel}` : "Up to date", s.trainerReady > 0);
	}

	function element(className, text) {
		const e = document.createElement("div");
		e.className = className;
		e.textContent = text;
		return e;
	}

	function questCard(q) {
		const card = element(`quest${q.failed ? " failed" : q.ready ? " ready" : ""}`, "");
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
			line.style.setProperty("--share", o.finished ? 1 : o.needed ? Math.min(1, o.done / o.needed) : 0);
			card.append(line);
		}
		if (shown.length < objectives.length) card.append(element("quest-state", `${objectives.length - shown.length} more`));
		return card;
	}

	function showQuests(log) {
		const quests = log && log.known ? log.known : [];
		const ready = quests.filter(q => q.ready && !q.failed);
		$("questsReady").textContent = ready.length ? `${ready.length} ready` : "";
		const sorted = [...ready, ...quests.filter(q => q.ready !== true || q.failed)];
		const pages = Math.max(1, Math.ceil(sorted.length / QUESTS_PER_PAGE));
		questPage = Math.min(questPage, pages - 1);

		$("questGrid").hidden = !sorted.length;
		$("questsEmpty").hidden = sorted.length > 0;
		$("questsEmpty").textContent = !log ? "Waiting for the quest log" : !log.known ? "Quest log unavailable"
			: log.total ? "Reading the quest log" : "No quests in your log";
		$("pager").hidden = pages === 1;
		$("pageText").textContent = `${questPage + 1} of ${pages}`;
		$("pageUp").disabled = questPage === 0;
		$("pageDown").disabled = questPage === pages - 1;

		const page = sorted.slice(questPage * QUESTS_PER_PAGE, (questPage + 1) * QUESTS_PER_PAGE);
		const key = JSON.stringify(page);
		if (key === questsShown) return;
		questsShown = key;
		$("questGrid").replaceChildren(...page.map(questCard));
	}

	function render() {
		if (!last) return;
		showStatus(last.status);
		$("simulated").hidden = !last.simulated;
		if (last.character) {
			showCharacter(last.character, last.rates);
			showVitals(last.vitals);
			showQuests(last.quests);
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
			last = JSON.parse(event.data);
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
			$("hud").dataset.tab = tab.dataset.tab;
			for (const other of document.querySelectorAll(".tab")) other.setAttribute("aria-selected", String(other === tab));
			disarmReset();
		});
	for (const [id, step] of [["pageUp", -1], ["pageDown", 1]])
		$(id).addEventListener("click", () => {
			questPage = Math.max(0, questPage + step);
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
