# First-person camera mod: design study

Status: **stages 0-4 built and verified in game (stage 5, the minimap, deliberately not built)** as `plateup/mods/ChefsEyeView/` (Chef's Eye View, working name). See "Stage 0/1 results" at the end, and the mod's `docs/GAME_INTERNALS.md` for the measurements. The rest of this study was written before the build; where the results answer an UNVERIFIED item, the answer is in that section. Written 2026-11-25 from the decompiled game (`Kitchen.Common`, `KitchenMode`, `Kitchen.RestaurantMode`, `Kitchen.FranchiseMode`, `Controllers`, `KitchenLib`), the RoT follow camera, ARM's Order Display, the TestHarness Phase 0 screenshots and a short web search. Code citations are `Assembly/Namespace/File.cs` in the decompile. Anything not backed by code is marked **UNVERIFIED** with the experiment that settles it.

## Verdict

- **Feasible: yes.** The camera, your own chef's movement and your chef's facing are all decided on your machine. The host takes your chef's position and rotation from your client (`PlayerView.HasStateUpdate` → `UpdatePlayerView` writes them into `CPosition`).
- **Client-only: yes, with one non-obvious requirement.** The host uses the raw stick vector you send it as a **world-space** direction when it picks what Grab/Act hits (`AttemptInteraction`). Vanilla gets away with this because its camera never yaws. A first-person client must therefore rewrite the movement vector it sends, or interactions go to the wrong tile. That is a small client patch (`InputSource.SetInputUpdate`). The mod adds no GameDataObjects, ECS components or view types, so nothing new crosses the network. The host and other players only see your chef turn to where you look and walk sideways or backwards. It is UNVERIFIED whether joining a host needs matching mod lists (see Risks).
- **Is it worth it?** As a toggle, a party novelty and a "front-of-house" co-op role, yes. As the main way to play a full solo run past the first few days, probably not. Top-down PlateUp is a game about watching the whole restaurant at once. First person takes that away by design, and no HUD fully gives it back. Be honest with players about this: it is a handicap mode.
- **The recommended experience:**
  - First person **during service only**. The view blends to top-down automatically for prep/night, crane mode, the HQ, menus, and any machine with more than one local player.
  - WASD/left stick moves relative to where you look; mouse/right stick looks.
  - Your chef always faces your look direction. The tile you will hit is marked on the floor.
  - A **hold-to-peek** button shows the vanilla (or RoT) overhead view while held.
  - A **ticket rail** HUD lists every table's order, patience and direction, plus the queue and fires. It is built entirely from data your client already has.
  - Vanilla indicators are turned to face the first-person camera.
- **Cost to the smallest useful version:** about 2-3 days for stage 1 (head camera, view-relative movement, correct targeting, toggle). About 2-3 weeks for the full set in stages 1-5.

---

## 1. Is it really client-side only?

### 1.1 How the camera works

- `Kitchen.Common/Kitchen/GameCreator.cs` (MonoBehaviour in the boot scene, kept for the whole session) owns a `CinemachineVirtualCamera` and a `CinemachineTargetGroup`. `PerformInitialSetup` adds the framing transposer:
  ```csharp
  cinemachineFramingTransposer.m_AdjustmentMode = CinemachineFramingTransposer.AdjustmentMode.DollyThenZoom;
  cinemachineFramingTransposer.m_MinimumDistance = 30f;
  cinemachineFramingTransposer.m_MaximumDistance = 40f;
  cinemachineFramingTransposer.m_MinimumFOV = 10f;
  cinemachineFramingTransposer.m_MaximumFOV = 25f;
  ```
  The vcam's rotation (the top-down pitch, yaw 0) is serialized in the scene, not set in code. UNVERIFIED: the exact pitch and the `CinemachineBrain` settings (default blend, update method). Settle it by logging `vcam.transform.rotation.eulerAngles`, `brain.m_DefaultBlend` and `brain.m_UpdateMethod` once. The screenshots show the restaurant square-on from the south, so yaw is 0.
- `GameCreator.CreateGameWorld` hands `new ViewBoundsMaintainer(TargetGroup)` to `RouterManager`. `ViewBoundsMaintainer.Update` keeps the target group equal to the views carrying `CMaintainInView`: the restaurant's four corner markers from `CreateNewKitchen`, plus four wider ones from `ExpandBoundsAtNight` at night. The HQ uses `CreateFranchise`'s markers. Each scene uses the same rig with different targets. RoT's `GAME_INTERNALS.md` ("Follow camera") documents the same.
- `GameCreator` also holds a separate orthographic `UICamera`. Screen-space UI and "world-to-screen" indicators are drawn on it (section 3).
- **Local co-op:** one `Camera.main` for the whole screen. There is no split-screen code anywhere.
- **What the host knows about a client's camera: nothing.** No view data or response type carries a camera pose. `PlayerView.ResponseData` is only `Position` and `Rotation` of the chef (`Kitchen.Common/Kitchen/PlayerView.cs`). The bounds markers are host entities, but each client's Cinemachine applies them locally.

### 1.2 Where movement and facing are decided

The client is authoritative for its own chef's movement:

- `PlayerView.Update` calls `PlayerMovementComp.UpdateMovement(IsMyPlayer, ...)` every frame. `IsMyPlayer` is `view_data.InputSource == InputSourceIdentifier.Identifier`, so it is true for every player whose input comes from this machine.
- `Kitchen.Common/Kitchen/PlayerWalkingComponent.cs` `UpdateMovement` reads the local input directly and maps it **through `Camera.main`**:
  ```csharp
  (Vector3 camera_up, Vector3 camera_right) cameraVectors = PlayerMovementComponent.GetCameraVectors();
  ...
  if (is_my_player && InputSourceIdentifier.DefaultInputSource != null && InputSourceIdentifier.DefaultInputSource.GetCurrentInputData(player_id, out var input_state) && !inputs.IsCaptured)
  {
      MovementVector = item * input_state.Movement.y + item2 * input_state.Movement.x;
  ```
  `PlayerMovementComponent.GetCameraVectors` projects `Camera.main.transform.forward/right` onto the ground plane. **Vanilla movement is already camera-relative.** Rotate `Camera.main` and the stick follows the view with no patch.
- Facing comes from movement. The chef turns toward the stick at `RotationSpeed = 1080` deg/s and only pushes forward once it is roughly lined up:
  ```csharp
  RootTransform.rotation = Quaternion.RotateTowards(RootTransform.rotation, to, RotationSpeed * speed_factor * Time.deltaTime);
  if (MovementVector.magnitude > MovementDeadzone && !flag && Vector3.Angle(RootTransform.forward, MovementVector) < MaximumFacingSpread)
  {   ... Vector3 force = RootTransform.forward * (num * Time.deltaTime); ... Rigidbody.AddForce(force);
  ```
  `MaximumFacingSpread = 60`. So vanilla has **no strafing**: force is always along the chef's forward. Holding StopMoving (`flag`) turns the chef without moving. That is the only way to face a direction without walking.
- The client then reports the result. `PlayerView.HasStateUpdate` (only `if (IsMyPlayer)`) sends `Position = PlayerMovementComp.GetCurrentPosition()` and `Rotation = transform.localRotation`. On the host, `Kitchen.Common/Kitchen/UpdatePlayerView.cs` copies them in:
  ```csharp
  pos.Position = CS_0024_003C_003E8__locals0.result.Position;
  pos.Rotation = CS_0024_003C_003E8__locals0.result.Rotation;
  ```
  The host never validates them. **Facing is whatever the client says.**

### 1.3 The catch: interaction targeting uses the raw stick in world axes

`Kitchen.Common/Kitchen/AttemptInteraction.cs`, host side:

```csharp
float3 @float = math.normalizesafe(new float3(input.State.Movement.x, 0f, input.State.Movement.y), math.mul(player_position.Rotation, new float3(0f, 0f, 1f)));
float3 float2 = new float3(player_position.Position) + @float * interactor.InteractionOffset;
```

- The target point is `position + direction * 0.7`. `InteractionOffset` and `InteractionRadius` are both 0.7 (`Kitchen.Common/Kitchen/Player.cs`).
- The direction is the **stick vector taken as world x/z** while the stick is deflected. Otherwise it falls back to the facing (`CPosition.Rotation`).
- The nearest `CIsInteractive` entity within the radius wins, filtered by `TileManager.CanReach`. Nothing uses colliders or rays.

In vanilla, "stick up" means world +z because the camera never yaws. In first person, stick-up means "where I'm looking". Unless the client rewrites the vector, a moving first-person player grabs from the wrong tile.

How the stick gets to the host:

1. `Controllers/Controllers/InputSource.cs` `Update` builds an `InputState` per local player with `GetData`.
2. It stores that raw state as `PlayerData.InputState`, which `GetCurrentInputData` returns (and local movement reads).
3. It passes the state to `SetInputUpdate(player_id, act_hold_mode, state)`. That raises `OnInputUpdate` only if the state changed or 3 s passed:
   ```csharp
   if (!StateCache.TryGetValue(player_id, out var value) || !(realtimeSinceStartup - value.Time < 3f) || !(state == value.State))
   ```
4. `RouterManager.InputSourceOnInputUpdate` then broadcasts it as `UserInputUpdate`, which becomes the host's `CInputData`.

**Prefixing `InputSource.SetInputUpdate` and rewriting `state.Movement` changes exactly what the host sees, and nothing the local client reads.** The change must go there, before the cache: if you hold W and turn the mouse, the raw state doesn't change, and a later patch point would send nothing for up to 3 s.

What `Movement` is read for (grep of `.Movement` across all decompiled assemblies):
- `AttemptInteraction` (host targeting).
- `PlayerWalkingComponent` / `PlayerCraneMovementComponent` (local movement, and prediction of other players' chefs from `PlayerView.ViewData.Inputs`).

Nothing else. Not decompiled: `Assembly-CSharp`, `Kitchen.Networking`, `Kitchen.TutorialMode` and a few others. UNVERIFIED that none of them reads it. Settle it with a `grep` after decompiling them.

### 1.4 What should the host see as movement and facing?

The rule: **in first person the target is always "the tile in front of where I'm looking".** To get that:

- The chef's body yaw is set to the camera yaw every frame (patched `UpdateMovement`, section 7). The reported `Rotation` is then the look direction, which is the host's fallback direction.
- The `Movement` sent to the host becomes `lookForwardXZ * |stick|`. That is the look direction scaled by how far the stick is pushed, and zero when it is released. `AttemptInteraction` normalises the vector, so it then always targets along the look direction, moving or not.

Side effects on other machines:
- Other clients predict your chef from `ViewData.Inputs.State.Movement` and their own camera. They push it "forward" while you actually strafe.
- But remote chefs are snapped toward the reported pose every update by `RubberBandInterpolator.GetUpdate` (`Lerp(current, Value, 0.5f)`, or a jump if more than 0.5 apart). The wrong prediction is corrected within a frame or two.
- Remote walking animation needs `IsMoving`, which needs the movement vector within 60 deg of the chef's forward. "Look direction" satisfies that.
- The alternative is to send the true world-rotated movement vector. That keeps prediction exact, but strafe-while-grabbing then targets sideways, and remote animation flickers during strafes. Rejected, but cheap to switch: it is one line in the same prefix.
- Observers who are themselves in first person would predict your chef through *their* yawed camera. The mod must make `GetCameraVectors` return world axes when the call is for a chef that isn't one of this machine's (section 7).

Diagonals: with a continuous yaw, a target point at 45 deg is about equally far from the orthogonal and diagonal neighbours. Offer **facing snap**: the transmitted body yaw snaps to the nearest 45 deg with a few degrees of hysteresis, while the camera stays free. Default: on for gamepad, off for mouse. UNVERIFIED which feels better (human test).

### 1.5 Coexistence with RoT's follow camera

RoT only rewrites `TargetGroup.m_Targets` and the transposer's distance/FOV caps (`RestaurantsOfTexas/src/FollowCamera/FollowCamera.cs`). A first-person **second virtual camera with a higher `Priority`** wins the Cinemachine brain whatever RoT does. Dropping its priority (toggle off, peek, night) hands control back to whatever RoT or vanilla is doing, with a brain blend in between. There is no code dependency and no ordering issue. RoT's bird's-eye key (F6 / Select) keeps working underneath. The peek button (section 2) makes it mostly redundant in first person.

### 1.6 Conclusion

Everything needed happens on the first-person player's machine:
- the camera;
- the input rewrite;
- the movement patch;
- body hiding;
- HUD and indicator tweaks.

What others can observe:
1. Your chef turns as you look around, including while standing still.
2. Your chef walks sideways or backwards.
3. Your chef's rotation response is sent more often (each change while looking around). Quantise the yaw to about 1 deg to keep that small.
4. Slightly more input updates while you turn with the stick held.

None of these is new information or a new message type.

---

## 2. Controls

### 2.1 The vanilla input model (`Controllers.dll`)

- Actions (`Controllers/Controllers/Controls.cs`, `Maps.Actions()`): Interact1-4, Interact1Crane, Interact2Crane, Movement (2D), StopMoving, Settings (pause), Menu Up/Down/Left/Right/Select/Cancel. `Controls.Stick2` exists as a name but no map binds it.
- `InputSource.GetData` maps them to `InputState`: `GrabAction = Interact1` (alt `Interact1Crane`), `InteractAction = Interact2` (alt `Interact2Crane`), `SecondaryAction1 = Interact3`, `SecondaryAction2 = Interact4` (ping, `InteractionType.Notify` in `AttemptInteraction`), `Movement`, `StopMoving`.
- Keyboard (`Maps.NewKeyboard`):
  - WASD and arrows move. P = Grab, O = Act, K = Interact3, L = ping, Space = StopMoving, Esc = pause.
  - `Interact1Crane = <Mouse>/leftButton`, `Interact2Crane = <Mouse>/rightButton`. `GetButtonState(..., alternate)` ORs the alternate in unless a rebindable control already uses that path. So **left click is already Grab and right click is already Act in vanilla**, in every mode, not only crane mode.
- Gamepad (`Maps.NewGamepad`):
  - Left stick and d-pad move. Face buttons are Interact1-4. Right trigger = Interact1 (Grab), left trigger = Interact2 (Act). Left shoulder = StopMoving. Start = pause.
  - Unbound: right stick, right shoulder, Select (RoT uses it for bird's-eye), both stick clicks.
- Analog: Movement is a `2DVector(mode=2)` composite on gamepad (analog) and digital on keyboard (8 directions).
- Act can be held (`InteractAction == Held` → `IsHeld`). `InputSource.SetActHoldMode` turns Act into a toggle per player (accessibility).
- Mouse in crane mode: `PlayerCraneMovementComponent.IsIssuingMouseTarget` casts a ray from `Camera.main` through the cursor to the floor plane once the mouse moves more than about 3 px. In vanilla the mouse matters only there and in menus (`Controllers/Controllers/MouseUI.cs` shows the cursor for 10 s after it moves).

### 2.2 First-person scheme

Keyboard + mouse:

| Input | Does | Source |
| --- | --- | --- |
| Mouse | Look (yaw; pitch clamped about -60..+35 deg) | new, read from `Mouse.current.delta` while the cursor is locked |
| WASD / arrows | Move relative to look, strafe included | vanilla Movement, our `UpdateMovement` |
| Left click / P | Grab | vanilla |
| Right click (hold) / O | Act | vanilla |
| L | Ping | vanilla |
| Space (hold) | Stand still (lets you look and act without drifting) | vanilla StopMoving |
| F5 | Toggle first person (rebindable) | new action |
| Tab (hold) | Peek: overhead view while held | new action |
| Q / E | Optional 90 deg snap-turn (comfort, off by default) | new actions |

Gamepad:

| Input | Does |
| --- | --- |
| Left stick | Move relative to look, strafe included |
| Right stick | Look. Yaw speed has acceleration and an outer-ring boost; inverted-Y option |
| RT / LT, face buttons | Grab / Act as vanilla |
| RB (hold) | Peek (vanilla leaves RB unbound) |
| R3 (hold 0.4 s) | Toggle first person. A hold, so a hard look doesn't flip it by accident. RoT moved its bird's-eye off R3 after a reported clash; check this one with a player |
| LB (hold) | Stand still (vanilla StopMoving) |

New actions are added the RoT way (`RestaurantsOfTexas/src/FollowCamera/BirdsEyeControl.cs`):
- postfix `Maps.NewKeyboard` / `Maps.NewGamepad`;
- add a row in `ControlRebindElement.Setup`;
- read `action.triggered` / `ReadValue` from each local player's map, reached through `BaseInputSource.Players` by reflection;
- add the action to existing maps lazily.

The look stick is a `Value`/`Vector2` action bound to `<Gamepad>/rightStick`, read per player. That supports the keyboard player and a gamepad player on different machines. Locally, first person is limited to one local player anyway (section 6).

Cursor:
- `Cursor.lockState = Locked` while first person is active.
- Unlock while any local menu or popup has input. Signals for that: `PlayerData.Lock` / `GlobalLock` on the input source, a non-empty `LocalInputSourceConsumers.Consumers`, or `PlayerView.ViewData.Inputs.IsCaptured` for popups that capture input (`CCaptureInput`).
- UNVERIFIED which signal covers the pause menu, the KitchenLib preference menus and the unlock-card popup. Test each one in game.

### 2.3 Showing what Grab/Act will hit

- **No centre crosshair.** Targeting is 2D and only reaches 0.7 tiles. A crosshair on a far table would promise an interaction that can't happen.
- Instead, draw a **floor marker at the host's target point** `position + look * 0.7`. Draw a fainter one at a quarter of that when the full point is unreachable through a wall, mirroring the `CanReach` fallback (`float2 = position + dir * 0.7 * 0.25`, radius x 0.25).
- Add a small bracket on the tile it falls in. The client can compute this exactly from its own pose. Tile edges come from rounding: tiles are at integer coordinates (`CPosition.Rounded()` is used throughout).
- The vanilla appliance highlight still shows the real target. `UpdateApplianceView` sets `InteractTarget` when any player's `CAttemptingInteraction.Result != None`, and `ApplianceView` drives the `_Highlight` shader float. It costs one network round trip on clients, and it is shared: you also see other players' targets highlighted.
- The marker and the highlight together cover "what will I hit". The marker is instant; the highlight confirms.
- Pitch should not matter for targeting. Looking down to see the counter in front of you is natural. Keep the default pitch slightly down (about -10 deg) so the floor marker and the counter in front are in view.

---

## 3. Seeing orders and customer state

### 3.1 How the game draws each piece of information

Three drawing modes exist (`Kitchen.Common/Kitchen/ViewMode.cs`: `World, Screen, WorldToScreen`):

- **World**: a GameObject in the scene, oriented for the fixed camera. Nothing in the decompile billboards: a grep for `LookAt`/`Billboard`/`FaceCamera` finds nothing.
- **Screen**: UI-camera space at fixed screen coordinates.
- **WorldToScreen**: a UI-camera object placed at `Camera.main` projection of a world point, every frame. `LocalViewRouter.MapPositionToGameSpace` → `ViewHelpers.WorldToScreen(Camera.main, pos)`:
  ```csharp
  Vector3 vector = camera.WorldToScreenPoint(position);
  return new Vector3(vector.x / (float)camera.pixelWidth, vector.y / (float)camera.pixelHeight, 0f);
  ```
  The depth `z` is thrown away. In first person, a point **behind** the camera projects to a mirrored on-screen position. That is a real bug to patch: hide the object when `z < 0`.

| Information | How it's drawn (code) | In first person | Remedy |
| --- | --- | --- | --- |
| **Order bubbles** (dishes the table wants) | World. `GroupOrderIndicator` creates a `ViewType.ItemCollectionView` entity at the table's `CPosition`. `ItemCollectionView.UpdateData` places each bubble at `SeatPosition + (0,0,-0.4)`, `y = 1.5`, laid out along world +x, and instantiates the real 3D dish prefab inside (`UpdateDrawnItem`). Hidden unless a player is within 2 tiles when `RestaurantStatus.OrdersOnlyWhenClose` is on | Above head height near a table. Hidden by tall walls, visible over short ones. The bubble backing faces south (-z): from the north it shows its back, or nothing if single-sided (UNVERIFIED). The 3D dish reads from any angle but is small across a room | Turn each bubble holder to face the camera (yaw only). Ticket rail HUD. Respect `IsHidden` |
| **Patience bar + phase icon** (thinking, ready to order, waiting, eating; drink wants) | World. `ManageCustomerIndicators` (`ViewMode.World`), at the group's position + 0.1 y. `CustomerIndicatorView`: a Shapes `Rectangle` bar, a TMP icon for `PatienceReason`, icons for patience factors, drink discs, an `IsWarning` animator below 50% | Flat panel facing the fixed camera. Edge-on or mirrored from the side/back. TMP text from behind is mirrored, as the Phase 0 mirror shot shows with a label | Face the camera. Ticket rail. Edge marker when urgent |
| **Queue** outside and its patience | World. `ManageQueueIndicator` (`ViewMode.World`) at front door + 0.5 y. The same `CustomerIndicatorView` with `PatienceReason.Queue/QueueInRain/QueueInSnow/QueueInDarkness` (`CustomerIndicatorView.UpdateView`, the `SQueueMarker` branch) | Outside, usually behind you or through the short front wall | Ticket rail "Queue" slot. Edge marker |
| **Table capacity / decoration** (prep) | WorldToScreen. `ManageTableIndicators` | Screen-sized label wherever the table projects. Behind-camera mirroring bug | Prep is top-down, so no issue. Patch the projection anyway |
| **Appliance blueprint info** (when looking at one) | WorldToScreen. `ManageApplianceIndicators` (`CBeingLookedAt`) | Card appears near what you face. Fine, perhaps large | None needed |
| **Dish choice, generic prompts, layout info, decoration, HQ contracts/seed/costume** | WorldToScreen (`ManageDishIndicators`, `ManageGenericPromptIndicators`, `ManageLayoutIndicators`, `ManageDecorationIndicators`, FranchiseMode managers) | As above. Mostly HQ and prep | Behind-camera fix only |
| **Process bars** (cook, chop, knead, burn, with a red warning) | World. `ManageItemProgressIndicators` and `ManageDurationProgressIndicators` (`ViewMode.World`). `ProgressView`: Shapes bar, TMP process icon, `WarningIndicator` when `IsBad` | Oriented for the fixed camera. Seen from the side or behind: thin or mirrored. Hob bars behind you are invisible | Face the camera. Burn-warning edge marker |
| **Fire** | `ApplianceView.ViewData.IsOnFire`, 3D effects on the appliance | Visible if in view. The VFX look at eye level is UNVERIFIED | Edge marker + ticket rail alert. The client knows every burning appliance from `ApplianceView` data |
| **Event indicators** | World (`ManageEventIndicators`) | As patience | Face the camera |
| **Items on counters, dirty plates, mess, trash** | 3D item and appliance views | Fine at eye level, often better (you see stacks from the side). Mess decals on the floor are seen at a grazing angle | None |
| **Day timer, money, day number, player bar** | Screen (`TimeDisplayView`, `MoneyDisplayView`, `DayDisplayView` on the UI camera) | Unchanged | None |
| **Popups** (unlock cards, start-day warning, game over, practice) | Screen (`CreateUnlockChoicePopup`, `CreateStartDayWarning`, ...) | Unchanged. The cursor must unlock | Cursor handling |
| **Ping** | World, `PlayerPingView`: a renderer tinted `_PlayerColour` at the target | Visible if in view | Edge marker for pings |
| **Other players** | 3D chefs | Fine | None |
| **Your own chef** | 3D | Fills the screen from inside its head | Hide its renderers (keep shadows), section 4 |

### 3.2 What the client can read (no host help needed)

The client has no ECS simulation. ARM's notes: "Clients don't run the simulation. Host systems send view data and every client ... applies it to GameObjects." But every view above exists on every client with its last `ViewData`:

- `ItemCollectionView.Data` (private) → `Items` (ItemID, `Components`, IsComplete, IsSide, SeatPosition, TablePosition, IsSatisfiedBySharer) and `IsHidden`.
- `CustomerIndicatorView.Data` (private) → `HasPatience`, `Patience`, `PatienceReason`, `IsHidden`, `IsObfuscated`, `IsActivelyDecreasing`, `Drink`, `WantsDrink`, `PatienceFactors`. The transform gives the group's position.
- `ApplianceView` data → `IsOnFire`, `ApplianceID`.
- `ProgressView.Data` → `Process`, `Progress`, `IsBad`.

A client-only HUD can build a full order list by scanning these MonoBehaviours a few times per second (`FindObjectsOfType`, the same pattern as RoT's `ScanLocalPlayers`) and reading the private fields by reflection.

Dish icons: ARM's Order Display already solved them (`AdvancedRestaurantMechanics/docs/GAME_INTERNALS.md`, "Orders"). Instantiate the prefab, call `IItemSpecificView.PerformUpdate(id, components, true)` with the **unsorted** components, then `Snapshot.RenderToTexture` with the fitted framing and `_IsAlwaysInside = 1`. The components are in the client's `ItemCollectionView` data, so the same code works client-side. **Move that icon helper into ModCommon** so ARM and this mod share it.

### 3.3 Candidate remedies

| Remedy | Verdict |
| --- | --- |
| Turn World indicators to face the camera (yaw only, in `LateUpdate` order) | **Yes.** Cheap and fixes mirrored or edge-on panels. Apply only to indicator roots (`CustomerIndicatorView`, `ProgressView`, each `ItemCollectionView` bubble holder, `PlayerPingView`), never to dish models on tables |
| Scale indicators up with distance (minimum on-screen size) | **Yes, mild.** Up to about 2x across a room. Fully constant size gets cluttered |
| Always-on-top rendering (ZTest off) for indicators | **No.** Needs per-material shader keywords on the game's own and Shapes/TMP shaders (UNVERIFIED which expose `_ZTest`). See-through-wall bubbles also confuse which table they belong to. Edge markers do that job better |
| Hide WorldToScreen indicators behind the camera | **Yes, required** (bug fix) |
| **Ticket rail** HUD (one ticket per seated group; dishes, patience bar, phase icon, bearing arrow) | **Yes. This is the main answer.** It is a real kitchen's ticket rail, so it fits the theme. ARM's Order Display is the prior art for the data and icons |
| Off-screen edge markers | **Yes, only for urgent things:** patience under a third, ready-to-order groups, fire, burn warnings, pings, queue under a third. Markers for everything are noise |
| Overhead picture-in-picture minimap (second camera at the vanilla pose into a RenderTexture) | **Later, optional.** It shows the vanilla World indicators correctly because it uses the pose they were built for. But it costs a second full render (section 4), and WorldToScreen indicators won't appear in it |
| **Hold-to-peek** overhead view | **Yes.** The most honest fallback: one button and you're playing vanilla for a second. Movement switches to vanilla top-down mapping while held |
| Audio cues | **Small, optional.** A soft bell when a group becomes ready to order and when a fire starts. Vanilla sound cues for these are UNVERIFIED (listen in a run) |

### 3.4 Recommended set

1. **In the world:** vanilla indicators turned toward you and scaled up mildly. You read the table in front of you directly.
2. **Ticket rail** across the top of the screen:
   - One ticket per seated group, sorted by lowest patience. The same rule ARM's Order Display uses; the user hasn't confirmed it yet.
   - Each ticket shows the dish icons still owed, the phase icon ("thinking", "ready to order", "waiting", "eating"), a patience bar coloured like vanilla's, and an arrow giving the table's bearing from your look direction.
   - A queue ticket on the left; fire and burn alerts on the right.
   - Tickets for groups hidden by `OrdersOnlyWhenClose` show "?" dishes, so the HUD never shows more than vanilla does.
   - The client already holds the data (3.2).
3. **Edge markers** for urgent items only.
4. **Peek** on Tab / RB for everything else.
5. **PiP minimap** only if play tests show peek isn't enough.

This keeps the information vanilla gives, does not add information vanilla hides, and keeps the screen mostly world.

---

## 4. The world in first person

### 4.1 Walls

`Kitchen.Common/Kitchen/LayoutBuilder.cs` `BuildWallBetween` chooses `Prefabs.ShortWallPrefab` for any non-hatch wall whose far side is playable as seen from the south-centred camera:

```csharp
flag = ((!(localPosition.x > 0f)) ? (!LayoutHelpers.IsOutsidePlayable(Blueprint[(tile1.x < tile2.x) ? tile1 : tile2])) : (!LayoutHelpers.IsOutsidePlayable(Blueprint[(tile1.x > tile2.x) ? tile1 : tile2])));
...
else if (flag) { original = Prefabs.ShortWallPrefab; }
```

Worked through:
- every internal wall (both sides playable) is short;
- the front exterior wall is short (the brick front with flowers in the screenshots);
- the back and side exterior walls are tall.

That is the top-down "cutaway". There is no runtime fading.

`SetIllusionWalls` is not a visual cut. It only disables colliders under `CApplianceIllusionWall` appliances:
```csharp
wall.Collider.enabled = !illusion_walls.Contains((vector, vector2)) && !illusion_walls.Contains((vector2, vector));
```

Consequence: **at eye level you'll likely see over internal walls.** That is good for awareness and odd for realism. The heights depend on the prefabs: UNVERIFIED chef eye height vs `ShortWallPrefab` height. Stage 0 settles it by logging the renderer bounds of `LayoutPrefabSet.WallPrefab`, `ShortWallPrefab`, `HatchPrefab`, the chef prefab and a counter, as ARM did for the Painting.

If short walls come out below eye level, consider an option that scales short walls to full height in first person. It would be client-only and visual-only; colliders are untouched. Default off: seeing over them is the generous choice.

### 4.2 Above and beyond the restaurant

- No ceiling. The world is a floor, walls, appliances and one ground prefab per setting decorator (RoT `GAME_INTERNALS.md`: the ground is "one fixed-size prefab", and past it is "black void").
- RoT saw that void when it widened the FOV. In first person, looking up or out over the short front wall will show the camera background: dark navy/black in the screenshots.
- Remedy: on the first-person camera only, clear to a sky colour (day blue, lerped toward dark with `GameInfo.IsPreparationTime` / the night fade). Optionally add a large far ground disc in the setting's grass colour so the horizon isn't a hard edge.
- UNVERIFIED whether the game's toon shaders support URP fog. If they do, light fog hides the ground's edge for free.

### 4.3 Lighting and night

- `TimeDisplayView` drives the global `_NightFade`, and `LayoutMapGenerator` the global `_RoomLayout` texture. Shaders darken "outside" by the layout map unless `_IsAlwaysInside`.
- That works for any camera, since it's world-space. Service happens by day, and first person is day-only by default, so night lighting rarely matters.
- Weather (`WeatherView`) is a VFX Graph effect keyed to `_RoomLayout`. How rain/snow looks at eye level is UNVERIFIED. Take a harness screenshot in a rain setting.

### 4.4 Model quality at eye level: the Phase 0 "camera" screenshots

`TestHarness/results/20261125-123827-phase0/screenshots/e4-hq-camera.png` and `e5-after-moves-camera.png` show a ground-level close-up of the red chef from behind, then the same spot empty.

What produced them:
- The harness's camera method renders `Camera.allCameras` (enabled, active) by depth into one RenderTexture (`TestHarness/src/Capture.cs` `CaptureCameras`). The last camera to clear wins.
- The camera is almost certainly the **HQ lobby mirror**, `Kitchen.Common/Kitchen/Mirror.cs`. It is the only scene camera in the decompiled code besides the main and UI cameras:
  ```csharp
  if (Target == null) { Camera.enabled = true; Target = Handle.Register(new RenderTexture(64, 64, 0), out var _); }
  MirrorSurface.material.SetTexture("_BaseMap", Target);
  Camera.targetTexture = Target;
  ```
  It is enabled on every platform except Switch (`PlatformSettings.ShowLobbyMirrors => !IsSwitch`). Normally it renders into a 64x64 texture on the mirror surface. The harness swapped its target for a full-resolution one, so we got a full-res view.
- It fits the picture:
  - The fixed camera sits at the mirror on the bedroom's north wall (the frame visible top right in `e4-hq-screen.png`), looking into the room.
  - The red chef stands in that bedroom facing south (toward the main camera, the spawn facing), so the mirror sees its back.
  - It stays put when the chef walks away (`e5`).
  - The fragment of text top left is mirrored: the back of a world-space label.
- The TestHarness README calls it a "profile-preview camera". Mirror is the more precise attribution.

What it tells us about close-up rendering:
- **Models hold up.** The chef is low-poly but smooth-shaded, clean and readable at about 1 m, with thin dark outlines intact. The outlines therefore work at close range on a plain extra camera: either material-based, or a renderer feature that applies to every camera. Either way, a mod camera should get them too.
- **Surfaces are plain.** The wall is flat colour, with a dark trim and soft shading at the floor join. Rooms will look clean and toy-like at eye level, not detailed. That suits the art style but makes rooms look alike, which hurts orientation. Ticket-rail bearings help.
- **The chef's head is huge and the hat is tall.** A camera at "eye" height sits inside the head mesh and the hat crosses the top of the view. Own-body hiding is mandatory.
- **No clipping or missing faces** in that low view. Only the inner wall faces show, so it doesn't prove walls are double-sided. That matters for corners (4.6).
- **Unknown from it:** whether the main camera has post-processing that the mirror lacks, e.g. depth of field tuned for 30-40 units. No `Volume`/`DepthOfField` use appears in the decompiled code, but URP volumes live in scene assets. UNVERIFIED: take a first-person screenshot (stage 0) and look for blur.

### 4.5 Own body, held item, near clip, FOV, height

- Hide your own chef's renderers by setting `ShadowCastingMode.ShadowsOnly`. You keep your shadow and see nothing of your body.
- Keep the **held item** visible. Held items are parented to the holding subview (`PlayerHoldingSubview`, `GenericObjectView.HeldItemPosition`). It should sit low-centre in view like an FPS view-model.
- UNVERIFIED whether the hold point is in view at a normal pitch. If not, offset the held item's local position on the local player only. That is visual-only: nothing networked reads it.
- Hats and cosmetics (`PlayerCosmeticSubview`) are part of the hidden set.
- Near clip about 0.05 (the vanilla vcam's is tuned for 30+ units away). Far clip about 100.
- FOV 75 by default, 60-95 adjustable.
- Camera height: about 80% of the measured chef top without hat (stage 0). Until measured, estimate about 0.8-0.9 units. Tiles are 1 unit.
- **Camera position comes from the local chef's `RootTransform`**, the same thing RoT follows. It is moved by a `Rigidbody` (`PlayerWalkingComponent`). If the rigidbody isn't interpolated, the camera will judder at high frame rates (UNVERIFIED: log `Rigidbody.interpolation`). Fix it by smoothing the camera position over one fixed step, or by setting interpolation on the local chef's rigidbody (visual only).

### 4.6 Collisions, corners, doors, hatches

- Keep the camera on the chef's vertical axis, not ahead of it. The chef's collider keeps that axis away from walls, so the near plane can't poke through a wall at corners.
- Peeking past a corner can still show a wall's back face if wall meshes are single-sided. Test it.
- Exterior doors open and close on springs (`LayoutBuilder.SetOpenTime` → `DoorController.SetSpring`). They are physical and may swing through the view. Cosmetic.
- Hatches (`HatchPrefab`) are wall pieces with an opening. You can see and pass items through them; reach is the vanilla `CanReach`.

### 4.7 HQ

- Same `LayoutBuilder`, many floor labels (readable only from above), WorldToScreen join prompts, and the mirrors.
- Default first person **off in the HQ**, with an opt-in for walking around for fun.

### 4.8 Particles and post-processing

- Particles (steam, fire, smoke) are 3D and should be fine. They may look sparse up close.
- Any screen effect tuned for distance (DoF, vignette) is UNVERIFIED. The first-person camera is a new camera, so it gets only the effects we enable on its `UniversalAdditionalCameraData` (post-processing on/off).

### 4.9 Performance

- One camera instead of one; the view is smaller (eye-level frustum, short far clip). Expect equal or better.
- The optional PiP doubles scene rendering: render it at reduced resolution and rate (e.g. 320x180, every 2nd frame).
- Indicator turning and HUD scans are trivial: a few dozen transforms, a scan every 0.25 s.

---

## 5. Gameplay consequences

**Harder:**
- **Situational awareness.** In vanilla one glance covers every table, the queue, every hob and the floor. In first person you see maybe a quarter of the room. Most PlateUp failures are timing failures (a burnt dish, a group out of patience, a queue walking off), which is exactly the information first person hides. The ticket rail covers orders and patience; burning and fires need edge markers; peek covers the rest.
- **Multi-table service, routing, automation.** Conveyor and grabber lines are spatial puzzles best read from above. Debugging a jammed line in first person is miserable.
- **Fires** spread (`FireSpreadModifier`), and you only notice them in view, by HUD or by sound.
- **Precise placement** at night (moving and rotating appliances, crane mode, blueprints). Hence top-down at night.
- **Late days.** Customer rate scales with day and players (`DifficultyHelpers`); patience doesn't scale up to match. Past about day 8-10 a solo first-person run is likely to collapse. That is a guess; it needs play.

**Possibly fun:**
- Early days solo.
- Carrying plates through a dining room at eye level.
- Seeing the dish you're plating up close.
- Co-op chaos: an "eyes and hands" split where a top-down player shouts directions to the first-person player. The YouTube video below suggests exactly this ("one of us is forced to play in first person").
- Achievement-style self-challenges.

**Solo vs co-op:**
- Solo first person is a hard mode.
- Online co-op is where it shines: **one first-person waiter** (seat, take orders, serve, clear, mop) while the others cook top-down. Everyone sees their own camera, so roles mix freely.
- Local co-op can't mix on one screen (section 6).

**A full run, or a toggle?** Make it a toggle with an auto-switch:
- first person at day start;
- top-down at night;
- the player can flip either way at any time.

Don't force it for a whole run unless a "challenge" setting is wanted later (decision).

**Comfort and accessibility:**
- Vanilla turning is the chef's 1080 deg/s turn toward the stick. In first person the player controls the turn, so there's no forced whip-pans.
- Options:
  - FOV slider.
  - Look sensitivity and acceleration.
  - Invert Y.
  - Optional snap-turn.
  - Optional head-bob (default **off**).
  - Comfort vignette while turning fast (default off).
  - Camera position smoothing.
- No dashes exist in vanilla. Speed changes come from cards and shoes (`PlayerView.ViewData.Speed`). Speed is unchanged in first person; backpedalling at full speed is fine.
- Accessibility costs:
  - Colourblind mode still applies (`ColourBlindMode` components in bubbles).
  - Act-hold toggle mode still works (`SetActHoldMode`).
  - First person is **worse** for players who rely on the overview or are prone to motion sickness. It must stay opt-in per player.

**Prep and night:** stay top-down. Specifically:
- Crane mode swaps the player view to `ViewType.PlayerCrane` and sets `InteractionOffset = 0` (`Kitchen.RestaurantMode/Kitchen/SetCraneStatus.cs`). It drives the chef by mouse-ray from `Camera.main`, which is meaningless at eye level.
- The table indicators and blueprint info are WorldToScreen and work from above.
- Auto-switch: `GameInfo.IsPreparationTime` is set on every client by `DayDisplayView.UpdateData` (`GameInfo.IsPreparationTime = view_data.IsNight;`). Drop to top-down when it turns true or when the local view is a crane. Blend back to first person when the day starts (with a "Press F5" hint the first time).

---

## 6. Multiplayer and compatibility

**Local co-op (shared screen):**
- There's one `Camera.main`.
- The WorldToScreen path hard-codes `Camera.main` (`LocalViewRouter.MapPositionToGameSpace`).
- The UI camera is single.
- There is no split-screen support to build on. Split-screen would need per-player cameras with viewport rects, per-viewport indicator projection (patching `MapPositionToGameSpace` and every Screen-mode placement), duplicated HUDs, and halved performance. Estimate 2+ weeks with a long tail.
- **Recommendation:** first person is available only while this machine has exactly one local player (`PlayerView.IsMyPlayer` count == 1). Otherwise it falls back to top-down/RoT with a log line saying why.

**Online:**
- Works per machine as described.
- Each first-person player needs the mod; others don't, as far as the game is concerned.
- UNVERIFIED: whether vanilla PlateUp refuses or warns on joining with a different mod list. KitchenLib's only sync type, `CSyncModsView`, is a legacy marker (`KitchenLib.Systems/CleanupLegacyComponents.cs`), and `Kitchen.Networking` wasn't decompiled. Settle it by joining a host that lacks the mod.

**RoT:**
- Coexists by vcam priority (1.5).
- RoT's XL restaurants are a better case for first person than smaller ones: more walking, so the ticket rail and bearings matter more.
- RoT's 8 players don't matter.

**ARM Order Display:**
- Independent. Its wall screen is a 3D object you can walk up to in first person, which is nice.
- Its HUD tally (shown to players in its room, drawn on the client) might overlap the ticket rail. Hide the ARM tally when first person is on. A cross-mod check by type name, done by reflection, not as a reference.
- Share the dish-icon helper via ModCommon (3.2).

**Food Truck Frenzy:**
- The design assumes "the vanilla fixed camera frames the whole lot. Every player can see every truck and line, which is intended" (`FoodTruckFrenzy/docs/ROADMAP.md`).
- First person doesn't break the match: it only hides information from the player who chose it, so it's a self-handicap, not an exploit. It adds no information. The ticket rail must show only the player's own truck's tables, which requires knowing which truck is yours. That data is FTF's and host-side.
- Spectators are in crane mode, which forces top-down.
- **Recommendation:** in FTF matches, allow first person but turn the ticket rail off (or limit it to a queue/rep summary) until FTF exposes truck ownership to clients.
- An FTF host could also forbid first person; that is a decision for the user. The mod can detect an FTF match by type name (`SFtfMatch`) only on the host, so a client-side ban would need FTF to send a flag.

**Vanilla UI:**
- Screen-mode UI is untouched.
- WorldToScreen indicators need the behind-camera fix.
- Menus need the cursor unlocked (2.2).
- The pause menu still works: Esc/Start are untouched.

**TestHarness:**
- Scripted players convert world directions with `Camera.main` (`TestHarness/src/ScriptedPlayers.cs` `WorldToInput`). If a scripted player is a local player under first person, that conversion stays consistent with view-relative movement, but the harness must also drive the look yaw.
- UNVERIFIED whether scripted input goes through `InputSource.SetInputUpdate`. If it doesn't, the host-movement rewrite won't apply to scripted players. A harness `fp` command (set enabled, yaw and pitch for a player) is the clean answer; that is a harness change for its owners.

---

## 7. Design

### 7.1 Name, place, gating

- **Name:** Chef's Eye View (CEV), folder `plateup/mods/ChefsEyeView/`, log prefix `[CEV]`.
- The alternative is to make it a RoT feature next to the follow camera. Rejected by default because RoT's theme is "everything bigger" and first person is a different audience. It is still a decision for the user (Decisions, D1).
- Layout as in the collection:
  - `src/Mod.cs` (KitchenLib `BaseMod`, PatchAll);
  - `src/CEVFeatures.cs` (ModCommon `FeatureSet`, read as **this machine's preference only**, like RoT's Follow Camera; no run lock, because the lock lives on the host);
  - `src/Camera/`, `src/Input/`, `src/Hud/`, `src/Indicators/`;
  - `docs/GAME_INTERNALS.md` (move sections 1-4 of this study there once verified);
  - `README.md` with a "Conductor compatibility" heading opting out, like every mod here;
  - `build.sh` + `env/.env.template` via the shared `build-mod.sh`, with `HARMONY_DIR`, `Cinemachine.dll`, `Unity.InputSystem.dll` and `Controllers.dll` references.
- **Features** (each toggleable under Options → Mod Preferences → "CEV Features"): First person, Ticket rail, Edge markers, Indicator billboards, Overhead minimap.
- **Settings menu** ("CEV Camera", per machine, like `FollowCameraSettings`): FOV, sensitivity (mouse / stick), invert Y, facing snap, head-bob, comfort vignette, "first person in HQ", "auto first person at day start".
- **Controls:** rebindable actions `CEVToggle` (F5 / R3-hold), `CEVPeek` (Tab / RB), `CEVLook` (right stick), optional `CEVTurnLeft/Right`, all added like RoT's `BirdsEyeControl`.

### 7.2 Parts, with the vanilla types they hook

Driver:
- `CameraDriverSystem : GenericSystemBase, IModSystem`, ticked once per frame like RoT's `FollowCameraSystem`. The roadmap lesson says MonoBehaviours made in `OnPostActivate` never update.
- It owns a runtime-created `CinemachineVirtualCamera` ("CEV Eye"), parented to nothing, `DontDestroyOnLoad`, with `Priority = vanillaPriority + 10` when active and below vanilla when not. The vanilla vcam comes from `GameCreator.CinemachineCamera` (private, reflection).
- Each frame it sets the eye pose from the local chef's `RootTransform` (private on `PlayerMovementComponent`, as RoT reads it) plus height, yaw and pitch. Lens: FOV, near 0.05, far 100. The brain does the blend; the blend time is set via `CinemachineBrain.m_CustomBlends` or `m_DefaultBlend` (UNVERIFIED current value).
- It decides "active":
  - feature on, toggle on;
  - `GameInfo.CurrentScene == Kitchen` (or HQ if opted in);
  - not `GameInfo.IsPreparationTime` (unless the user overrides);
  - the local view isn't crane;
  - exactly one local player;
  - peek not held.

Look input:
- `LookInput`: per frame, mouse delta (cursor locked) or `CEVLook` stick → yaw and pitch.
- Paused while the cursor must be free (2.2) and while `PlayerView.ViewData.Inputs.IsCaptured`.

Harmony patches:

| Patch | Target | What it does |
| --- | --- | --- |
| A: sent movement | Prefix `Controllers.InputSource.SetInputUpdate(int, bool, InputState)` (protected) | If the player is this machine's first-person player: `state.Movement = rotate(look yaw) applied to the stick`, or, with "target follows look", `lookXZ * |stick|`. Keep yaw quantised (about 2 deg) so the 3 s cache isn't defeated by noise. **This is the only patch that changes what the host sees** |
| B: own movement | Prefix `Kitchen.PlayerWalkingComponent.UpdateMovement` | For `is_my_player` and active: set `RootTransform.rotation` to the (optionally snapped) look yaw. Apply the vanilla force formula along `MovementVector` (camera-relative stick) instead of `RootTransform.forward`, honouring StopMoving and the deadzone. Set the animator `MovementSpeed`. Skip the original. Otherwise run the original. Rigidbody, speed and the `y = 0` clamp are copied from the original |
| C: others' prediction | Prefix `Kitchen.PlayerMovementComponent.GetCameraVectors` (protected static), with a thread-static flag set by a prefix/finalizer pair on `PlayerWalkingComponent.UpdateMovement` / `PlayerCraneMovementComponent.UpdateMovement` when `!is_my_player` | While first person is active, return world axes `(forward, right)` for other chefs, so their predicted motion matches the world-space vector they send |
| D: behind-camera fix | Postfix `Kitchen.ViewHelpers.WorldToScreen(Camera, Vector3)` | If `camera.WorldToScreenPoint(position).z <= 0`, return a point far off-screen (e.g. (-10, -10)). It is called per frame for cached views by `LocalViewRouter.UpdateScreenPositions`. Harmless in vanilla: nothing is ever behind the top-down camera |
| E: body hiding | No patch. The driver finds the local `PlayerView` (`IsMyPlayer`, as RoT does) and sets every child `Renderer.shadowCastingMode = ShadowsOnly`, excluding the held item's hierarchy | Restore on exit. Redo on view rebuild (crane swap, scene change) |
| F: cursor | No patch. `Cursor.lockState` / `visible` from the driver | Releases on any lock or capture |
| G: indicator billboards | No patch. A `LateUpdate` pass from a helper MonoBehaviour created **by the system** in-scene (or `Camera.onPreCull`) rotates indicator roots to face the eye yaw: `CustomerIndicatorView`, `ProgressView`, `ItemCollectionView` bubble holders (children of `Container`), `PlayerPingView` | Store and restore the original local rotation when leaving first person |
| H: ticket rail, edge markers | IMGUI `OnGUI` (as ARM's Order Display HUD) or a Screen-mode canvas | Scans views every 0.25 s (3.2) |

Not needed:
- no GDOs;
- no views registered with KitchenLib;
- no ECS components;
- no host systems;
- no network messages.

### 7.3 Staged plan

Each stage ships something usable on its own.

| Stage | Contents | Effort | Resolves |
| --- | --- | --- | --- |
| **0. Probe** (part of stage 1's first build) | `[CEV]` log of: vanilla vcam pose and priority, brain blend and update method, chef/wall/short-wall/hatch/counter renderer bounds, player `Rigidbody.interpolation`, `PlayerView` renderer list, whether `ShowLobbyMirrors` cameras are live in the restaurant. Plus a fixed debug eye camera at three spots, captured with the harness `screen` method | ½ day | Camera height, whether you see over walls, judder risk, post-processing look, void look |
| **1. Head camera + view-relative movement** | Eye vcam at the chef's head, mouse/right-stick look, patches A + B + C, body hiding, cursor lock, toggle (F5 / R3-hold) with blend, auto top-down for night/crane/menus/multi-local, behind-camera fix D | 2-3 days | Is it fun at all; does targeting land where you look (host `CAttemptingInteraction.Target`); remote observers' view of a strafing chef; comfort |
| **2. Targeting feedback + peek** | Floor target marker and tile bracket, facing snap option, peek (Tab / RB), settings menu (FOV, sensitivity, invert, snap) | 1-2 days | Diagonal ambiguity; whether peek alone is enough awareness |
| **3. Indicators** | Billboard pass (G), distance scaling, sky colour and horizon disc | 1-2 days | Readability of bubbles and patience bars from any side; the void |
| **4. Ticket rail + edge markers** | Client-side scan of `ItemCollectionView` / `CustomerIndicatorView` / `ApplianceView` / `ProgressView`, dish icons via the shared ModCommon helper, bearings, urgency markers, queue ticket, `OrdersOnlyWhenClose` respected, ARM tally hidden when both are on | 3-5 days | Whether a full day is playable solo; information parity |
| **5. Overhead minimap (optional)** | Second camera at the vanilla vcam pose → low-res RenderTexture in a corner, toggle | 1-2 days | Whether it adds anything over peek, and its frame cost |
| 6. Split-screen (not recommended) | Per-player viewports, indicator projection per viewport, HUD per viewport | 2+ weeks | Local co-op with mixed views |

### 7.4 What the harness can check vs what needs a human

The harness has: seeded runs, scripted players, ECS JSON dumps, `screen` screenshots, `player.log`.

**Automatable:**
- Screenshots from the eye camera at scripted positions and yaws in a seeded restaurant, day and night, rain setting. Catches void/sky, wall heights, body hiding, indicator orientation, behind-camera mirroring.
  - Needs a CEV debug hook: a pref or harness command to force first person, yaw and pitch for player 1. The test can then assert the image isn't blank and a human or agent reviews the PNGs.
  - Use the `screen` method. The `camera` method also renders the HQ mirror (4.4) and would include any PiP camera.
- **Targeting correctness.** Place a counter with an item at known tiles, set the look yaw to each of the 8 directions, press Grab, and check which entity the host's `CAttemptingInteraction.Target` / the chef's `CItemHolder` reports. Done while standing and while moving forward and strafing. This is the most important automatic test: it proves patch A.
- **Movement correctness.** With a fixed yaw, hold "forward" and check the `CPosition` delta direction.
- Auto-switch on `IsPreparationTime`, on crane mode and on a second local player (log state lines, like RoT's `[RoT] Follow camera: ...`).
- Frame time with first person on vs off (harness heartbeat FPS).
- Ticket rail contents vs ECS truth: compare the `[CEV] tally` log with an ECS dump of `CWaitingForItem`. Same approach as ARM's Order Display tally log.

**Needs a human:**
- mouse and stick feel;
- motion comfort;
- whether the ticket rail is enough to run a day;
- fun;
- online play with a second machine (remote chef animation while strafing, rotation-update traffic);
- cursor behaviour in every menu;
- the gamepad toggle hold.

---

## 8. Risks, reasons not to do it, open decisions

### 8.1 Risks (most important first)

1. **Targeting rewrite (patch A) gets a case wrong:** act-hold mode, controller/keyboard switching, the 3 s state cache, menus that read `Movement`. The symptom is "grabbed the wrong thing", which kills the mode. Mitigation: the harness targeting test in 7.4. UNVERIFIED: nothing in the undecompiled assemblies reads `InputState.Movement`.
2. **Remote observers see a sliding or jittering chef** when a first-person player strafes. The 0.5 rubber band should hide it. UNVERIFIED; needs two machines.
3. **Camera judder** from rigidbody stepping. UNVERIFIED (stage 0 logs interpolation).
4. **World-indicator shaders** may be single-sided or depend on the fixed view. Billboarding fixes orientation, not shader assumptions. UNVERIFIED: stage 3 screenshots.
5. **Wall heights** make the experience either "see everything over waist-high walls" or "rooms are boxes". It changes the design (the short-wall-raise option). UNVERIFIED (stage 0).
6. **Cursor lock** fights the game's mouse UI in some menu. Testing cost only.
7. **Join compatibility:** if vanilla requires matching mod lists, "client-only" means "install-only-if-you-want-it" no longer holds. UNVERIFIED: join a host without CEV.
8. **Game updates:** patch B copies the walking formula; a change to `PlayerWalkingComponent` needs a re-copy. Log a warning if the method body hash changes, like RoT's transpiler warnings.
9. **Cinemachine priority assumptions:** the vanilla vcam priority or brain config may differ from expectation. Easy to adapt after stage 0.

### 8.2 Reasons not to do it

- It is a novelty in a game built around the overview. Most of the effort (stages 3-4) goes into giving back information first person takes away, and it will never fully succeed for solo play at higher days.
- The collection already has a camera mod (RoT) and more pressing in-progress work (FTF milestones, ARM Order Display bugs, untested RoT/AP2 items in `MOD_ROADMAP.md`).
- Motion sickness and accessibility make it a minority option even among players who try it.
- **The counter-argument:** stage 1 is cheap (2-3 days), entirely client-side, touches no saves or run state, and answers "is this fun?" quickly. If it isn't, stop there.

### 8.3 Prior art found

- No released first-person mod for PlateUp was found on the Steam Workshop or Nexus. A YouTube video, ["We made PlateUp FIRST PERSON with MODS!"](https://www.youtube.com/watch?v=SfHfqsoSlos), shows it has been done privately. A search snippet described the setup as "one of us is forced to play in first person", which supports the co-op role idea. The video page's description and the mod used could not be read (UNVERIFIED).
- Camera mods that exist: tpill90's [Free Camera Control](https://github.com/tpill90/PlateUp-Mods) (pan and zoom; [Workshop listing](https://steamcommunity.com/sharedfiles/filedetails/?id=3437341535), removed) and a [Toggle-able Follow Camera](https://steamcommunity.com/sharedfiles/filedetails/?id=2946027459). Neither changes the view angle. Their implementations weren't read.
- Comparable games: Overcooked has fan-made first-person remakes ([1st Person Overcooked](https://letter-of-power.itch.io/1st-person-overcooked)), not mods of the game. These are standalone jam-style projects built around first person from the start. No source found reports how a top-down co-op cooking game plays as a long-form first-person mod. Treat the gameplay assessment in section 5 as reasoning, not evidence.

### 8.4 Decisions for the user

- **D1. Home:** a new mod `mods/ChefsEyeView/`, or a "First person" feature inside RoT next to the follow camera?
- **D2. Target rule:** "Grab/Act always hits where I look" (recommended), or vanilla "where I'm moving, else where I face"?
- **D3. Scope of the default:** first person during service only with auto top-down at night (recommended), or a manual toggle only? Allow it in the HQ?
- **D4. Information policy:** should the ticket rail show exactly what vanilla shows (respect `OrdersOnlyWhenClose`, recommended), or more, as compensation for the handicap?
- **D5. FTF:** allow first person in Food Truck Frenzy matches (ticket rail off), forbid it, or leave it to the host?
- **D6. Local co-op:** accept "first person only with one local player" (recommended), or budget split-screen?
- **D7. Bindings:** F5 / Tab and R3-hold / RB as proposed? Does R3 clash with anything the user remembers from the RoT report?
- **D8. Go/no-go after stage 1:** commit to stages 2-4 only if stage 1 is fun in a real session?

---

## Stage 0/1 results (2026-11-25)

The details are in [../mods/ChefsEyeView/docs/GAME_INTERNALS.md](../mods/ChefsEyeView/docs/GAME_INTERNALS.md). Harness scenarios: `TestHarness/scenarios/fp-probe.json`, `fp-targeting.json`, `fp-off.json`; all pass.

**Answered:**
- **Camera.** The vanilla vcam has priority 10, pitch 50.35, yaw 0, near clip 10. The brain uses SmartUpdate with a default 2 s EaseInOut blend. The camera clears to a solid dark purple; there's no skybox.
- **Judder risk (rigidbody).** Interpolation is None. Judder is still unjudged (needs a human).
- **Heights.** The chef's head top is about 1.2 (hat about 1.48); eye 0.95 works. Tall walls are 1.45, short walls (internal and front) 0.805, hatches 0.53. **You see over internal walls and hatches.**
- **The void.** Confirmed: a dark purple sky by day.
- **World indicators.** They keep their top-down orientation: readable from one side, edge-on from another. Progress bars float about head high.
- **Held items.** The chef carries them in front of its face, so in first person they cover the top of the screen.
- **Mirror cameras.** None in the restaurant.
- **Targeting rewrite (risk 1).** Works:
  - the host aims exactly along the look in all 8 directions, standing and while strafing;
  - a real grab, place, look-away and re-grab, a grab while strafing, and an Act chop all followed the look.
- **Off means vanilla.** Verified with the preference off from boot.

**Still open:**
- Risk 2 (a second machine watching a first-person player): needs a real second client; the harness can't do it.
- Mouse/gamepad feel, cursor lock in menus, comfort.
- Whether vanilla lets a client with a different mod list join.

**Stage plan update:**
- **Stage 2** gains a held-item fix: offset/scale the local held item down and to the side, or hide it with a HUD icon. Together with the floor marker and peek, it is the top priority, because the held item covers the day timer.
- **Stage 3** (sky colour, billboards) is confirmed necessary by the screenshots.

## Stages 2-4 results (2026-11-25)

The user's decisions:
- D1/D5: standalone mod, no special-casing for FTF.
- D2: aim where you look.
- D3: service only.
- D4: the rail never shows more than vanilla.
- D6: one local player.
- D7: bindings as proposed.
- D8: continue.

Built and verified with `fp-service.json` and `fp-ftf.json`; the mechanics are in [../mods/ChefsEyeView/docs/GAME_INTERNALS.md](../mods/ChefsEyeView/docs/GAME_INTERNALS.md).

- **Stage 2.**
  - The held item is drawn low and small in front of the eye, during the first-person render only.
  - A white outline marks the tile Grab/Act will reach, on the counter top or the floor.
  - Hold-to-peek (Tab / RB) switches to the overhead camera with vanilla controls and a 0.3 s blend, keeping the look direction.
- **Stage 3.**
  - Blue day sky, which darkens with the night fade.
  - Patience bars, bells, order bubbles, progress bars, pings and event icons turn to face the eye and grow with distance, during the first-person render only. They are vanilla again the instant first person is off (verified top-down).
- **Stage 4.**
  - Ticket rail: phase, owed dish icons, patience bar and direction arrow per seated group; a queue ticket; fire/burning alerts.
  - Edge arrows for urgent things out of view.
  - All built from the client's own views. Hidden information stays hidden.
- **Stage 5 (minimap): not built.** The screenshots show peek plus the rail cover the overview: every group's state and direction is on the rail, and peek gives the whole room in 0.3 s. Revisit only if play sessions say otherwise.
- **FTF:** passes as is.
- **RoT:** coexistence reasoned from code (priority 110 vs RoT's untouched vanilla vcam), not run.
- **Still unverified (needs a person):**
  - mouse/stick feel, comfort, judder (rigidbody not interpolated);
  - the cursor in every menu;
  - a second online client's view of a first-person player;
  - joining a host with a different mod list.
