# In-game checklist

Keep the debug view open on another screen: tray icon, **Open debug view**.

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
- [ ] Tap XP per hour and Reset session: they react on the first touch
- [ ] Tap while running with a movement key held. Does the character keep running? If not, the tap took the focus from WoW
- [ ] Exit the companion: "Companion isn't running". Start it: it reconnects
