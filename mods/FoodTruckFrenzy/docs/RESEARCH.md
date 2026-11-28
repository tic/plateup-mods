# Food Truck Frenzy: research spike

> **Design and milestones superseded (2026-11-24).** The current design and build plan are in [ROADMAP.md](ROADMAP.md). This file remains the reference for how the game works internally; where its "Decisions" or "Milestones" disagree with ROADMAP.md, ROADMAP.md wins.

Status: research done, design questions answered (see "Decisions" at the end), early code in `src/` (see "Milestones" in section 8 for what is built). This answers "Open research" item 8 in [../../../docs/MOD_ROADMAP.md](../../../docs/MOD_ROADMAP.md) and builds on the design from round 9 of [../../../docs/MOD_ROADMAP_GRILLING.md](../../../docs/MOD_ROADMAP_GRILLING.md).

Sources: decompiled `Kitchen.Common`, `KitchenMode`, `Kitchen.RestaurantMode`, `Kitchen.FranchiseMode`, `Kitchen.Layouts`, `Kitchen.GameData` and `KitchenLib`. File references are `Assembly/Namespace/File.cs`. Unless a namespace is given, every type is in `Kitchen`. "KM" means `KitchenMode/Kitchen/`, "RM" means `Kitchen.RestaurantMode/Kitchen/`, and "FM" means `Kitchen.FranchiseMode/Kitchen/`.

**Main conclusion.** FTF should be **one restaurant run** (SceneType.Kitchen) on a **custom fixed layout** that contains the parking lot and all 4 trucks. You enter it from HQ through a **KitchenLib `CustomRestaurantSetting`**. The vanilla run loop (night → day → night) stays the backbone. Every "global" singleton that FTF needs per truck (money, menu, queue, lives) is put back as **per-truck state that FTF owns**, keyed by a `CTruck` index. Vanilla systems that fight this are disabled or patched with Harmony. Cards are removed from the mode for now (see "Future: cards").

> **Update after the decisions.** The user wants FTF launched and its saves browsed from a **dedicated area outside the HQ** (Q-E, Q-G), with readiness signalled by standing in an area there, like starting a run inside HQ today. Section 1 below argued against growing HQ; that area is now required, so it is a new research item (R1 in "New questions and risks"). The parking-lot lobby stays the pre-match night of the run (Q-F).

---

## 1. Scenes, the HQ lobby and the loading-bay door

### How HQ is built
- `SceneType` (`Kitchen.Common/Kitchen/SceneType.cs`) has a fixed set of values: Franchise, Kitchen, Postgame, FranchiseBuilder, Tutorial, Research. The scene type decides which system groups run (FranchiseSystem, RestaurantSystem and so on).
- `FM/../CreateFranchise.cs` (in `Kitchen.FranchiseMode`): when `SCreateScene.Type == Franchise`, it builds the floor plan from `Data.ReferableObjects.FranchiseLayout.Build()`. **HQ is itself a LayoutProfile**, and the build creates `SLayout`/`CLayoutRoomTile`/`CLayoutFeature`, then a `ViewType.FranchiseFloorplan` view.
- The rooms are filled by `FranchiseFirstFrameSystem` subclasses (`FM/CreateGarage.cs`, `CreateGreenhouse.cs`, `CreateOffice.cs`, `CreateWorkshop.cs`, `CreateLayoutSlots.cs`, `CreateDishOptions.cs` and others), which place appliances at hard-coded offsets from `FM/LobbyPositionAnchors.cs` (for example `Garage = (-9,0,-3)`).

### How the loading-bay door works
It is **not a scene change**. It switches between zones inside the same HQ scene:
- `KitchenMode/Kitchen/FranchiseZone.cs` has `{ Null, Greenhouse, Garage }`.
- `FM/CreateGreenhouse.cs` creates two entities with `CZoneTrigger` and `CPosition` (Greenhouse at (-10,0,-5), plus a Garage trigger).
- `FM/ZoneSwitchTriggers.cs`: a player within Chebyshev distance 0.5 of a trigger sets `CRequestZoneSwitch`.
- `FM/HandleZoneSwitch.cs` keeps `SCurrentState.Zone`. The switch is refused while any player stands inside a hard-coded `Bounds((-7.5,0,2.5),(6,10,13.5))`. Then a radial wipe shows entities whose `CZonedEntity.Zone` matches (it removes `CHideView` and restores `CIsInteractive`) and hides the rest.
- So the garage and greenhouse are **two sets of furniture that swap places in the same room**. The room geometry itself never changes.

### Starting a run from HQ
- `FM/BeginRestaurant.cs` reads the selected layout pedestal (`CItemLayoutMap`), the dish pedestal (`CDishChoice`) and the `CSetting`. It adds `CSceneChangeData`/`SSceneData` and a `CStartingItem` buffer (the dish) to the layout entity, then calls `StartSceneTransition(SceneType.Kitchen)`.
- `KitchenLib/KitchenLib.Customs/CustomRestaurantSetting.cs` exposes `ForceLayout` (LayoutProfile), `UnlockPack`, `StartingUnlock`, `FixedDish`, `Decorators`, `WeatherMode` and `AlwaysLight`. **This is the supported hook for a new game mode.** A "Food Truck Frenzy" setting forces our layout and our unlock pack.

### Can a mod add a new scene or area?
- A **new SceneType** is not realistic. It is an enum, and scene bootstrap, system groups, persistence and networking all switch on it. Not recommended.
- A **new HQ zone** (`(FranchiseZone)3`) is technically possible, but it only re-skins the existing garage footprint (about 6×13). Four 3×5 trucks plus a lot plus a recipe table do not fit. Growing the HQ means editing the shared `FranchiseLayout` graph, which affects vanilla HQ and the RoT HQ work. Not recommended.

### Recommendation
**Put everything in one restaurant layout.** Build a custom `LayoutProfile` (KitchenLib `CustomLayoutProfile`) whose graph uses `Kitchen.Layouts.Modules.NewFromDesign` (a fixed `LayoutDesign` grid, no randomness). It should contain:
- a large outdoor-style "lot" room with one `CreateFrontDoor` (customers spawn there), the recipe table and the 4 start zones, and
- 4 enclosed 3×5 truck rooms (RoomType.Kitchen), each with a serving-hatch feature onto the lot.

The "parking lot lobby" then becomes the **pre-match night (day 0)** of that run, not a separate HQ area. In HQ, players pick the FTF setting at the setting selector (`FM/SelectSetting.cs`, `SettingSelectorView.cs`) and start the run with the normal start button. If we want the loading-bay door feel, a later polish step can add a CZoneTrigger-style trigger in the garage that starts the run with the FTF setting. That reuses `BeginRestaurant` logic and needs no new scene.

The recipe is then picked **inside the kitchen scene**, not on the HQ dish pedestal. `CustomRestaurantSetting.FixedDish` can be left empty. FTF grants each truck's dish itself (see 3).

