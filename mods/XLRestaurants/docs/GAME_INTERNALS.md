# XLR game internals

Notes from reading the decompiled game (Kitchen.Common, Kitchen.FranchiseMode, Kitchen.RestaurantMode, Kitchen.Layouts, SteamNetworking, PhotonNetworking) and KitchenLib. Types are in namespace `Kitchen` unless stated.

## 8 players

### What caps the game at 4

| Where | What | XLR |
| --- | --- | --- |
| `PlayerManager.MaxPlayers` (readonly instance field, `= 4`) | Only read by private `GetLeastUnusedIndex`, which hands out `CPlayer.Index` for new players. `-1` means "no room", and `GetPlayer` refuses the join | Prefix on `GetLeastUnusedIndex` writes the field by reflection (readonly instance fields are writable through `FieldInfo.SetValue` and aren't constant-folded) |
| `PlayerInfoManager.EnsureCorrectModules` | `JoinPrompt.SetVisible(PlayerModules.Count < 4)` | Transpiler swaps the `4` that follows `get_Count` for `PlayerLimit.Current` |
| `PlayerInfoManager.ArrangeModules` | `(PlayerModules.Count < 4 ? 1 : 0)` row width for the join prompt | Same transpiler |
| `SteamNetworkService.CreateNewLobby` | `SteamMatchmaking.CreateLobbyAsync(4)` | Prefix on private async `SetLobbyJoinCode(Lobby, string)` sets `lobby.MaxMembers = 8`. A prefix on an async method runs when it is called, before its first await |
| `PhotonNetworkService.CreateNewLobby` | `new RoomOptions { MaxPlayers = 4 }` inside a lambda passed to `ChangeLobby` | Prefix on `Photon.Realtime.LoadBalancingClient.OpCreateRoom(EnterRoomParams)` sets `RoomOptions.MaxPlayers = 8`. Simpler and sturdier than transpiling the compiler-generated lambda/state machine. PlateUp only creates rooms there |
| `CreateBedrooms` (Kitchen.FranchiseMode) | `for (i < 4)` over `LobbyPositionAnchors.Bedrooms` (4 positions at x=10, z=6/3/0/-3). Creates bed, outfit station, occupation indicator, a `CPlayerSpawnLocation` per index, and positions players 0-3 | `ExtraHQSpawns` (a `FranchiseFirstFrameSystem`) adds spawn markers for index 4-7 at bedroom `(i-4)` + (-1, 0, -1) and moves those players there. Players 5-8 share a bedroom, which `BunkBeds` converts (see below) |
| `MoveUnplacedPlayers` | Uses the marker whose `Index` matches, else the `Index == -1` marker, else the origin | Covered by the extra markers |
| `Player.PickOptimalColour` | 4 hues | Left alone: players pick colours in the lobby |
| `CreateLayoutSlots` | `Mathf.Min(4, 2 + CUpgradeExtraLayout count)` map slots | Not player related. See XL restaurants |

Not capped: the restaurant start (`MovePlayersToStartRestaurant` adds one `Index = -1` marker at the front door, used by every player).

### HQ bedrooms and bunk beds

- Each bedroom's parts (bed, interaction proxy, outfit station, occupation indicator) carry `CBedroomPart { Room }`, `COwnedByPlayer` and `CColourByOwner`. `AssignBedrooms` sets every part's owner to the player whose `CPlayer.Index == Room`, every frame.
- Ownership is what gates use: `ChangeColour`, `SwapOutfit`, `ActivatePlayerSpecificUIIndicators` and `ManageProfileEditors` refuse a player who isn't `COwnedByPlayer.Player`.
- The bed is used through a `CInteractionProxy { Target = bed }` on the tile in front of it (`AttemptInteraction` swaps the target for the proxy's `Target`).
- XLR's `BunkBeds` (`[UpdateAfter(AssignBedrooms)]`, host preference): while a player with index `4 + r` exists, bedroom `r`'s bed is replaced by the `BunkBed` custom appliance (the bed's prefab plus a raised copy of its meshes and four posts, with the bed's properties). Replacing means `FranchiseSystem.Create` at the same spot with the same bedroom components, retargeting the proxy, and destroying the old entity (`CLinkedView` is system state, so the view goes with it). It reverts the same way. For a bunk room, it then gives all of that room's parts to whichever of its two players is closer to the bedroom anchor.

### The player limit during a run

`PlayerLimit.Current` uses the run lock when one exists (`TrackRunLock` copies it into a static each frame; the lock only exists on the host in a restaurant) and the host's preference otherwise.

Not checked in depth (look here if 8-player testing breaks): `CPlayerColour`/colour pickers, the cosmetics/outfit UI, local input device limits (`InputSource`, controller join), and anything that indexes a fixed array by `CPlayer.Index`. A grep for `Count < 4`, `== 4`, `[4]` and `MaxPlayers` found nothing else player related.

### Difficulty by player count (`DifficultyHelpers`)

| Method | 1 | 2 | 3 | 4+ |
| --- | --- | --- | --- | --- |
| `CustomerPlayersRateModifier` | 0.8 | 1 | 1.25 | 1.5 |
| `PatiencePlayerCountModifier` | 0.65 | 1 | 1.1 | flat |
| `FireSpreadModifier`, `MoneyRewardPlayerModifier` | | | | flat |

XLR postfixes only `CustomerPlayersRateModifier`: `1.5 + 0.25 * (n - 4)` for `n > 4` (8 players: 2.5).

## Follow camera

- `GameCreator` owns a `CinemachineVirtualCamera` with a `CinemachineFramingTransposer` (DollyThenZoom, min/max distance 30/40, FOV 10-25) framing a `CinemachineTargetGroup`.
- `GameCreator.CreateGameWorld` passes `new ViewBoundsMaintainer(TargetGroup)` to `RouterManager`. The maintainer copies the group's starting targets into `DefaultTargets`, and `Update(view, MaintainInViewData)` keeps `Targets`, a list of the views with `CMaintainInView` (the restaurant bounds). It writes `TargetGroup.m_Targets` only when a view changes.
- `PlayerView` has `private bool IsMyPlayer`, set in `UpdateData` from `view_data.InputSource == InputSourceIdentifier.Identifier`. True for every player whose input comes from this machine, so it covers local co-op and each online client.
- `GameInfo.CurrentScene` (`SceneType.Kitchen` in a restaurant) is set on clients too.
- Zoom-out cap: with DollyThenZoom the visible height at full zoom-out is about `2 * 40 * tan(25/2)` = 17.7 units, enough for a vanilla floor but not an XL one (2x). XLR raises the max distance to 90 (about 2.25x) and keeps the vanilla max FOV 25 whenever `GameInfo.CurrentScene == Kitchen`, and puts 40 back elsewhere. An earlier version raised the FOV to 50 instead: the wide-angle perspective showed the black void past the back wall and drew walls tall, so zoom out by distance only. The vcam lens far clip is raised to at least 300 in restaurants so the floor still draws from 90 away. The transposer only zooms out as far as the target group needs, so vanilla-size restaurants frame as before. The transposer is found via `GameCreator.CinemachineCamera` (private, reflection) `.GetCinemachineComponent<CinemachineFramingTransposer>()`.
- XLR finds the target group from the `ViewBoundsMaintainer` constructor patch, or falls back to `Session.GameCreator`'s private `TargetGroup` and `RouterManager`'s private `ViewBoundsMaintainer`. It logs its state (`[XLR] Follow camera: following N local player(s)` / `waiting for local players` / `bird's-eye` / `off (...)`) on each change, so `Player.log` shows why it isn't following.
- The driver is ticked by `FollowCameraSystem` (a `GenericSystemBase, IModSystem`), not a MonoBehaviour. A `DontDestroyOnLoad` GameObject created in `Mod.OnPostActivate` never got `LateUpdate` (activation runs before the boot scene and input system are up; `Player.log` shows `PostActivate` before `<RI> Initializing input.`), so the old driver never ran and never logged. Systems run in `Update`, before Cinemachine reads `m_Targets` in `LateUpdate`. `[XLR] Follow camera driver started (...)` is logged once on the first tick; the state line repeats every 30 s as well as on change.
- **Crane (advanced build) mode swaps the player view.** Vanilla destroys the local player's `PlayerView` and creates a new one (`PlayerCraneMovementComponent`) when switching in or out, so the followed transform goes null for a frame or more. Restoring the vanilla targets then (the old behaviour, until the next 0.5 s rescan) zoomed out to the whole restaurant for a moment. The driver now rescans at once and, for up to 1.5 s, frames an anchor at the players' last midpoint until the new view is found (playtest 2026-12-03).

### Input and rebinding (`Controllers.dll`)

- Each local player gets an `InputActionMap` from `Controllers.Maps.NewKeyboard()` or `NewGamepad(bool)` (via `InputSource.ActionMaps` factories when a device joins). Actions are looked up by name (`Controllers.Controls` string constants).
- Rebinding: `ControlRebindElement.Setup` adds one `RemapElement` row per action via the public `AddRebindOption(localisation_key, action_name)`. A row calls `InputSource.RequestRebinding(player, action_name, ...)`, which does `map.FindAction(action_name)` and `Maps.PerformRebinding` (Unity interactive rebinding, filtered to the player's device). Overrides are saved per profile by `Maps.SaveBindingOverridesAsJson`, which walks every action in the map, and loaded by `FindAction(name)?.ApplyBindingOverride`.
- So a modded action needs no special support: XLR postfixes `NewKeyboard`/`NewGamepad` to add `XLRBirdsEye` (`<Keyboard>/f6`, `<Gamepad>/select`), postfixes `ControlRebindElement.Setup` to add its row, and reads `action.triggered` from each local player's map (`BaseInputSource.Players`, protected, by reflection). Maps made before the mod loaded get the action added on first read (disable, add, re-enable). KitchenLib has no keybind API.
- Vanilla gamepad bindings (`Maps.NewGamepad`): face buttons = Interact1-4 and MenuSelect/Cancel (layout-dependent), right/left trigger = Interact1/2, left shoulder = StopMoving, left stick and d-pad = Movement and MenuUp/Down/Left/Right, start = MenuTrigger (pause). Unbound: select, right shoulder, both stick clicks, right stick. "Ping" is Interact4 (`InputState.SecondaryAction2`); advanced build (crane) mode toggles by holding it 0.3 s (`ActivateCraneModeViaPing`, needs `CUpgradeAdvancedBuildMode`). No code reads gamepad buttons directly outside the action map. XLR's bird's-eye uses `<Gamepad>/select`.
- `GlobalLocalisation[key]` returns the key itself (with a warning) when missing, so XLR adds its label to `GlobalLocalisation.Text`.

## XL restaurants

### How the HQ offers layouts

1. Unlocked layouts are entities with `CLayoutUpgrade { LayoutID }`.
2. `CreateLayoutSlots` puts `min(4, 2 + count(CUpgradeExtraLayout))` pedestals (`CLayoutSlot`) at 4 fixed office positions.
3. `HandleLayoutRequests` fills each slot: `new LayoutSeed(random, layoutIds)` then `LayoutSeed.GenerateMap(em, setting)`. `GenerateMap` picks the `LayoutProfile`, then inside `FixedSeedContext(FixedSeed, 98234234)` draws an int seed and calls `CreateLayoutHelper.ConstructLayout(em, profile, setting, seed)` (`profile.Graph.Build(seed + i)` then `LayoutDecorator`, up to `MapAttemptsMax` = 100 tries). The map item gets `CItemLayoutMap { Layout }` and `CSetting { RestaurantSetting, FixedSeed }`.
4. `BeginRestaurant` adds `CSceneChangeData`/`SSceneData` to the chosen map's layout entity. `ClearScene` keeps it, and `CreateNewKitchen` turns it into the restaurant's `SLayout`/`SKitchenLayout` singleton, which is saved with the run. So a component on the layout entity reaches the restaurant.

### How seeded runs pick a layout

- The seed is a string of up to 8 characters (`Seed`, charset `a-z1-9`). Typing one at the seed indicator sets `CSeededRunInfo { FixedSeed, IsSeedOverride = true }`.
- `SetSeededRunOverride` then hides the normal start pedestal and fills the seeded pedestal (`SSeededLayoutPedestal`) with `new LayoutSeed(seed).GenerateMap(...)`. That constructor sets `LayoutID` from the seed alone (`FixedSeedContext(seed, 5078598)` → `AssetReference.FixedRunLayout.Random()`; the pool is Basic/Diner/Extended/Huge variants). It regenerates only if the held map's `CSetting.FixedSeed` or setting differ.
- So layout and floor plan are a pure function of (seed, setting). Seeds can't carry an extra flag: every 8-character string is already a valid vanilla seed.

### What XLR does

- **No new GameDataObjects.** An XL map is a vanilla layout ID plus a flag. `XLLayouts.ConstructXL` copies `ConstructLayout` but runs `Scale2x` on the blueprint between `Graph.Build` and the decorator: each tile becomes a 2x2 block of the same room. A feature on the edge between two neighbouring tiles now has a 2-tile edge: doors (all door types, including the front door) use the first half, hatches both halves. This works for texture-driven graphs too, which a node-by-node graph copy couldn't scale. The decorator places the profile's usual tables and appliances in the larger rooms.
- **Choosing:** `GenerateMapPatch` tags every generated map item with `CXLRMapInfo { LayoutID, XL }`. `ToggleXLMap` (an `InteractionSystem` in the HQ, Act on anything whose `CItemHolder` holds a tagged map) rebuilds that map at the other size: it makes `new LayoutSeed(CSetting.FixedSeed)`, writes the stored `LayoutID` into its backing field, and calls `GenerateMap` with `XLLayouts.Requested` set, which `ConstructLayoutPatch` turns into `ConstructXL`. It keeps the private `HandleLayoutRequests.CClearOnLayoutRequest` tag (so rerolls still clear it) and `CHome`, and destroys the old map item and its layout entity. Every slot thus offers both sizes, whatever the player count, without adding pedestals (the office has no known free tiles for more).
- **Seeded XL:** the same toggle works on the seeded pedestal. The XL map keeps the seed and setting, so `SetSeededRunOverride` leaves it alone, and the result is deterministic: (seed, setting, XL) always gives the same restaurant, because the layout ID comes from the seed and the build seed from `FixedSeedContext(seed, 98234234)` exactly as vanilla. Players share "seed + XL".
- **Marking the run:** `ConstructXL` adds `CXLRXLLayout` to the layout entity, which becomes the saved `SLayout` singleton. `XLLayouts.IsXLRun` checks for `CXLRXLLayout` + `SLayout`.
- **Camera bounds** need no change: `CreateNewKitchen` puts four `CMaintainInView` markers at the corners of the layout `CBounds` (plus a margin, more at the front), and `ExpandBoundsAtNight` adds four wider ones outside day time. They follow the XL bounds automatically. What stopped the whole XL floor fitting was the transposer's zoom-out cap (distance 40, FOV 25); see Follow camera.
- **Outdoor ground:** the grass/backdrop is not a scene object. Each `RestaurantSetting.Decorators` entry with a `Ground` appliance (`CountrysideDecorator`, `FarmDecorator`, `BanquetDecorator` at (0, 0); `WitchDecorator` at the layout min corner) places that one fixed-size prefab as a `CLayoutAppliancePlacement`. It is sized for vanilla layouts, so XL ran into black void past it. `XLLayouts.ExtendGround` adds copies of each ground placement shifted by (XL edge - vanilla edge) on each axis, i.e. lined up with each XL corner, each 0.01 lower than the last to avoid z-fighting. Scatters (trees, rocks), the movement blockers, the cobblestone path and the front border are all placed relative to the blueprint bounds, so they already follow the XL size.

## More blueprints

- `CreateShopRequests` on normal days: `count = max(1, DifficultyHelpers.TotalShopCount(day) - sum(CRemovesShopBlueprint.Count))`, with `TotalShopCount` a flat 5. Every 5th day it builds the decoration shop (8 decor minus negative `CRemovesShopBlueprint` counts, 2 special event, 6 decor shops) and never calls `TotalShopCount`.
- A `CRemovesShopBlueprint { Count = -1 }` entity would also add a decor blueprint on decoration days, so XLR postfixes `TotalShopCount` instead: +1 while `MoreBlueprintsPatch.Enabled`, which `TrackRunLock` sets each frame from the run lock (More Blueprints on) and `IsXLRun`. Decoration days are unchanged.
