# CaliMods

Quality-of-life features for **Crime Simulator**. Every feature can be turned on or off in game: open the pause menu (ESC) and click **Custom Mods**.

## Features

### Request item highlight

The computer's **Item requests** page lists items you can collect for extra rewards. With this feature on:

- **Red outline**: you're looking at an item an open item request still needs.
- **Yellow outline**: the item is in an item request that's already fulfilled. Either you claimed the request, or you already own enough copies for it.
- Other items keep the normal green outline.
- **Owned count**: every pickup prompt shows how many copies of that item you already own:
  `[E] Pick up: Cheap toaster (owned:1)`
  The same count shows next to the name of the item in your hands, in the bar above the hotbar.

"Owned" means copies in your inventory, in your hands and inside your truck. In your hideout it also counts every copy lying around. The item you're looking at always counts, so the number is at least 1. Other copies count only if they're within the damage limit (see below), rounded to a whole percent, so tiny scuffs from dropping an item don't matter.

You can turn the outline and the owned count on or off separately. In `BepInEx/config/com.crimesimmods.calimods.cfg` you can change the colors (`NeededColor`, `FulfilledColor`) and how much damage a copy can have and still count (`MaxDamage`, in %, default 100). The same limit is the **Count damaged up to** slider in the Custom Mods window: 0% counts only undamaged copies, 100% counts every copy however damaged.

### Skill leaflet highlight

- **Red outline** on a skill leaflet whose skill you've already learned, so you know reading it is useless. Leaflets for skills you don't have yet keep the normal green outline.
- Leaflets ignore the item request colors above. The owned count still shows on their pickup prompt.
- When this feature is off, leaflets are treated like any other item.

The color can be changed in the config (`LearnedColor`).

### Drop off boxes in every mode

Drop off boxes on job maps are normally a reward you pick after a victory, and endless mode unlocks them. With this feature on, they're also there in standard mode. Like in endless mode, you still unlock each box for ₡250 the first time, then loot you put in is sent to your truck.

It takes effect when a map loads. If you switch it on during a job, the boxes appear from the next map.

**Unlock cost:** set how many credits unlocking a box costs. Leave it empty or 0 for the game's price (₡250). In co-op, whoever unlocks the box pays the price set in their own game.

### Extra item slots

Adds hotbar slots on top of the game's own (5 + skills + furniture). Set the number in the **Extra slots** field: 0 means no change, the most you can add is 10, and the hotbar tops out at 20 slots. Slots past 10 are selected with the mouse wheel.

New slots appear right away. Lowering the number takes effect after you reload the save, so items already in those slots aren't lost.

### Take big items from teammates

Look at a teammate who is carrying something big with both hands (a piano, a scooter, a TV...) and **hold E**: it moves from their hands to yours, with its damage kept. Nothing is dropped, so nothing can get lost on the way.

### Store search

While the computer's **Store** page is open, a search box appears at the top of the screen. Type part of an item's name to show only the matching items; clear it (or press **X**) to see everything again. While you type, A/D don't switch screens and Escape only leaves the search box.

## Items & abilities

### Grappling hook

A new item in the computer **Store**, delivered by drone like everything else. Made for reaching the upper floors of houses and getting in through the windows.

| Action | With the hook in hand |
|---|---|
| **Left click** | Shoot the hook at the wall or roof you're looking at. Once it holds, keep left click held to climb up the rope. |
| **Right click** (hold) | Climb down the rope. |
| **Middle click** | Let go. |
| **Jump** | Let go with a jump up and forward, to hop over a window sill. |
| **WASD** | Swing around while hanging. |

While you hang you can switch to any other item and use it, for example the glass knife on a window. Switch back to the hook to climb again. Middle click and jump work with any item in hand.

