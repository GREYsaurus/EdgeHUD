# In-game checklist

Keep the debug view open on another screen: tray icon, **Open debug view**.

## Quests
- [ ] The Quests tab lists every quest in your log, with the right level and progress
- [ ] Collapse a header in the quest log: its quests stay on the HUD
- [ ] Progress in a quest shows within about a second, and so does a finished one ("Ready to turn in")
- [ ] Accept, abandon and turn in a quest: the list follows
- [ ] With more than 6 quests: the arrows change the page

- [ ] The gold part of the XP bar adds up the finished quests' XP. Turn one in: the purple part grows by that much

## RestedXP
- [ ] The Quests tab shows the same step as RestedXP's own window, without stray codes in the text
- [ ] Finish a part, move to the next step or pick another step in RestedXP: it follows within a second or two
- [ ] Without a guide open, or on a character without RestedXP, the quests fill the page

## Dungeons
- [ ] Walk in: the Dungeon tab opens with the right name, bosses and map. Walk out: the tab from before is back
- [ ] The clock starts with the first pull and matches a stopwatch
- [ ] Every boss is crossed out within a second or two of dying. Write down any that isn't, and what `/edgehud status` says
- [ ] XP and gold go up with each kill and look right
- [ ] Your quests for the dungeon are listed and count along
- [ ] `/reload`, and die and run back: the run goes on
- [ ] Scarlet Monastery, Stratholme, Dire Maul and Blackrock Spire: the right wing shows, at the latest after its first boss
- [ ] Reset the dungeon and go back in: a new run

## Supplies and reminders
- [ ] Gold, free bag slots and durability match the game. A quiver or ammo pouch doesn't count
- [ ] Loot, sell and repair: each shows within a second
- [ ] Unspent talent points match the talent window. Spend one: it goes down
- [ ] Class trainer says "Visit once" at first. Open your trainer: it shows the right number of spells
- [ ] Buy a spell: the number goes down. A cooking or weapon trainer doesn't change it
- [ ] Level up to one with new spells: the reminder appears

## Professions
- [ ] The Professions tab lists the ones you know, with the same skill and maximum as the game's window
- [ ] Gain a skill point: the number changes within a few seconds and the amounts left go down
- [ ] Near 75, 150 and 225 the next rank is announced; learning it raises the maximum
- [ ] Reach the skill for a new rank (50, 125 or 200): the right card starts with who teaches it, only for your side
- [ ] Go to a zone with one of those trainers: that one is on top and green. Learn the rank: the list goes away
- [ ] A character without professions says so
- [ ] Each ingredient shows how many you have in the bags and in the bank, also away from the bank
- [ ] Move some to the bank and back: both numbers follow
- [ ] A step whose recipe you know doesn't say where to learn it
- [ ] One you don't know names trainers or vendors of your own side; learn it and that goes away

## Guide
- [ ] The Guide tab shows your class, with the talent and training for your level
- [ ] The next talent is the one the guide has for your next point. Spend a point: it moves on
- [ ] Earlier levels you didn't train show as missed, and go away once you have bought their spells
- [ ] Up to your level the trainer list has nothing you already learned
- [ ] The button under the talents matches how your character gets them, and is remembered
- [ ] Overview's class trainer counts only what the guide says to buy. The debug view lists every spell and
      whether the guide wants it: check that none is judged wrongly
- [ ] Level up: both lists move on. Switch to another class: its guide appears

## Hearthstone, cooldowns and other characters
- [ ] The Characters tab names the inn your hearthstone goes to. Set it to another inn: it follows
- [ ] Use the hearthstone: Overview and Characters count down like its tooltip, also after `/reload` and in combat
- [ ] Use a transmute, Mooncloth or a Salt Shaker: it counts down like the game's own window
- [ ] Switch character: the first one shows under the others with the right level, gold, rested XP and professions
- [ ] Close and start the companion: the others are still there
- [ ] Tap a character twice: it goes away, and comes back once you play it

## Following the game's windows
- [ ] Open a profession: the Professions tab opens on that one
- [ ] Pick another profession without closing the window: the tab follows
- [ ] Close it: back to Overview, or to Dungeon during a run
- [ ] Talk to your class trainer: the Guide tab opens. Leave: back to Overview
- [ ] Talk to the trainer of a profession you know: the Professions tab opens on it. Leave: back to Overview
- [ ] The same with a trainer who has nothing left to teach you
- [ ] Trainers of other professions, weapon masters and professions linked in chat change nothing
- [ ] Tap another tab while the window is open: closing it leaves you there

## Tabs
- [ ] Each tab opens on the first touch, and tapping doesn't stop your character from running
- [ ] Session: gold gained matches what you earned. Reset session needs two taps
- [ ] `/edgehud status` after a while: slowest paint and slowest read stay under a millisecond or so

## First run
- [ ] `/edgehud status` lists the right values and no Lua error appears
- [ ] A thin strip shows in the bottom-left corner
- [ ] The HUD goes from "Waiting for the addon" to live within a few seconds
- [ ] Level, XP, rested XP, zone and subzone match the game
- [ ] Killing a mob updates the XP within half a second

## Performance
- [ ] Stand still somewhere with a steady frame rate. Compare FPS over 30 seconds with the companion running and closed
- [ ] The same with `/edgehud on` and `off`
- [ ] If the companion costs FPS, repeat with `"CaptureMethod": "Screen"`

## Leveling
- [ ] XP per hour appears after a minute and looks right
- [ ] Level up: the session XP grows by what you gained, with no jump and no dip
- [ ] Combat: nothing turns "Unavailable". Note it down if something does
- [ ] Enter a dungeon or battleground: the same

## Continuity
- [ ] `/reload`: at most a short "Not live", then the session carries on
- [ ] Switch character: the new one gets its own session; the first one's is still there when you go back
- [ ] Close WoW: "WoW isn't running". Open it again: it recovers by itself
- [ ] Start the companion while WoW is already running

## Screen
- [ ] HDR off in Windows and WoW
- [ ] HDR on in Windows, off in WoW
- [ ] HDR on in both
- [ ] Night light on
- [ ] UI scale: change it, and turn it off
- [ ] Windowed (Fullscreen), then Windowed: move it, resize it, maximize it
- [ ] Move WoW to each monitor
- [ ] Cover the bottom-left corner with another window: it stays live
- [ ] Minimize WoW: "Not live". Restore it: live again
- [ ] Alt+Z: the strip stays and the HUD stays live
- [ ] Render scale other than 100%
- [ ] No yellow border around the game

## XENEON EDGE
- [ ] The widget connects. If it doesn't, note **Last refused origin** in the debug view
- [ ] Everything fits the slot and is readable at arm's length
- [ ] Tap XP per hour: it reacts on the first touch
- [ ] Tap while running with a movement key held. Does the character keep running? If not, the tap took the focus from WoW
- [ ] Exit the companion: "Companion isn't running". Start it: it reconnects