### 1b. The garage-door exit and the parking-lot lobby (R1, resolved)

**Decision (user):** the garage space is not reused. With FTF installed and active, the HQ's big roll-up door is rolled up, and walking out through it takes players to the **parking lot, which is the FTF lobby**: FTF games are launched there, readiness is signalled by standing in a marked area, and FTF saves are browsed there.

**Which door (corrected after the first in-game test).** The layout feature called `GarageDoor` is the *small arched glass door* between the loading bay and the workshop, not the roll-up door. The HQ door log from that test:

```
GreenhouseDoor (-10,-5) Garage -> (-10,-4) Workshop
GarageDoor (-7,-5) Garage -> (-7,-4) Workshop
Door (-6,-6) Garage -> (-5,-6) Office
Door (-4,-3) Office -> (-4,-2) Locations   ... (Contracts, Trophies, Kitchen, 4 Bedrooms)
```

- The room of type `RoomType.Garage` is the **loading bay** (the start area: `LobbyPositionAnchors.StartMarker = (-8.5,0,-7.5)`, the start `CGroupSelector` is 6×2 around it, so the room spans about x -11..-6 and y ≤ -5; the glass door is at its back, +z). The room of type `Workshop` behind it is where the garage/greenhouse zone furniture lives (`LobbyPositionAnchors.Garage = (-9,0,-3)`).
- The **roll-up door** is a large ribbed shutter on the loading bay's outer -x wall (left in the isometric view), with a lit strip at its floor edge. It is **not a layout feature and not a `LayoutBuilder` wall**: that wall is a plain exterior wall in the blueprint. The only decompiled code that puts loading-bay scenery in the HQ is `CreateLoadoutRoom`: `Create(AssetReference.LoadingBayDecorations /* 199496276 */, LobbyPositionAnchors.Garage, Vector3.forward)`. That appliance prefab (trolleys, velvet rope, very likely the shutter) is asset data, so the shutter is found at runtime (`ShutterProbe`, below). No `shutter`/`roll` names exist anywhere in the decompiled code.
- The old selection rule ("`GarageDoor` feature with exactly one indoor side") could never match, since both sides of that feature are indoors; that is why no `[FTF] Parking lot built` line appeared.

**How layout doors are built (for reference).**
- `FeatureType.GarageDoor` is a door feature (`FeatureTypeExtensions.IsDoor`). `LayoutBuilder.BuildWalls` skips the wall wherever a feature is, then `BuildDoorBetween` instantiates `LayoutPrefabSet.GarageDoorPrefab` at the midpoint of the two tiles, plus a hidden hatch object. `Door.Update(true)` shows the door and hides the hatch.
- Only external doors with a `DoorController` swing open (`MoveAtNight`). The door's hinge and collider live in the prefab, which is Unity asset data and not in the decompiled code.
- Nothing in code places the `GarageDoor` feature or `RoomType.Garage`. The HQ is `Data.ReferableObjects.FranchiseLayout`, a serialized `LayoutProfile` graph. **Which tiles the door sits between, and what lies beyond it, can only be read at runtime.**
- The garage furniture (`CreateGarage`, shelves and inbox at `LobbyPositionAnchors.Garage = (-9,0,-3)`) is tagged `CZonedEntity.Garage` and swaps with the greenhouse (`HandleZoneSwitch`); the two loadout pedestals are not zoned. This zone swap is unrelated to the `GarageDoor` feature.

**How scene transitions work.**
- `GenericSystemBase.StartSceneTransition(SceneType)` creates `SPerformSceneTransition`; `ManageTransitions` runs the stages. `ClearScene` destroys every entity except `CPersistThroughSceneChanges`, `CSceneChangeData` and the transition singleton, then strips `CSceneChangeData`.
- HQ to Kitchen (`BeginRestaurant`): the chosen layout entity (already holding `CLayoutRoomTile`/`CLayoutFeature`/appliance placements) gets `CSetting`, `CSceneChangeData`, `SSceneData` and the `CStartingItem` dish, then `StartSceneTransition(Kitchen)`. `CreateNewKitchen` takes the `SSceneData` singleton as the floorplan and adds a `ViewType.Floorplan` `CLayoutView`.
- HQ creation (`CreateFranchise`, `ChangeModeGroup`): builds `FranchiseLayout.Build()` onto a fresh `SLayout` entity every time HQ loads, adds camera bound markers from `GetWorldBounds()` and a `ViewType.FranchiseFloorplan` `CLayoutView`. The HQ floorplan is never saved, so changing it at load time leaves no trace in saves.
- Back to HQ: `StartSceneTransition(Franchise)` (`QuitToLobbyPopup`); after a lost run, `ReturnToFranchise` goes through `Postgame`.
- A new `SceneType` stays unrealistic (section 1).

**Options for the parking lot.**

| | (A) Lot inside the HQ scene (recommended) | (B) Lot as its own Kitchen-scene "run" |
|---|---|---|
| How | A `ChangeModeGroup` system ordered after `CreateFranchise` appends a lot room (outdoor tiles) outside the garage door to the HQ `SLayout` buffers, plus camera bound points; FTF franchise systems place the ready pads and save list there | Walking out builds a tiny `CustomLayoutProfile` lot onto a new entity with `CSetting` (an FTF lobby setting), `CSceneChangeData`, `SSceneData`, then `StartSceneTransition(Kitchen)` |
| Walking out | Seamless: the lot is physically there; no transition | A trigger at the door's outer tile (like `ZoneSwitchTriggers`) starts the transition for everyone |
| Ready-up and launch | `CGroupSelector` pad in the lot (as `CreateStartSelector`), then a `BeginRestaurant`-style start with the FTF setting | Pad in the lot, then a Kitchen to Kitchen transition (unverified that `ManageTransitions` allows it) |
| Save browser | HQ is where vanilla loads saves, so it fits | Loading a save from inside a run needs a further transition |
| Back to HQ | Walk back in | `StartSceneTransition(Franchise)` from a trigger |
| Risks | HQ geometry edits may clash with RoT's HQ work; the walls/floors beyond the door are unknown; the navmesh box in `LayoutView` is fixed (-10,0,0)/40×20, which only matters for AI | It is a real run: autosave into the run slot, day/money/night systems must be suppressed; a load screen each way |

(A) matches "walk out and you are in the parking lot" literally and keeps the lobby out of the run machinery. The pre-match night inside the match run (section 1) then shrinks to the countdown and truck setup, or the lot's start zones move to the HQ lot and the match starts straight into day 1.

**Decision (user): option A**, with a chain-link fence border, an asphalt surface with painted bays and arrows, and camera bounds that follow players into the lot. **Door rule:** if the host has FTF, the roll-up door is open for everyone (no per-player toggle).

