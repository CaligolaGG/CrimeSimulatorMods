# Changelog

## 1.1.21
- Fixed: the "(owned:N)" count for mod items lying on the floor (grappling hook, chloroform, distracting device) counted the item they're built on (e.g. axes) instead of the mod item. Mod items on the floor also no longer get that item's request colour.

## 1.1.20
- New: **Take big items from teammates**. Look at a teammate carrying something big (a piano, a scooter...) and hold E to take it from them (damage kept). Both players need the mod.
- Bikes and scooters: **passenger seat**. Tap E on a bike or scooter someone is riding to sit behind them; only the rider steers. E to get off. Both players need the mod.

## 1.1.19
- Ridable bikes and scooters: new settings for the reverse top speed and reverse acceleration, separately for bikes and scooters (default 1.8 m/s and 1.5 m/s², as before).

## 1.1.18
- The mountain bike and the electric scooter can be bought in the computer Store once you have the first agility skill (delivered by drone like any other order). Option "Sold in the store" under Ridable bikes and scooters.

## 1.1.17
- Riding: fixed the scooter swinging around by itself. Your feet "stood" on the scooter's own collision box, which tilted the scooter, which moved the box again; the ridden vehicle's collisions are now off while you ride it.

## 1.1.16
- Riding: fixed the scooter sometimes being mounted backwards (its front was guessed differently on each ride), which sent you off in an unexpected direction. Fast turns are now limited by grip, so steering stays smooth at the higher speeds, and scooters slow down by themselves when you let go instead of rolling on.

## 1.1.15
- Bikes: top speed +5% (default 9.45 m/s). Scooters: top speed +25% (default 9.4 m/s) and their own, much quicker acceleration (default 10 m/s², new "Scooter acceleration" setting).
- Riding into someone on a scooter (from 2.5 m/s) kills them and costs the scooter 25% durability; at 100% it breaks.

## 1.1.14
- Riding in co-op: other players with the mod now see the bike or scooter under you, turning and leaning with you, with you raised onto the saddle/deck, and see it where you left it when you get off. Players who join while you ride see it too.

## 1.1.13
- Riding: the mountain bike no longer rides sideways, and the bike sits on the ground (its size is now measured from its collision shape and the ground under it).
- Owned count: the "(owned:N)" next to the item in your hands now updates by itself and matches the count shown when the item is on the floor (it could count a just-picked-up item twice and never update).

## 1.1.12
- Riding reworked: third-person chase camera (mouse to look around, it swings back behind you), you ride the real bike (other players see it move under you), bicycle-style steering with a smooth handlebar and wider turns at speed, leaning into turns, following slopes, momentum (strong start, coasting, slopes speed you up or slow you down), Space to hop. You stand on scooters and crouch on bikes. Fixed the big black shape blocking the view.

## 1.1.11
- New: **Ridable bikes and scooters**. Tap E on a mountain bike or electric scooter to ride it: W to go, S to brake and then reverse, A/D to steer (the mouse still looks around freely), E to get off (the bike is left standing next to you). Holding E still picks it up like before. Top speeds, acceleration and steering in Items & abilities.

## 1.1.10
- Distracting device: the beep is half as loud.

## 1.1.9
- New item: **Distracting device**, sold in the computer Store (needs the advanced electronics skill to buy and use). Left click to stick it on a floor or wall; you keep its remote. Left click with the remote: it beeps, and up to 3 nearby people (within 15 m) walk over to check it out without getting suspicious or calling the police. They smash it and go back to their routine; a smashed device is lost. Pick it up again to get it back. Settings in Items & abilities.
- Cheat menu: **Spawn leaflet** list with every skill leaflet in the game and a Spawn button for each (drops it in front of you). The cheat page now scrolls.

## 1.1.8
- Internal: the grappling hook now uses the same custom store item system as the chloroform (one shared implementation of the Store entry, drone delivery, inventory and ground model). No change in game; hooks you already own, dropped or saved keep working.

## 1.1.7
- Fixed: delivered or dropped grappling hooks and chloroform showed the axe model (the item they are built on) as soon as they hit the ground.

## 1.1.6
- Cheat menu: **Immortal** toggle. You take no damage and can't die (sleep gas and taser included), and going too far from the map no longer triggers the warning voice line and the kill. Applies to each player who turns it on in their own game (host or guest); off at every game start.

## 1.1.5
- New item: **Chloroform**, sold in the computer Store. Use it from behind an NPC: they're held for 3 s (can't act, police call interrupted), then knocked out for 3/4 of the stun gun's time. Limited uses per bottle (default 3), bottles per session (default 3). Settings in Items & abilities.
- Player animation while using it: the bottle and cloth are pressed forward in first person; other players see the arms-busy animation.

## 1.1.4
- Grappling hook durability: each use wears the hook, which breaks after "Uses per hook" uses (default 10, 0 = never). Uses the game's tool wear (hotbar fill, tool-wear skills, repair bench).

## 1.1.3
- Grappling hook: fixed the hook being huge (it inherited the scale of the item prefab it is built on) and mirror-black.
- Grappling hook: limit of hooks you can buy per game session ("Hooks per session", default 3, 0 = unlimited).
- Grappling hook tuning values moved to `GrapplingHookSettings.cs`.

## 1.1.2
- Cheat menu: a page in the Custom Mods window to add credits, quota money and XP.

## 1.1.1
- Fixed: the grappling hook didn't appear in the Store (no store item was accepted as its base; the choice is now less strict and logs every store item if none fits).
- Store search: a search box above the computer's Store page filters the items by name.

## 1.1.0
- New item: **Grappling hook**, sold in the computer Store (drone delivery). Shoot it at a wall or roof, climb up/down the rope, swing with WASD, switch to other items (e.g. the glass knife) while hanging, jump or middle click to let go. Other players with the mod see your rope.
- Custom Mods window: features are grouped in sections; new **Items & abilities** section with the hook's settings (price, range, climb speed, swing speed).

## 1.0.2
- Extra item slots: new feature with an "Extra slots" field in the Custom Mods window (0 = no change, up to 10 more; total capped at 20).
- Drop off boxes: "Unlock cost" field to change the price of unlocking a drop off box (empty/0 = game default ₡250).
- Custom Mods window: number fields.

## 1.0.1
- Fixed: in co-op, guests could get "Error when accessing Pickupable.currentDamage" (breaking the game) when picking up or moving items. Items that aren't spawned on the network yet are now skipped, and an unexpected error inside the mod can no longer break the game's interaction code.

## 1.0.0
- "Custom Mods" button in the pause menu to enable/disable features.
- Request item highlight: items from the computer's Item requests get a red outline (still needed) or a yellow one (request already fulfilled).
- Owned count: pickup prompts show how many undamaged copies of that item you already own, e.g. `[E] Pick up: Cheap toaster (owned:1)`. Damaged copies don't count (`MaxDamage` setting).
- Skill leaflet highlight: red outline on skill leaflets whose skill you already learned (leaflets ignore the request colors).
- Drop off boxes in every mode: the drop off boxes (normally an endless-mode / victory reward) appear on job maps in standard mode too. Host-side, on by default.
- Custom Mods window: "Count damaged up to" slider (0-100 %: 0 = only undamaged copies count, 100 = every copy counts) under Request item highlight.
- Owned count: always includes the item you're looking at (minimum 1); damage is compared in whole % so tiny drop scuffs don't exclude a copy.
- Owned count also shown next to the name of the item in your hands (bar above the hotbar).
- "Count damaged up to" defaults to 100 % (every copy counts).