**Durability:** every time the hook holds, it wears a little; after the set number of uses (default 10) it breaks. The wear shows on its hotbar icon like other tools, counts when you let go (it never breaks while you're hanging), is reduced by the skills that reduce tool wear, and the repair bench repairs it.

The hook can't hold on moving objects. You fall normally after letting go, so mind the height.

In the Custom Mods window, under **Items & abilities**, you can set the **price**, how many **hooks per session** you can buy (default 3; empty or 0 = unlimited), the **uses per hook** (durability, default 10; empty or 0 = never breaks), the **range** (how far it can be shot), the **climb speed** and the **swing speed**. The limit counts your own purchases since you started or joined the current game.

### Chloroform

A bottle and a cloth, sold in the computer **Store**. Sneak up **behind** someone, look at them and **left click** (a "Use chloroform" prompt shows when you're in position):

- for **3 seconds** you hold them: they can't move, see, shout or act, and a **police call in progress is cut off**;
- then they pass out for **3/4 of the stun gun's knock-out time** (about 55 s). They don't know who did it, so they won't come after you when they wake up.

You're frozen while holding them. Each bottle has **3 uses**, then it's empty (it breaks like a worn-out tool; the hotbar icon fills up as it wears).

In the Custom Mods window, under **Items & abilities**, you can set the **price**, **bottles per session**, **uses per bottle**, the **hold time** and the **knock-out time** (% of the stun gun's).

### Distracting device

A round beeper sold in the computer **Store**. You need the **advanced electronics** skill to buy it and use it (the store shows the skill instead of the price until you have it).

- **Left click** while aiming at a floor or wall nearby: the device sticks there, and you keep its **remote** in the same hotbar slot.
- **Left click with the remote**: the device beeps for a few seconds. Nearby people (up to 3 within 15 m by default) **walk over to check it out**. They don't get suspicious, show no alert meter and don't call the police (if they see or hear you on the way, they react as usual).
- When they reach it, they **smash it** and go back to what they were doing. A smashed device is lost, and its remote disappears.
- You can **pick the device up** again to get it back. Dropping the remote throws it away, but the device stays where it is.

In the Custom Mods window, under **Items & abilities**, you can set the **price**, **devices per session**, **hearing range**, **people who come to look** and **beep time**.

### Ridable bikes and scooters

**Tap E** on a bike or scooter to get on (holding E still picks it up like before). The camera switches to **third person**.

- **W**: pedal / accelerate (quick start, then it tapers off near top speed). **S**: brake, then reverse slowly once stopped. Let go and you coast.
- **A / D**: steer. The handlebar turns smoothly and turns get wider the faster you go; you lean into the turns.
- **Space**: hop. **Mouse**: look around (the camera swings back behind you after a moment). **E**: get off (the bike is left standing beside you).
- Slopes speed you up or slow you down; walls stop you.

Other players see the bike move with you. You stand on scooters and crouch on bikes.

**Passenger:** tap E on a bike or scooter a teammate is riding to sit behind them (a "Ride as passenger" prompt shows). Only the rider steers; you can look around with the mouse. E gets you off. It also ends when the rider gets off.

**Buy them in the store:** once you have the first **agility** skill, the mountain bike and the electric scooter are sold in the computer **Store** (before that, the store shows the skill you need). They're delivered by drone like any other order. You can turn this off with **Sold in the store**.

**Scooters are deadly:** ride into someone on a scooter (faster than a jog) and they die. Each hit costs the scooter **25% durability**; at 100% it breaks and is gone.

In the Custom Mods window, under **Items & abilities**, you can set the **bike top speed** (default 9.45 m/s, running is about 6), **scooter top speed** (9.4 m/s), **bike acceleration**, **scooter acceleration** (much quicker: electric), the **reverse speed** and **reverse acceleration** of each, and **steering**.

## Cheat menu

The **Cheat menu** button at the bottom of the Custom Mods window opens a page with:

- **Immortal** (on/off): you take no damage and can't die (sleep gas and the taser included), and going too far from the map no longer triggers the warning voice line and the kill. It applies to whoever turns it on: every player with the mod can switch it on for themselves, host or guest (the host doesn't need it on). It's off every time you start the game.

Then type an amount and press **Add**:

- **Add credits**: the shared credits you spend in the computer.
- **Add quota money**: money toward the current quota.
- **Add XP**: experience. Like XP from jobs, every player in the session gets it.

**Spawn leaflet**: click it to open the list of every skill leaflet in the game (with "learned" next to the skills you already have). **Spawn** drops that leaflet in front of you.

## Multiplayer

The highlight features are client-side visuals. Only the players who install the mod see them, and other players don't need it.

**Drop off boxes in every mode** is decided by the host. In co-op the host needs the mod with the feature on, and then the boxes appear for everyone. The unlock cost is whatever the player who unlocks the box has set.

**Grappling hook:** whoever buys or uses it needs the mod. Other players with the mod see your rope; everyone sees you climb. Players without the mod see a hook delivery or a dropped hook as another store item.

**Cheat menu:** uses the game's own reward calls, so the credits, quota money and XP are synced for everyone. Any player with the mod can use it.

**Chloroform:** the player using it needs the mod. Holding the NPC in place is done by the host, so the host needs the mod too; without it the NPC is still knocked out after the hold time, but isn't frozen meanwhile.

**Distracting device:** the player using it needs the mod. Only players with the mod hear the beep. The people who come to look are moved by the host, so the host needs the mod too; without it nobody comes.

**Ridable bikes and scooters:** the rider needs the mod. Other players need the mod too to see the bike under the rider (the game itself doesn't sync it); without it they see the rider moving and the bike staying where it was.

**Take big items from teammates** and the **passenger seat**: both players need the mod (the hand-over and the seat are arranged between the two games).

**Extra item slots** only changes your own hotbar. Each player who wants more slots needs the mod.

## Installation

Install with Thunderstore Mod Manager / r2modman (requires BepInExPack).