**Built (option A, re-anchored to the roll-up door, not yet checked in game).**
- `src/Lobby/ParkingLot.cs`, `AddParkingLot` (`ChangeModeGroup`, `UpdateAfter(CreateFranchise)`, host only since only the host runs the ECS world). It reads the HQ `SLayout` entity into a `LayoutBlueprint` and runs `ParkingLotLayout.TryFindExit`: over all `RoomType.Garage` (loading bay) tiles, for each of the 4 sides it collects the straight runs of tiles whose neighbour is outdoors, and picks the longest run on the -x side (any side's longest run if -x has none). The lot attaches outside the middle of that run, and the whole run is the opening. The lot rectangle (revised after the first working in-game run, where an 11×8 lot centred on the opening stuck out past the HQ's front): laterally it spans the HQ's **full extent along that wall** (min..max of every indoor, non-lot HQ tile projected on the wall direction, so its edges line up with the HQ's front and back outer walls; never narrower than the opening), and outward it reaches `FtfConfig.ParkingLotDepth` tiles (config key `parkingLotDepth`, default 9, clamped 3..16, roughly the garage/workshop block's width). HQ tiles inside the rectangle are skipped (left as HQ); only `NoRoom` tiles become lot. If any tile of the opening's row is taken it logs a warning and builds nothing. The host log line `[FTF] Parking lot built ...` gives the HQ lateral extent, the lot size, lateral range, world rect and camera rect. Clients (`TryReadPlan`) recover the rectangle as the bounding box of all lot tiles. The HQ's own exterior wall stays as the lot's east boundary (no fence there; the Garden-side duplicate wall is hidden). The lot tiles are one `RoomType.Garden` room with the fixed `RoomID` `0x46544621` ("FTF!"). It rewrites the `CLayoutRoomTile` buffer (reachability recomputed with the game's private `LayoutExtensions.GetReachability`), updates the layout's `CBounds`, adds an `SFtfParkingLot` singleton (tiles either side of the middle of the opening, world rect) and four `ViewType.Marker` corner points tagged `CFtfLotBoundPoint`. The opening is not a layout feature, so AI pathing does not see it; players only need the wall gone.
- Why Garden: it is outdoors, so `LayoutBuilder` builds no floor prefab for it and puts the vanilla **fence prefab** on every outer edge (`is_fence` for Garden). Walls of the lot against HQ rooms are built twice (once from each side): against the loading bay both copies are removed (the opening), against other rooms the lot-side copy is hidden.
- `FollowPlayersIntoLot` (FranchiseSystem): while any player is within 1 tile of the lot rect, the corner points get `CMaintainInView`; it is removed when everyone is back inside. `MaintainViewBounds` handles removal (it sends `ShouldMaintain = false`), so the camera widens and settles back.
- `src/Lobby/GarageDoor.cs` (Harmony postfix on `LayoutView.UpdateData`, every machine): logs the HQ doors and the exit search; if the received floorplan contains the lot room (`ParkingLotLayout.TryReadPlan`, same exit rule, lot tiles count as outdoors) it calls `ParkingLotView.Build`; in any HQ it attaches a `ShutterProbe`. It no longer touches the glass `GarageDoor`. Because the lot is part of the floorplan the host sends, **the open state is host-driven with no extra sync**: no FTF on the host means no lot tiles, so the shutter stays shut even for FTF clients.
- `src/Lobby/ShutterProbe.cs` (MonoBehaviour on the HQ layout view, every machine): polls every 0.5 s for up to 20 s, because the `LoadingBayDecorations` view spawns after the layout view. With the lot open it hides, **only inside the `Loading Bay Decorations(Clone)` appliance view**, every renderer whose bounds centre is within 0.45 of the opening's wall line, inside its lateral span, above floor height (top > 0.3) and with bounds no larger than 8 units, and disables every static non-trigger collider there. In game this hides `LoadoutDoor/Cube`, `LoadoutDoor/Cube.001` (the ribbed shutter, about 2.7 wide and 3.1 high, centred z -6.6) and `Door Light` (renderer and box collider). It then builds a collider-free "rolled up" look at the opening: a horizontal coil cylinder in the shutter's own material under a header plate at the shutter's top, end caps and two side guide rails (log line `[FTF] Rolled-up shutter built ...`).
  - **Bug fixed (start-day ready fill gone):** the first version scanned every renderer in the scene and also hid `GroupSelector/Start Game Selector(Clone)/Progress` (the "Ready, stand here to begin" fill quad). That quad reports bounds of 65536 units with a centre near (-11.5, 0.1, -8.5), i.e. inside the opening's band, so standing in the start area showed no progress. Hence the decorations-only scope and the size cap: never touch the group selector or any other view-driven object. It finishes after 3 s once an object named like `shutter`/`roll` exists, otherwise at 20 s, and then logs one `[FTF] Shutter probe ...` block: what it hid, every scene object whose name matches `shutter/roll/loading/bay/garage/trolley/rope/door/barrier` with world position and rotation, every renderer within 0.9 of each exterior edge of the loading bay, and the hierarchy of any root named like `loading`/`bay`/`shutter`.
- `src/Lobby/ParkingLotView.cs` (client visuals, primitives merged into one mesh per material, parented to the layout view): removes the layout wall pieces between the loading bay and the lot (both copies, deactivated), asphalt slabs per run of lot tiles (top at floor height, so skipped HQ tiles are not covered), yellow edge line broken across the opening, white bay lines (a row of 2×2 bays along the far fence; rows of bays along both side fences, i.e. the HQ's front and back wall lines, unless the opening or main aisle runs through them), arrows for a one-way loop (two-lane aisle straight out from the opening, cross lane in front of the far row pointing to both sides, return lanes beside the side rows pointing back to the HQ), a decorative foliage strip `ParkingLotLayout.FoliageDepth` (2) tiles deep beyond the far fence along its whole length (grass slab, alternating trees and bushes; uses the vanilla `Tree` 532701855 / `Bush` -2135829561 decoration appliance prefabs cloned with behaviours and colliders stripped, falling back to primitive trunks and spheres; materials by name with tinted fallbacks; the view log line says which were used), camera bound points that include the foliage strip, and a chain-link fence (posts, top and bottom rails, diamond wire mesh). On each outer lot edge the vanilla fence's renderers are hidden (its colliders kept) and an own 2-unit-high `BoxCollider` is added on the fence's layer (fallback `Statics`), so the lot is closed even if the fence prefab has no collider. Materials are vanilla ones found by name (`Plastic - Dark Grey`, `Plastic - White`, `Plastic - Yellow`, `Metal - Shiny`, with fallbacks).
- The old "Garage door open (WIP)" preference is removed.

**Open checks (one HQ load in game, host with FTF).**
1. `Player.log`: `[FTF] Parking lot (host): exit search` (loading-bay extent and exterior runs per side; expected: side (-1,0) with a run at x = -11 -> -12 `NoRoom`), then `[FTF] Parking lot built outside the loading-bay wall ...`, `[FTF] Parking lot view built ... N wall pieces removed ...` (N > 0) and `[FTF] Shutter probe ...` with a non-empty hidden list. A `no room outside the loading-bay wall` warning means the outside tiles are taken: then revisit (B).
2. The shutter is gone (or the probe log shows where it really is), the small glass door to the workshop is untouched, players can walk through into the lot, and the lot's floor, paint and fence render at the right height and orientation (paint not z-fighting, fence on the outer edge).
3. The fence blocks players on all three outer sides (both the vanilla fence collider and ours), and the HQ walls next to the lot look right (no doubled or missing wall pieces).
4. The camera widens when a player steps out and settles back when everyone is inside.
5. Nothing in HQ misbehaves with the new Garden room (letters, decorations, zone switch, RoT's extra spawns and bunk beds are untouched since they use fixed anchors).
6. Online: a client sees the same opening and lot. Clients without FTF get the lot tiles but no visuals: vanilla fence, HQ wall and shutter still closed. All players are expected to run the same mods.
7. Ready pad and save list: placeholders only (comment in `ParkingLotView.Paint`); they are M5/M7 and M8.

---

## 2. The run and day cycle, and a timed setup with a 3-second countdown

### Vanilla loop (all in `Kitchen.RestaurantMode`)
- `RM/AdvanceTime.cs` (TimeManagementGroup): during `SIsDayTime` it advances `STime.TimeOfDayUnbounded += dt / DayLength`. When the value reaches 1 and no `CCustomerGroup` is left, it calls `BecomeNight()`, which creates `SIsNightFirstUpdate` and `SIsNightTime` and removes `SIsDayTime`. It is skipped under `SGameOver` or `SPracticeMode`. Day length comes from `ProgressionHelpers.GetDayLength(day)` (`RM/ProgressionSetDayLength.cs`).
- `DaySystem`/`NightSystem`/`StartOfDaySystem`/`StartOfNightSystem` are base classes gated on those singletons. Many cleanup systems hang off them (`DestroyItemsOvernight`, `EmptyBinsAtNight`, `DestroyCustomersAtNight` and others).
- End of day: `EndOfDayProgressionGroup` (`Kitchen.Common/Kitchen/EndOfDayProgressionGroup.cs`) runs `HandleUnlockChoice`, `FindBonusUnlocks`, `CreateUnlockChoicePopup` and the star or upgrade popups. `RM/CreateEndOfDayPopup.cs` shows the summary. `RM/HandleNewShop.cs` delivers blueprint letters.
- **Ready-up**: `RM/CreateStartDayWarning.cs` creates one entity with `SStartDayWarnings`, `CPlayersReadyToStart` and `CCaptureInput`. `RM/StartDayWarningView.cs` collects hold-to-ready input and writes `CPlayersReadyToStart.Ready`. `RM/ManageStartDayWarnings.cs` turns that into `PlayersNotReady` (plus TableSize, MoreThanOneTable and PostUnopened warnings).
- `RM/StartNewDay.cs` (NightSystem): when no warning blocks the start, **or** the `StartNewDay.STriggerStartDay` singleton is present (used by `RM/StartPracticePopup.cs`), it saves the world and calls `BecomeDay()`, which increments `SDay`, sets `SIsDayFirstUpdate`/`SIsDayTime` and requests `SPerformTableUpdate`.
- `SPrepTime` and `CProvidesPrepTime` (KM) are the in-day "prep time" bonus from plants. **This is not the night timer.** Vanilla nights have no timer at all.
- Restart: `CRestartDayEvent` → `RM/RestartDay.cs`.

### FTF setup timer and countdown
1. Add an FTF singleton `SFtfPhase { Phase = Setup | Countdown | Service, float Remaining }`.
2. `FtfSetupTimer : NightSystem` sets Remaining to the host's setup length on `SIsNightFirstUpdate` and counts down.
3. Readiness: either use vanilla `CPlayersReadyToStart.Ready` (everyone holds ready) or add a per-team "ready" interactable on each truck. When the timer ends **or** every live team is ready, switch to Countdown (3 s) and show a big HUD countdown (a custom view; KitchenLib's `KitchenLib.Views` and `CCircularTimer` are examples).
4. When the countdown ends, `Set<StartNewDay.STriggerStartDay>()`. That is the same path practice mode uses and it skips the readiness warnings. To make sure the start always happens, also patch `ManageStartDayWarnings` so it never blocks in FTF (TableSize and MoreThanOneTable make no sense here), and clear blocking `CPreventStartDayPost` letters.
5. Block vanilla early starts: during Setup, patch `StartNewDay.OnUpdate` with a Harmony prefix so it returns unless the phase is Countdown-done.
6. Keep the timer the same length every day. The host chooses it in an FTF preference (KitchenLib `PreferenceManager`) before the run.
7. ~~Card popups vs. the timer (Q-A)~~: moot, FTF has no cards. Card options are dropped before a popup can open (`src/Cards/RemoveCards.cs`).
8. Readiness (Q-G): a team is ready when its players stand in a marked "ready" area, like the vanilla start-run pad in HQ. In the run, that is one ready pad per truck in the lot. The vanilla hold-to-ready popup is not used.

Day end: vanilla day end needs `TimeOfDay >= 1` **and** no customer groups left, which is fine. To make every truck's day equally long, keep one shared `STime`.

---

## 3. Per-team state: money, shop and cards

### Money
- `KM/SMoney.cs` is one `int Amount` singleton. It is read or written in about 19 places: `RM/ApplyMoneyGrants`, `BringNextCustomerAfterDuration`, `ClearMoneyAtStartOfDay`, `GrantMinimumMoney`, `GrantMoneyAfterDuration`, `ProvideStartingMoney`, `PurchaseAfterDuration` (blueprint buy), `RerollShopAfterDuration`, `ManageStatus`, `PreventDurationByCost`, `UpdateMoneyTracker`, `CreateEndOfDayPopup`, `MoneyDisplayView`, `BlueprintView`, `RerollBlueprintView`, `GroupHandleAwaitingOrder`, `EffectExtensions` and others.
- Plan: add `CTruckMoney { int Amount }` on a per-truck entity (`CTruck { int Index }`). Then:
  - **Income**: customers pay through `CMoneyGrant`/`ApplyMoneyGrants`. Patch it so the grant goes to the truck of the serving group. Tag each customer group with `CTruckAssignment`.
  - **Spending**: `PurchaseAfterDuration` and `RerollShopAfterDuration` take money from the truck whose room contains the letter or desk. Use position → truck room with `CLayoutRoomTile` or our own lookup.
  - **Display**: replace `MoneyDisplayView` with an FTF HUD that shows each player their own truck's money.
  - A simple trick: before and after each money-using system, swap `SMoney` to the relevant truck's balance. This is fragile. Explicit patches are safer.
- Difficulty: **medium**. Many call sites, but each one is small.

### Shop (blueprints)
- `KM/Kitchen.ShopBuilder/*` creates `CShopBuilderOption` entities filtered by `ShopBuilderFilter` subclasses. `RM/CreateShopRequests.cs` + `RM/HandleNewShop.cs` turn options into blueprint letters (`PostHelpers.CreateBlueprintLetter`) on floor tiles near the front door (the `Pref.LettersSpawnInside` preference changes this).
- Plan: an FTF `ShopBuilderFilter` removes banned appliances (see 7). Then patch `HandleNewShop` to run once per live truck and place the letters on free tiles **inside that truck's room**, with prices charged to that truck. Rerolls go through the same truck lookup.
- Difficulty: **medium**. Placement relies on `FindTilesNearFrontDoor`-style code, which needs a per-room version.

### Dish and difficulty cards

> **Decided: no cards in FTF for now.** The rest of this subsection is kept as research for the "Future: cards" notes at the end. What is built: `src/Cards/RemoveCards.cs` destroys every `CProgressionOption` after `FindBonusUnlocks` and before `CreateUnlockChoicePopup` during an FTF match.

- Dealing: `RM/FindBonusUnlocks.cs` makes one seeded draw per day: `UnlockPack.GetOptions(CurrentUnlockIDs, new UnlockRequest(day, tier))` → 2 × `CProgressionOption`. The pack logic is in `Kitchen.GameData` (`UnlockPack`, `ModularUnlockPack`, `UnlockSet*`, `UnlockSelector*`, `UnlockCondition*`, `UnlockSorter*`).
- Popup: `RM/CreateUnlockChoicePopup.cs` creates **one** screen popup with `CCaptureInput { AllUsers = true }`. `RM/HandleUnlockChoice.cs` marks `CProgressionOption.Selected`.
- Apply: `RM/DelegateUnlockSystem.cs` turns the selected card into a `CProgressionUnlock`, `CNewDish`, sub-card choices, `CustomersPerHourReduction` on the **global** `SKitchenParameters`, and `UnlockEffect`s (`Kitchen.GameData/KitchenData/*Effect.cs`: GlobalEffect, StatusEffect, ParameterEffect, ShopEffect, CustomerSpawnEffect and others). **All of these are global.**
- Menu: `KM/AssignMenuRequests.cs` picks from every `CMenuItem` (`Item`, `Weight`, `Phase`, **`SourceDish`**). So each menu item already knows which dish it came from.

FTF plan:
- **Dish cards per truck.** Don't use the vanilla popup. At night, FTF creates for each live truck a "card stand" appliance inside the truck with 2 options drawn from that truck's recipe pool (its base dish's `Dish` unlock tree, using the same `UnlockPack` filters or FTF's own simple draw). A player interacts with it to choose. The choice is recorded as `CTruckDish` buffer entries. To use vanilla data, FTF still creates the global `CProgressionUnlock`/`CNewDish` so the menu items and ingredient providers exist, but **filters menu requests by truck**: patch `AssignMenuRequests.PickRandomMenuItem`/`AttemptOrderSpecific` so a group with `CTruckAssignment` only considers `CMenuItem`s whose `SourceDish` belongs to that truck. `CAvailableIngredient` (extras and options) needs the same filter.
- **Difficulty cards shared.** On the schedule (every N days), FTF picks one from an allowed list and applies it automatically by creating `CProgressionOption` + `.Selected`, so `DelegateUnlockSystem` applies it globally as usual. No popup.
- Disable vanilla dealing in FTF runs: a prefix that skips `FindBonusUnlocks.OnUpdate`, or an FTF unlock pack with no sets.
- Difficulty: **hard**, mostly because of `AssignMenuRequests` (a large Burst-free method with lambdas) and because some dish cards also add global effects (extra customers, sides, desserts).

---

## 4. Customers

### Vanilla pipeline
1. `RM/CreateCustomerSchedule.cs` (CustomerSchedulingGroup) works out the total customers from `Data.Difficulty.CustomersPerHourBase` (+`IncreasePerDay`), `DifficultyHelpers.CustomerPlayersRateModifier(players)` (`Kitchen.Common/Kitchen/DifficultyHelpers.cs`), course count, `CCustomerSpawnModifier`s and `SKitchenParameters.CustomersPerHour`. It then makes `ScheduleGroup`s and writes `CScheduledCustomer { GroupSize, time, ... }` entities.
2. Group size: `Kitchen.GameData/KitchenData/CustomerType.cs` `GetGroupSize` = `Random(MinGroupSize + Params.MinimumGroupSize, MaxGroupSize + Params.MaximumGroupSize)`. The `KitchenParameters` default is min 1 and max 2 (`Kitchen.GameData/KitchenData/KitchenParameters.cs`). `RM/AutoGrowGroupSizes.cs` grows it over time.
3. `RM/BringNextCustomerAfterDuration.cs` (and `RM/CreateCustomerGroup.cs`) spawns `CCustomerGroup` + members with `CGroupArrive`, `CPatience`, `CCustomerSettings` and `CCustomerType`.
4. `KM/GroupHandleArrive.cs` puts them in the **single** `CQueue` buffer on the `SQueueMarker` singleton. `KM/ManageQueue.cs` lines them up in a row from `GetFrontDoor() + (0,0,-1.5)`. `GetFrontDoor` (`Kitchen.Common/Kitchen/GenericSystemBase.cs`) reads the one `CFrontDoorMarker` on `SLayout`.
5. Assignment: `WaitingGroupSystem`s (`KM/CustomersInQueue.cs` and others) make `CWaitingGroup` entities. `AssignmentSystem`s (`KM/AssignmentSystem.cs`, `IAssignmentSystem`) offer `CAvailableAssignment` (free tables). `KM/ResolveCustomerAssignments.cs` sorts both (GroupComparer/LocationComparer) and matches them. Then `CAssignedTable` → `CGroupGoingToTable` → `CAtTable`.
6. Patience: `KM/UpdateQueuePatience.cs` and `KM/UpdateCustomerImpatience.cs` raise `CLoseLifeEvent` when patience runs out.

### FTF changes
- **Always single customers**: an FTF `CustomType` (KitchenLib `CustomCustomerType`) with min = max = 1 and `RelativeGroupSize = false`, and/or force `SKitchenParameters.Min/MaximumGroupSize = 1` (clamp after `AutoGrowGroupSizes`, or disable it). Disable vanilla customer types that could create groups (cats/special types) through the setting's unlock pack.
- **Volume**: patch `CreateCustomerSchedule.DetermineTotalCustomers` (or set `SKitchenParameters.CustomersPerHour`) to `basePerTruck × liveTrucks`. Ignore the player count modifier.
- **Choosing a truck**: keep one front door at the lot entrance (customers walk in). Replace the queue step: when a group arrives, an FTF system scores each live truck as `w = approachability(decor) × f(queue length)`, picks one by weighted random, and adds `CTruckAssignment`. Each truck keeps its own queue (an FTF buffer on the truck entity) lined up outside its hatch, with a version of `ManageQueue` that does this per truck. The vanilla `CQueue` stays empty, or `GroupHandleArrive` is skipped for FTF groups.
- **Seat assignment**: each truck has exactly one "window table" (see below). Add an FTF `AssignmentSystem` that offers a truck's window only to groups whose `CTruckAssignment` matches. The simplest way is to make `ResolveCustomerAssignments` (or the FTF Accept) reject mismatches. Disable the vanilla table assignment systems.
- **Walk-away to an opponent**: patch `UpdateQueuePatience` so that, when queue patience expires for an FTF group, it does **not** raise `CLoseLifeEvent`. Instead it subtracts 10 rep from the old truck, re-picks among the *other* live trucks, and resets patience (`CPatience.ResetTime()`). Second expiry (Q-B, decided): the second truck loses 5 rep and the customer leaves, even if more trucks remain. The second truck gives a fresh patience bar. Built: the rule (`src/Match/ReputationRules.cs`) and the event handling on `CFtfCustomer` (`src/Match/MatchSystems.cs`). Not built: the trigger, because vanilla queue patience is **one bar for the whole shared queue** (`UpdateQueuePatience` keeps `CPatience` on the `SQueueMarker` entity and raises an anonymous `CLoseLifeEvent`), so per-customer walk-aways need the per-truck queues of M3. Patience that expires while waiting for food at the window (`UpdateCustomerImpatience`) needs the same treatment.
- Decor → approachability and patience: vanilla decor is per table set (`KM/ApplyDecorationModifiers.cs`, `ApplyTableModifiers`, `DecorationValues` Exclusive/Affordable/Charming/Formal). FTF computes its own per-truck score from decoration appliances placed in or on the truck room, then applies it to the truck's pick weight and to `CCustomerSettings.Patience` when the customer is assigned.

### Serving through the window without tables
- There is **no vanilla take-away or to-go flow**. The only "take home" precedent is `KM/CCustomerHasLeftoversBag.cs` (leftovers bag at `GroupHandleEating`/`GroupHandleStartLeaving`). The "delivery" in `KM/HandleDeliveryPatience.cs` just means handing food to a table.
- Precedent for one-seat tables: `KM/CApplianceTable.cs` has `IsIndividualTable` and `PreventSittingUp/Down/Left/Right` (`MaxSeats` is the number of open sides). `KM/CApplianceChair.cs` and `RM/CreateChairs.cs` spawn chairs automatically.
- Plan: a custom **"Serving Hatch"** appliance (KitchenLib `CustomAppliance`) built into the truck wall: `CApplianceTable { IsIndividualTable = true, three sides prevented }` with the open side facing the lot. The customer "sits" (or stands, with a chair hidden or never created) outside. Players put the food on the hatch from inside, and the vanilla order and satisfaction flow (`TakeForCustomerOrders`, `PostResolveSatisfactionsGroup`) runs unchanged. Set eating time to near 0 (customer settings or a patch in `GroupHandleEating`) so they "take it and leave".
- Decided (Q-H): the customer at the front of a truck's line is "seated" for game mechanics only, not visually: they stand at the side of the truck. When their food arrives in a to-go container they leave at once and the next customer steps up. So eating time is 0 and no chair is shown. If the hatch-as-table approach fails the prototype, the fallback is FTF's own order flow for the front customer (an order component plus a "hand over" interaction on the hatch), skipping vanilla tables entirely.
- Risk: table and pathing code (`TableUpdatesGroup`, `AssembleTableSets`, `FindTablePlaces`, `SPerformTableUpdate` with `EnforcePaths`) must accept a table whose seat is in a different room from its serving side. This needs a prototype first.

---

## 5. To-go containers and no dishwashing
- `Kitchen.GameData/KitchenData/Item.cs` has `public Item DirtiesTo`. When eaten, `KM/AssignMenuRequests.cs` (~446) stores `DirtItem = item.DirtiesTo?.ID` and `KM/AddDirtItems.cs` spawns it. The plate item is `AssetReference.Plate` (`Kitchen.GameData/KitchenData/AssetReference.cs`). `MergeCondition.OnlyWithPlate` (`Kitchen.Common/Kitchen/ItemExtensions.cs`) hard-codes the Plate ID.
- Option A (recommended, simplest): **reskin the plate in FTF runs**. At FTF run start, set `Plate.DirtiesTo = null` (and the same for other dirtying servingware: cups, bowls and so on, found by dump) so nothing comes back. Change the plate's view prefab to a to-go box (a KitchenLib material or prefab swap). Recipes, `OnlyWithPlate` and providers keep working. GameData is shared across modes, so the change must be applied on run start and undone on leaving (or kept only in the FTF world). **This is the main risk.**
- Option B: a new `CustomItem` "To-Go Box" and a rewrite of every dish's `ItemGroup` to swap Plate for Box. This is cleaner visually, but touches every recipe and breaks `OnlyWithPlate`.
- Removing dishwashing: strip sinks, dishwashers, dish racks and the plate stack from the FTF shop filter and starting items (`RM/CreateStartingItems.cs`, `RM/GrantNecessaryAppliances.cs` ~line 102 grants the plate's `DedicatedProvider`, so keep that provider, re-skinned as a "box dispenser"). `Item.DirtiesTo = null` removes the reason to wash. Also check `KM/CTableSpawnDirt`/`SpawnTableDirt` (table mess) and turn off messes for hatches.

---

## 6. Reputation as health, elimination and spectating
- Vanilla: `SKitchenStatus { RemainingLives, TotalLives }`. `CLoseLifeEvent` (raised in `KM/UpdateQueuePatience.cs` and `KM/UpdateCustomerImpatience.cs`) → `RM/HandleLifeLoseEvent.cs` decrements it. `RM/CheckGameOverFromLife.cs` creates `SGameOver { Reason = Patience }` + `CGamePauseBlock` at lives ≤ 0, unless rescued by status `CannotLose`, an appliance (`CPreventGameOver`) or a day-≤3 restart offer (`COfferRestartDay`). `GameOverSystem`s (customers leave, tools removed) run under `SGameOver`. `AdvanceTime` and `StartNewDay` stop under `SGameOver`.
- FTF:
  - Add `CTruckReputation { int Value }` (start 100, cap 100) on each truck entity. +1 when a group is satisfied (hook `CGroupServedEvent`/`CGroupCompleteEvent` or a `PostResolveSatisfactionSystem`), −10 on walk-away (see 4).
  - Make sure vanilla lives never trigger: set `RestaurantStatus.CannotLose` for the whole FTF run, or prefix-skip `HandleLifeLoseEvent`/`CheckGameOverFromLife`. Also block `COfferRestartDay`.
  - Elimination: at rep ≤ 0, mark the truck `CTruckEliminated`, send its queue to other trucks, stop assigning to it, and mark its players `CFtfSpectator`. Volume drops automatically (`base × live`).
  - Win (Q-C, decided): the match ends **immediately** when one truck is left, even mid-day. Built: `EliminateTrucksAndEndMatch` marks the winner on `SFtfMatch` and creates vanilla `SGameOver` + `CGamePauseBlock` as an interim end screen. An FTF results screen replaces it in M4.
  - Built: `SuppressVanillaLives` drops `CLoseLifeEvent` before `HandleLifeLoseEvent` during an FTF match, so vanilla lives never fall.
- Spectating: vanilla has **crane mode**, a free-moving bird's-eye camera that turns off interaction. See `KM/CIsCraneMode`, `Kitchen.Common/Kitchen/PlayerCraneMovementComponent.cs`, `RM/SetCraneStatus.cs` (toggles `CIsInteractor` and the player view) and `ActivateCraneModeViaPing.cs`. It is night-only. Patch `SetCraneStatus` so `CFtfSpectator` players are forced into crane mode during the day as well. The camera target group (`ViewBoundsMaintainer`) must not frame spectators. Online clients each have their own camera, so this works online first.

---

## 7. Vanilla appliances and cards: kept or removed

The full list has to come from runtime GameData (IDs and names for modded content can't be read reliably from the decomp alone). Proposed method:
- **FTF DevTools dump**: a dev-only KitchenLib DevUI panel (`KitchenLib/KitchenLib.DevUI/BaseUI.cs`, `DevUIController.cs`, the same pattern as AP2's `PlateReturnDevMenu`) with one button. It goes through `GameData.Main.Get<Appliance>()`, `Get<UnlockCard>()`, `Get<Dish>()`, `Get<Decor>()` and `Get<CustomerType>()`, and writes a CSV or markdown table to `Application.persistentDataPath/FTF/dump_*.md` with these columns: ID, name, type, `IsPurchasable`/`IsPurchasableAsUpgrade`, `ShoppingTags`, price tier, properties (has `CApplianceTable`, `CApplianceChair`, `CItemProvider` with Plate, dish-washing process, `CConveyPushItems` and similar), the card's `CardType`, and the effect types. `KitchenLib/KitchenLib.DataDumper/DataDump.cs` (`GetFieldValues`) can do the reflection.
- Commit the dump result as `docs/VANILLA_INVENTORY.md`. The user marks Keep/Remove/Reskin, and the FTF `ShopBuilderFilter` and unlock pack read a list of IDs built from it.
- First-pass rules to check against the dump:
  - **Remove**: tables, chairs, bars, booths, host stand, sinks, dishwashers, dish racks, soaking sinks, any "placed at a table" item (napkins/condiment/flowers table items, `CTableModifier`), coffee table / waiting-table items, research/cabinet tech. (All cards are gone anyway.)
  - **Keep all automation and appliances** (Q-D, decided): conveyors, grabbers, mixers, AP2 appliances and so on stay. It balances itself, because everything has to fit in a 3×5 truck.
  - **Keep**: cooking, prep, storage, ingredient providers, counters, bins, extinguishers and mops, plus the dish trees for recipes of 3★ or fewer.
  - **Reskin**: plate stack → box dispenser; decor → truck paint and exterior decor.

---

## 8. Feasibility, risks and build order

| Part | Feasibility | Notes |
|---|---|---|
| Entry from HQ (CustomRestaurantSetting + fixed layout) | High | Supported KitchenLib path |
| Fixed 4-truck layout (NewFromDesign) | Medium-high | Needs prototyping: hatch features between rooms, letter placement, player bounds (`RM/EnforcePlayerBounds.cs`) |
| Setup timer + 3 s countdown | High | `STriggerStartDay` already exists |
| Single customers, volume | High | Data/parameter changes |
| Per-truck queues + weighted choice | Medium | Replace `ManageQueue`/`GroupHandleArrive` for FTF groups |
| Window serving (1-seat hatch table) | Medium-low | Table and path code is the biggest unknown |
| To-go / no dishes | Medium | Mutating global GameData; servingware other than plates |
| Per-truck money | Medium | About 19 call sites |
| Per-truck shop | Medium | Letter placement per room |
| Per-truck menu filtering (each truck's recipe only) | Low-medium | `AssignMenuRequests` patch. Still needed without cards: every truck's dish is unlocked globally |
| Removing cards | High | Built: drop `CProgressionOption` before the popup |
| FTF launch + save area outside HQ | Medium (unverified) | R1 resolved: garage-door exit to a parking-lot lobby (section 1b). Option A built (lot room, fence, paint, camera follow, host-driven open door); needs an in-game check. Saves still R2 |
| Reputation, elimination, win | High | Own components; just suppress vanilla lives |
| Spectating (crane mode by day) | Medium | Camera framing, online views |
| Recipe table in the lot + recipe uniqueness | Medium | Custom appliance + choice UI |
| Decor → approachability/patience | Medium | Own scoring; needs decor reskins |
| Online sync of per-truck HUD | Medium | Needs custom views; host-authoritative ECS helps |

**Biggest risks**
1. Table and pathing code rejecting a seat that is outside the truck room (hatch). Prototype this first.
2. Every system that assumes **one** restaurant: `SMoney`, `SQueueMarker`/`CQueue`, `CFrontDoorMarker`, `SKitchenParameters`, global `CMenuItem`. Each one needs a patch, and a missed one leaks between trucks.
3. GameData mutation (plates) leaking into normal runs when you go back to HQ in the same session.
4. Breakage with other mods and game updates: Harmony prefixes on core systems (`AssignMenuRequests`, `StartNewDay`, `UpdateQueuePatience`).
5. Saves and autosave: `StartNewDay` does `Persistence.FullWorld.Save` each morning. All FTF components must be serializable (they are `IModComponent`). Q-E decided: FTF matches **can** be saved and reloaded, but FTF saves are kept apart from normal saves and browsed in a dedicated area outside HQ. How vanilla save slots are chosen and listed is not researched yet (R2).
6. RoT dependency for more than 4 players, plus the camera when 4 trucks are spread out (ViewBoundsMaintainer framing all players).

### Milestones

Legend: **Built** = in `src/` and compiles cleanly, not yet tested in game. **Planned** = not started.

Until M1 exists, an FTF match is any run started while **FTF Features → "Next run is an FTF match (dev)"** is on (locked into the run with ModCommon's run lock, `src/FTFFeatures.cs`). Every FTF system checks `FTFFeatures.IsMatch`.

| # | Milestone | Status | Contents |
|---|---|---|---|
| M0a | Foundations | **Built** | Project scaffold, run lock with the dev match toggle, `FtfConfig` (all numbers in KitchenLib's preference file `tic.foodtruckfrenzy.config`), DevUI tab "Food Truck Frenzy" |
| M0b | Match state and reputation rules | **Built** | `SFtfMatch`, one `CFtfTruck` + `CFtfReputation` entity per truck (count from config, 2–4). Served (+1, cap 100) and walk-away events (Q-B: −10 and move to another live truck, then −5 and leave) applied to trucks and `CFtfCustomer`. Elimination at 0. Match ends at once when one truck is left (Q-C), interim vanilla game-over screen. Vanilla lives suppressed. Testable now only through the dev tab's buttons |
| M0c | No cards | **Built** | `RemoveCardOptions` drops every card option before the popup |
| M0d | To-go serving, data side | **Built** | Every item's `DirtiesTo` cleared during an FTF match and restored on leaving it, so nothing dirty comes back. No to-go box art yet |
| M0e | Recipe pool | **Built** | `RecipePool`: vanilla `DishType.Base` dishes, unlockable, 1..3 stars, not modded (`GDOUtils`), not the rotating seasonal dish. Listed by the dev tab. The vanilla seasonal list is empty until the dump confirms it |
| M0f | GameData dump | Planned | DevUI dump of appliances, dishes, customer types → `docs/VANILLA_INVENTORY.md`, user marks Remove/Reskin (automation stays, Q-D). Confirms the 3★ field and the seasonal dishes |
| M1 | Shell and entry | In progress | Fixed match layout: lot + 2–4 truck rooms (3×5) with hatches. FTF `CustomRestaurantSetting` forcing it, plain customers only (Q-L). **Entry (section 1b):** built, not checked in game: a parking-lot room appended to the HQ floorplan outside the loading bay's roll-up door (option A, `src/Lobby/ParkingLot.cs`), with asphalt, bay lines, arrows and a blocking chain-link fence (`ParkingLotView.cs`), camera bounds that follow players into it, and the roll-up door wall opened for everyone whenever the host runs FTF (`GarageDoor.cs`, `ShutterProbe.cs`, plus HQ door/exterior logs). Still planned: a ready pad there that starts the FTF run, replacing the dev toggle; walking back in returns to HQ |
| M2 | Window prototype | Planned | Serving hatch; the front-of-line customer is "seated" for mechanics only (Q-H), standing beside the truck, eating time 0, leaves on receiving food, next steps up. Fires `CFtfServedEvent`. Single customers. Fallback if vanilla tables reject the seat: FTF's own front-customer order flow |
| M3 | Trucks in the world | Planned | Truck ↔ room mapping, per-truck queues and patience, weighted truck choice (decor × line length), walk-aways fire `CFtfWalkAwayEvent` and `CFtfLeaving` customers leave, per-truck menu filter (`AssignMenuRequests`), volume = base × live trucks |
| M4 | Health and end | Planned | Rep HUD: own and opponents' rep and queue length, not money (Q-J). Eliminated players spectate (crane mode by day), queue redistribution, FTF results screen instead of vanilla game over |
| M5 | Phases | Planned | Setup timer (host-chosen 1/2/3/5 min), per-truck ready pads (Q-G), 3-second countdown, vanilla early start blocked |
| M6 | Economy | Planned | Per-truck money and shop, letters inside each truck, removal list from M0f applied to the shop |
| M7 | Lobby | Planned | Recipe table with no repeats (pool from M0e), even-split start zones, each truck set up with its dish's vanilla starting items + a basic kit of counter, hob and bin (Q-M), to-go box art |
| M8 | Saves | Planned | FTF saves kept apart from normal saves, browsed in the area outside HQ (Q-E, R2) |
| M9 | Decor | Planned | Paint jobs and exterior decor → approachability and patience |

---

## Decisions (answers to the open design questions)

- **Cards**: removed from the game mode entirely for now. See "Future: cards".
- **Q-A** Card pick vs. setup timer: moot, no cards.
- **Q-B** A customer whose queue patience runs out at their first truck costs that truck **10 rep** and walks to another truck, which gives them a **fresh patience bar**. If patience runs out at the second truck, it loses **5 rep** and the customer leaves, even if more trucks remain.
- **Q-C** When only one truck is left mid-day, the match **ends immediately**.
- **Q-D** **Keep all automation and appliances.** It balances itself: everything has to fit in the truck.
- **Q-E** FTF matches **can be saved and reloaded**. FTF saves are managed separately from normal saves, with a dedicated save-viewing area **outside the HQ**, where FTF games are normally launched.
- **Q-F** The parking-lot lobby (the pre-match night of the run) is fine.
- **Q-G** Readiness: a dedicated area to stand in, outside the HQ, like how a run is started inside HQ today.
- **Q-H** All food is served in **to-go containers**. The customer at the front of a truck's line is "seated" for game mechanics only, not visually. When they get their food they leave at once and the next customer steps up to the side of the truck.
- **Q-I** Main courses only for now.
- **Q-J** Teams see each other's **rep and queue lengths**, not money.
- **Q-K** Vanilla dishes rated **3 stars or fewer**. No seasonal or modded dishes.
- **Q-L** Plain customers only: no cats, no event customers.
- **Q-M** Each dish's **vanilla starting items** plus a fixed basic truck kit: **counter, hob, bin**.

## Future: cards

Notes only. Nothing to decide now.

- Table-related cards (for example table mess) would be removed.
- The card list needs heavy editing: many cards don't map 1:1 onto food trucks.
- A card applies only to the truck that picked it. Some cards would be issued globally.
- Recipe cards (a new side or topping) are per truck, so the same offer means something different for each truck. For example, a choice between "new side dish" and the debuff that hides process progress.
- Research for this is kept in section 3 ("Dish and difficulty cards").

## New questions and risks

- **R1 Launch area outside HQ. Resolved.** The user chose not to reuse the garage space: the HQ's big roll-up door (loading bay, outer -x wall; not the `GarageDoor` layout feature, which is the glass door to the workshop) is rolled up and leads out to a parking-lot lobby. Research, options and the first built piece are in section 1b. Remaining unknown: which GameObject the shutter is (one in-game load with the `[FTF] Shutter probe` log).
- **R2 Separate FTF saves.** How vanilla picks and lists save slots (`Kitchen.Persistence`) is not researched. Needed before M8.
- **R3 Interim behaviour.** While the dev toggle is on, the vanilla shared queue still runs and its walk-outs cost nothing (lives are suppressed but per-truck walk-aways don't exist yet), so a dev match can't be lost by playing. That is expected until M3.
- **R4 To-go GameData mutation.** `DirtiesTo` is restored when no FTF match is loaded. If the game crashes mid-match nothing is saved wrongly (GameData isn't saved), but mods that read `DirtiesTo` (AP2's Plate Return, Garbage Disposal) see no dirty plates during FTF, which is intended.
- **R5 Card removal side effects.** Dropping every `CProgressionOption` also drops any option another mod deals at night during an FTF match. Fine for now; revisit with "Future: cards".

