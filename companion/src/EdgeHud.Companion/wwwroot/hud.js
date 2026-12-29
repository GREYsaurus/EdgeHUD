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
	let paceMode = "recent";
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

		set("sessionXp", rates ? `${amount(rates.sessionXp)}` : null);
		$("sessionTime").textContent = rates ? `XP in ${seconds(rates.sessionTime) < 60 ? "under a minute" : duration(seconds(rates.sessionTime))}` : "";
	}

	function render() {
		if (!last) return;
		showStatus(last.status);
		$("simulated").hidden = !last.simulated;
		if (last.character) showCharacter(last.character, last.rates);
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
