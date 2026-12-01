# Chef View

**Step inside your chef.** Chef View lets you play service in first person: look around with the mouse or right stick, walk the kitchen at eye level, and grab whatever you're looking at.

![First person view of customers at a table waiting for food](docs/images/table.png)

> **Status:** playable and tested in game by the test harness. Feedback on feel and comfort is welcome.

## Play from your chef's eyes

- Prep and nights stay top-down as usual. **When the day starts, the camera glides into your chef's head.**
- **Look** with the mouse or right stick and **move** with WASD or the left stick, relative to where you're facing.
- **Grab and act on what you look at.** A white outline marks the tile you're aiming at, whether you're moving or standing still.
- What you carry is held low in front of you, so you always know what's in your hands.

![Holding a plate at a counter, with customers ready to order behind it](docs/images/holding-plate.png)

## Never lose track of the restaurant

- **The ticket rail** runs along the top of the screen: one ticket per group, most impatient first, showing what they're waiting for, a patience bar and an arrow pointing to their table. The queue sits on the left, fires on the right.
- **The patience summary** on the left of the screen shows the lowest patience for each kind of wait (queue, seating, ordering, food), so you know when a line or table is running out even when it is behind you.
- **Edge arrows** point to urgent things you can't see: tables ready to order, patience running low, and fires.
- **Order bubbles, patience bars, bells, progress bars, pings and coin popups** turn to face you and sit just above the table, counter or customer they belong to, keeping a steady size whether they are near or across the room. Ones right in front of your face or beside you fade away so they never block the view. Prefer the old look? Switch off **Indicators at eye level**.
- The HUD uses the game's own panels, font and bars, and its pieces never overlap each other or the Advanced Restaurant Mechanics order row (the order row steps aside while your ticket rail is up).
- **Peek** at the normal overhead view by holding **Tab** (or **RB**), then let go to jump back in.

![The ticket rail showing a table waiting for food](docs/images/ticket-rail.png)

![A hob on fire, with a FIRE ticket on the rail](docs/images/fire.png)

## A world worth looking at

- A blue daytime sky replaces the game's dark backdrop.
- Your own body disappears, but your shadow stays.
- Hold **Alt** to free the mouse cursor whenever you need it.

## Controls

| | Keyboard + mouse | Gamepad |
| --- | --- | --- |
| Look | Mouse | Right stick |
| Move | WASD / arrows | Left stick |
| Grab / Act | Left click / Right click | as usual |
| First person off/on | **F5** | hold right-stick click |
| Peek at the overhead view | hold **Tab** | hold **RB** |
| Stand still | Space | LB |
| Free the mouse | hold **Alt** | |

The toggle and peek controls can be rebound under **Controls**.

## Make it yours

Under **Options → Mod Preferences → Chef View**: field of view (60/75/90), look sensitivity, invert Y, snap facing to 45°, and an on/off switch for each part of the HUD.

## Plays nicely with others

- **Just for you.** Only the player who wants first person needs the mod. Everyone else simply sees your chef turn to look where you look.
- **Off by default.** Nothing changes until you switch it on.
- [Rolling Rivals](../RollingRivals/): run your food truck in first person.

![Serving through a food truck hatch in first person during a Rolling Rivals match](docs/images/food-truck.png)

- [XL Restaurants](../XLRestaurants/): its follow camera takes over again whenever first person is off or you peek.

First person works in solo play or with one player per machine online.

## Requirements

[KitchenLib](https://steamcommunity.com/sharedfiles/filedetails/?id=2898069883) and [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2898033283) from the Steam Workshop.

Building, testing and how it works: [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).
