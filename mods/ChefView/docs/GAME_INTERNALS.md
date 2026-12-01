# Chef View: game internals

What CV relies on, from the decompiled game (`Kitchen.Common`, `KitchenMode`, `Kitchen.RestaurantMode`, `Controllers`) and from measurements taken in game with the stage 0 probe (`CVTest.Probe`, harness scenario `fp-probe.json`, run `20261125-134852-fp-probe-p23796`). Background and the full analysis: [../../../docs/FIRST_PERSON_PROPOSAL.md](../../../docs/FIRST_PERSON_PROPOSAL.md). Types are in namespace `Kitchen` unless stated. Re-check after a game update.

## Camera (measured)

| Thing | Value |
| --- | --- |
| Main camera | `Main Camera`, depth -1, components Camera, AudioListener, `UniversalAdditionalCameraData`, `CinemachineBrain`, `ScreenshotCamera`. Clear: **SolidColor**, background RGBA(0.082, 0.052, 0.151): a very dark purple. `RenderSettings.skybox` is `Default-Skybox` but unused (solid colour), fog off |
| Vanilla vcam | `Cinemachine Camera`, **priority 10**, rotation (50.35, 0, 0): pitch 50.35 deg down, **yaw 0**. Lens near 10, far 60, FOV 10-25 (the transposer zooms; about 15 seen) |
| Brain | `m_UpdateMethod = SmartUpdate`, `m_BlendUpdateMethod = LateUpdate`, default blend **EaseInOut 2 s**, no custom blends |
| UI camera | `UI Camera`, orthographic, depth 0, clear Nothing (draws over the main camera) |
| Pipeline | URP, shadow distance 50, quality "High", fixed timestep 0.02 |
| HQ mirrors | `Mirror` components: none in the restaurant (HQ only) |

- CV adds a `CinemachineVirtualCamera` "CV Eye" (no body/aim components, so it uses its own transform) with priority vanilla + 100 = 110, and enables or disables it. The brain blends in and out over the vanilla 2 s EaseInOut. The vcam lens (FOV 60/75/90, near 0.05, far 150) is applied to the main camera while it is live; the vanilla lens comes back when it isn't.
- The background colour is the same in first person. Above the walls you see a **dark purple-black sky by day**: the "void". Nothing renders there. The trees and bushes of the setting stand out against it. Fix (stage 3): set the camera background to a sky colour only while CV is live.

## Player (measured)

- `Player(Clone)`: the `PlayerView`, the movement `RootTransform` and the `Rigidbody` are the same transform.
- Rigidbody: **interpolation None**, mass 0.75, drag 15, discrete. The eye follows a body that moves in 0.02 s physics steps. The judder risk at high frame rates is still open (a human must look); if it shows, smooth the eye position or set interpolation on the local chef only.
- Colliders: a sphere r 0.3 at y 0.56 and a capsule r 0.16, h 1.49 at y 0.84.
- Renderer tops above the feet: body 1.17-1.20, hat 1.06-1.48, a "Chef" mesh 0.26-0.91. A cosmetic ("Hot Dog") reached 1.39. There is also a nameplate "Label" at 1.80, a "Shape Indicator" (the colour ring, huge bounds) and "Footsteps VFX".
- Eye height **0.95** (just under the top of the head) works. 0.7 is a child's view; 1.3 sees over the tall walls (screenshots `fp-eye070` / `fp-eye130`).
- Own-body hiding switches 17 renderers to ShadowsOnly. That includes the label, the colour ring and the footsteps VFX, so your own colour ring and footsteps don't show in first person either. Held items (`ItemView`) and appliances (`ApplianceView`) are excluded.

## Walls (measured)

- Render heights: `Wall Section` (tall, back/side exteriors) **1.45**, `Short Wall Section` (front exterior, and every internal wall per `LayoutBuilder.BuildWallBetween`) **0.805**, `Hatch Wall Section` **0.526**.
- Doors: external 1.40, internal 1.35.
- All wall colliders are 1 high.
- At eye 0.95, internal walls, hatches and the front wall are below eye level (you see over them); the back and side walls hide the outside.

## Movement and targeting (decompiled, then verified with the harness)

- Local movement is client-authoritative: `PlayerView.Update` → `PlayerWalkingComponent.UpdateMovement(is_my_player, player_id, inputs, speed, base)`.
  - It reads the raw stick from `InputSourceIdentifier.DefaultInputSource.GetCurrentInputData(player_id)` for real local players. For local players without a device (MechChef's "local" players), it falls back to `inputs.State.Movement` (the host's `CInputData` sent back in `PlayerView.ViewData`).
  - It maps the stick through `PlayerMovementComponent.GetCameraVectors()` (main camera forward/right projected on the floor), turns the chef toward it at 1080 deg/s and pushes along the chef's forward only within 60 deg (`MaximumFacingSpread`).
  - Position and rotation go to the host in `PlayerView.ResponseData`; `UpdatePlayerView` writes them into `CPosition` unchecked.
- The host aims with `AttemptInteraction`: `direction = normalizesafe((Movement.x, 0, Movement.y), facing)`, target point = position + direction × `CIsInteractor.InteractionOffset` (0.7), nearest `CIsInteractive` within 0.7 of it. **The stick is read as a world direction.**
- Input route for real local players: `InputSource.Update` → `GetData` (stored raw in `PlayerData.InputState`) → `SetInputUpdate(player_id, act_hold, state)`. That sends only if the state changed or 3 s passed, then goes `OnInputUpdate` → `RouterManager` → `UserInputUpdate` → host `PlayerManager.HandleNewInputData`.
- MechChef's scripted players call `PlayerManager.HandleNewInputData` directly, with this machine's `SourceIdentifier` and a player ID the input source doesn't own.

What CV patches (all inert unless first person is active):

| Patch | Why |
| --- | --- |
| Prefix `Controllers.InputSource.SetInputUpdate` | Rewrites the sent `Movement` to look direction × stick magnitude for the first-person player. Before the 3 s cache, so turning with the stick held sends again. Yaw is quantised to 2 deg |
| Prefix `PlayerManager.HandleNewInputData` | The same rewrite for this machine's local players that didn't come through the input source (harness players). It keeps their raw stick for local movement |
| Prefix `PlayerWalkingComponent.UpdateMovement` (+ postfix) | For the first-person chef: face the look yaw; push along the look-relative stick with vanilla force/deadzone/StopMoving (strafing); set the walk animation. For other machines' chefs: flag that `GetCameraVectors` should use world axes |
| Prefix `PlayerMovementComponent.GetCameraVectors` | World axes when predicting other machines' chefs, whose sent sticks are world-space |
| Postfix `ViewHelpers.WorldToScreen` | Pushes behind-camera points off screen (vanilla drops the depth, so they'd mirror onto the screen) |
| Postfix `Maps.NewKeyboard` / `NewGamepad`, `ControlRebindElement.Setup` | `CVToggle` (F5 / hold right stick click) and `CVLook` (right stick) actions, rebind row, as XLR does for bird's-eye |

- `GameInfo.IsPreparationTime` (set on every client by `DayDisplayView`) switches first person off at night. `GameInfo.CurrentScene == Kitchen` limits it to restaurants. The "one local player" rule counts `PlayerView`s with `IsMyPlayer`.
## Verified in game (harness, 2026-11-25)

Runs: `results/20261125-134852-fp-probe-p23796` (fp-probe) and `results/20261125-140202-batch-p19144` (fp-off in a fresh process, then fp-targeting). Both passed, with no exceptions besides the usual Discord init one.

- **Switching.** Off in the HQ and at night, on at day start, off/on with the toggle, off again after `end_day`. The brain's live vcam switches `Cinemachine Camera` ↔ `CV Eye`; when off, the main camera is back to the vanilla pose (pitch 50.35, near 10).
- **View-relative walking.** "Stick up" for 0.4 s at look yaw 0/90/180/270 moved 1.2-1.5 tiles at heading 0.0/90.0/180.0/270.0 (within 0.04 deg). Stick right/left strafed at +90/-90 relative to the look while the chef kept facing the look.
- **Host aim.** At (0,-2), all 8 look directions put the host's target point exactly 0.7 along the look (error 0.0 deg). At 270 the target is the Countertop at (-1,-2); at 180 the Bin at (0,-3); at 225 the diagonal picks the Bin (equidistant ambiguity, as expected). While strafing north, the host received `Movement` = (-1, 0), i.e. the look direction, and kept aiming at the counter. (`Location` lags one frame behind the moving chef, so compare the received movement, not `Location`.)
- **Real interactions.**
  - Placed a plate on the counter in view.
  - A Grab while looking away (at an empty tile) did nothing.
  - Looking back and pressing Grab took the plate back.
  - Grab while strafing past the counter took the plate.
  - Grabbed a tomato from the crate in view, put it on a counter, held Act. The host's attempt was `Act` / `Performed` on that counter, and 6 s of Act turned it into Tomato Sauce.
- **Off is vanilla.** With the preference off from boot, the mod logs only its load line, hides nothing, the vanilla vcam stays live, stick right walks world +x, and the host aims along the raw stick.

## What first person looks like (screenshots in those runs)

- **Good.**
  - The art holds up at eye level: clean toon models with outlines, readable counters, crates, sink, plates and customers.
  - You see over every internal wall, hatch and the front wall into the next room (`fp-aim-counter`, `fp-plate-placed`); the tall back/side walls close the room.
  - Your own body is gone.
  - Rain falls as visible streaks outside.
- **The void.** The sky is the vanilla background colour: dark purple-black, even at midday. Trees float against it. It makes every day look like night. Stage 3 fix: a sky colour on the camera while CV is live.
- **Held items block the top of the view.** The chef carries items in front of its head (see `fp-topdown-reference`). In first person a held plate or bowl is a large grey disc across the top of the screen, over the day timer (`fp-holding-plate`, `fp-table-customers`). Needs a held-item offset/scale on the local player, or hiding it behind a HUD icon.
- **World indicators** keep their top-down orientation.
  - The customers' "ready to order" bell panel reads well from one side (`fp-table-from-north`) and is an unreadable green sliver from another (`fp-table-customers`).
  - The chop progress bar and knife icon float well above the counter (about head height). They are out of view when looking down at the counter (`fp-chopping`) and visible when looking level (`fp-chopping-level`).
  - Billboarding is needed (stage 3).
- No order bubbles were captured yet (day-1 customers had not ordered).

## Scene facts

- `CAttemptingInteraction` stays on player entities between frames (`AttemptInteraction` overwrites it each frame and only clears it from interactives), so a test hook can read the host's current `Type` / `Target` / `Location` / `Result` at any time.

## Stages 2-4: how they work and what was learned

- **Held item.** The chef carries items in front of its face (top-down screenshot `fp-topdown-reference`). `RenderTweaks` moves each top-level `ItemView` under the first-person `PlayerView` to 0.55 ahead / 0.36 below the eye (following the yaw and half the pitch) at 0.6 scale. This happens only inside `RenderPipelineManager.beginCameraRendering` for the main camera; `endCameraRendering` puts it back. Game logic, physics and other cameras never see the moved transform.
- **Target marker.** A client-only `LineRenderer` (shader `Sprites/Default`, found by `Shader.Find`) outlines the tile containing position + look × 0.7, the host's aim point.
  - Height: the tallest of the appliance's own renderers on that tile (`ApplianceView` objects; items on it excluded), capped at 0.9, or the floor at 0.07. At 0.02 it was hidden in the floor mesh.
  - Items on a counter must be excluded, or the outline floats at eye height.
- **Peek.** Holding `CVPeek` deactivates first person with reason `peeking`: vanilla movement and aim, overhead camera, body shown. Releasing it re-activates with the same yaw.
  - The brain's default blend is set to 0.3 s for peek and 1 s for other switches. Vanilla never switches vcams, so only CV uses it. The vanilla 2 s value is restored when the preference is turned off.
- **Sky.** `Camera.main.backgroundColor` is set to sky blue (darkening with the global `_NightFade`) while first person is live, and restored on every deactivation, peek included.
- **Indicators.** Same render-only mechanism as the held item.
  - Each `CustomerIndicatorView` (patience bar, phase icon/bell, queue), `ProgressView`, `PlayerPingView`, `EventIndicatorView` and each incomplete order-bubble holder (`ItemCollectionView.DrawnItems[i].Object`) is rotated by `eyeRotation × inverse(vanillaVcamRotation)` about its renderer-bounds centre, and scaled up to 2× with distance.
  - Shapes renderers (bars, lines) report enormous bounds, the 65536-unit ones the probe saw. Renderers with extents over 3 units must be skipped when computing the centre, or the indicator is flung off screen.
  - Progress bars hover about head height over their appliance. In first person, standing at the appliance, that is above the view, so their centre is lowered to at most 1.2. (Only with "Indicators at eye level" off; see the next point.)
  - **Eye level (2026-11-30, setting "Indicators at eye level", default on).** The indicators are sized and placed for a camera 15-20 units away at FOV 10-25, so at eye level they looked wrong: large up close and floating high. During the first-person render only, each one is now also:
    - lowered so its bottom edge sits at a height per kind: customer patience/bell/queue and event icons 1.25, order bubbles 1.1, progress bars 1.0. It is never raised. Pings and `MoneyPopupView` coin/heart popups keep their height;
    - scaled by `distance × tan(FOV/2) / (tan(37.5°) × 3.2)`, clamped to 0.5-2.6, so at 3.2 m and FOV 75 it keeps its own size and its size on screen stays about the same nearer or farther;
    - faded by distance (gone under 0.55 m, full from 1.15 m) and by angle from the look (gone when the cosine is under 0.05, full from 0.3). Indicators mix Shapes, TextMeshPro, sprites and meshes with no common alpha, so the fade shrinks them, and below 3 % sets `forceRenderingOff` on their renderers for that render. These are restored in `endCameraRendering` together with the transforms.
    - Position, scale and fade all follow `EyeWeight`, so the overhead view and peeking stay exactly vanilla. Nothing networked changes: only view transforms and renderer flags, inside one render.
    - The heights are first estimates (eye 0.95, counter 0.9, customers about 1.2) and need a look in game.
  - World indicator view types, from the decompile:
    - the `IndicatorManager` subclasses with `ViewMode.World`: `ManageCustomerIndicators` and `ManageQueueIndicator` (`CustomerIndicatorView`), `ManageItemProgressIndicators` and `ManageDurationProgressIndicators` (`ProgressView`), `ManageEventIndicators` (`EventIndicatorView`);
    - the order bubbles (`ItemCollectionView`) and `PlayerPingView`;
    - `MoneyPopupView` (`ViewType.MoneyPopup` / `LovePopup`, in `Kitchen.RestaurantMode`, created by `GroupHandleAwaitingOrder` and the duration rewards). Added 2026-11-30; the csproj now references `Kitchen.RestaurantMode.dll`.
    - Everything else is `WorldToScreen` or `Screen`.
- **Ticket rail data.** Read from the client's own views, every 0.25 s.
  - `CustomerIndicatorView.Data` gives `HasPatience`, `Patience`, `PatienceReason`, `IsHidden`, `IsObfuscated` and `IsActivelyDecreasing`. Queue entries are `PatienceReason.Queue*`.
  - `ItemCollectionView.Data.Items` gives the owed dishes (not `IsComplete` / `IsSatisfiedBySharer`) and `IsHidden`. **Its transform is not at the table** (`UpdatePosition` is empty), so items are matched to their group by `ItemData.TablePosition`.
  - `ApplianceView.Data.IsOnFire` gives fires; `ProgressView.Data.IsBad` gives burning.
  - Phases (`KitchenData.PatienceReason`):
    - Seating: wants a table
    - Thinking: choosing
    - Service: ready to order (the bell)
    - WaitForFood
    - GetFoodDelivered
    - Eating
- **Dish icons.** ARM's snapshot technique (copied into `src/Hud/DishIcons.cs`), rendered from the system tick, at most 2 per frame, cached per item + components.
- **Overlay.** A MonoBehaviour created by the system on its first tick, not at mod activation. It drives the native HUD from `LateUpdate` and draws the IMGUI fallback from `OnGUI` (see "Native HUD and screen layout" below).

## Verified with Rolling Rivals (its bin DLL as is)

`results/20261125-193115-fp-rr-p6628` passed.
- RR dev match, 2 trucks; a remote dummy in truck 0 and one local player in truck 1.
- First person was off at night, on by day (one local player), and the host aimed at truck 1's `RrServingHatch` at (7, 3) from (7, 4) with error 0°. A plate went onto the hatch.
- No CV warnings or exceptions.
- RR logged its expected one-off `Start-day table warnings cleared` warning.
- Observed: inside a truck you see tall walls on three sides and the hatch opening; customers outside are only visible through the hatch.

## Review fixes (2026-11-25)

- **Facing (decision).** Vanilla turns the chef toward the stick at `RotationSpeed * speed_factor` deg/s (`PlayerWalkingComponent.UpdateMovement`). CV sets the facing directly to the look (or the snapped look), whatever `speed_factor` is, and also while input is captured.
  - It is deliberate: the camera is the player's head, and a slowed or rooted chef that couldn't look around would feel broken.
  - It gives the player nothing vanilla doesn't: a rooted vanilla chef can already aim anywhere, because `AttemptInteraction` aims along the raw stick regardless of the chef's rotation.
  - While input is captured (popups), the look itself doesn't change (`InputBlocked`), so the facing doesn't either.
  - Movement force still uses vanilla's `base_speed * speed_factor`, so slowing and rooting still slow and root.
- **Movement vs facing.** Movement is relative to the camera yaw; `BodyYaw` (look, or look snapped to 45°) is only the facing and the host's aim. With snap on, W walks where the camera looks (verified: look 20°, facing 0°, walk heading 20°).
- **What other machines see** (`SentMovement`). Readers of the sent `Movement`:
  - the host's `AttemptInteraction` (direction only, `normalizesafe`);
  - the other machines' `PlayerWalkingComponent` / `PlayerCraneMovementComponent` prediction. Their push and `IsMoving` (walk animation, footsteps) need `|Movement| > MovementDeadzone` (0.5).
  - CV sends the facing direction at full magnitude when the stick is within 45° of straight ahead (walk animation shown, prediction at most 45° off and pulled back by `RubberBandInterpolator`). When strafing or backing up it caps the magnitude at 0.9 × deadzone, so remote prediction only turns the chef and doesn't push it the wrong way.
  - Checked on the host side only. It cannot be watched on one machine: harness "dummy" players are remote views, but their input comes from the harness, not from a first-person client. A second machine is needed to see it.
- **Blends.** `EyeWeight` (0 = vanilla, 1 = eye) is read from `CinemachineBrain.ActiveBlend` (`CamA`/`CamB`, `BlendWeight`) or `ActiveVirtualCamera`. The sky colour, held-item placement and indicator turning are interpolated by it. The body is hidden once the blend toward the eye passes 0.9 and shown again once the blend back is under 0.1. The marker and HUD appear only at weight 1.
- **Eye smoothing.** The player rigidbody has no interpolation, so the eye lerps between the last two physics positions (one 0.02 s step behind), like `RigidbodyInterpolation.Interpolate` would. The rigidbody and the reported position are untouched. Jumps over a tile are not smoothed. The lerp factor must come from `(Time.time - Time.fixedTime) / fixedDeltaTime` (see "Frame pacing" below), not from when the frame noticed the position change.
- **HUD and input under menus.** Look, cursor lock and HUD stop while any of these hold:
  - the input source's global or player lock;
  - `PlayerView.ViewData.Inputs.IsCaptured` (popups) or `IsPaused`;
  - Alt held;
  - KitchenLib's DevUI open (private `DevUIController.isEnabled`, pushed by a postfix on `DevUIController.Update`; never looked up, see "Frame pacing");
  - the Steam overlay (`Steamworks.SteamFriends.OnGameOverlayActivated`).
  - The peek binding ignores Tab while Shift is held.
- **Target outline.** It shows what the host picks:
  - first vanilla's own highlight (`ApplianceView.ViewData.InteractTarget`, only set when an interaction is possible) next to the chef;
  - otherwise the host's rule replayed on the client's appliance views:
    - candidates are interactive unless `Appliance.IsNonInteractive`;
    - low priority when `Layer != Default && !ForceHighInteractionPriority` (`ApplianceHelpers.AddApplianceComponents`);
    - nearest within 0.7 + 0.01 of the aim point;
    - a low-priority candidate beats a high-priority one only if more than 0.05 nearer;
  - otherwise the floor tile.
  - The host's loop accepts a candidate up to 0.01 *farther* than the current best (`num3 >= num + 0.01f` is the skip test), so near-ties go to whichever entity it visits last. The client can't know that order, so when two candidates are within 0.01 the outline marks both.
  - Measured: from (0,-2) at a 225° look, the aim point is 0.705 from the counter (-1,-2) and 0.709 from the bin (0,-3). The host picked the bin; the outline shows both.
  - `TileManager.CanReach` (walls) is not known to the client, so an appliance behind a wall could be outlined where the host picks nothing.
- **Held tools.** `PlayerHoldingSubview.SetHeldItem(..., is_tool)` parents tools to `ToolContainer`, apart from the held item (`HeldItemPosition`); storage items go to `StoragePositions`. In first person the item is drawn low-centre, a tool low-right, and storage items are left where vanilla puts them.
- **Screen prompts.** `LocalViewRouter.UpdateScreenPositions` runs from `RouterManager.OnUpdate` (an ECS system, in Update), before Cinemachine moves the camera in LateUpdate. CV calls it once more in `beginCameraRendering` of the main camera, so prompts don't trail fast turns by a frame. Whether any residual trailing is visible needs a person.
- **Body VFX.** Renderers that never cast shadows (`shadowCastingMode` Off: nameplate label, colour ring, the chef's own VFX such as footsteps) are switched off with `forceRenderingOff`, not made ShadowsOnly. The chef's own VFX are hidden deliberately: they spawn at the camera.
- **Queues.** Vanilla has one queue indicator (front door, `SQueueMarker`). Rolling Rivals creates one `PatienceReason.Queue` `CCustomerIndicator` per truck line (`RollingRivals/src/Lines/LineSystems.cs` `TickLineBars`). CV keeps every queue indicator: the rail shows the nearest, and every urgent one gets an edge marker. There is no RR-specific code.
- **Burn alert.** Matches vanilla: `ProgressView.UpdateData` shows `WarningIndicator` for `IsBad && !Process.DrawBadProcessAsMinor`, and so does the rail.
- **Cost while live.**
  - One shared `ViewCache`, filled every 0.25 s from the game's view registry (`EntityViewManager.EntityViews`), not `FindObjectsOfType` (see "Frame pacing").
  - Appliance surface heights cached per view.
  - Field refs instead of boxing reflection.
  - Dish icon keys computed once per scan, not per `OnGUI`.
  - Reused lists in the render tweaks.
  - The render-tweak warning is rate-limited to once per 10 s; the 30 s state line only repeats in restaurants.
- **Burn alert verified with a natural burn** (`results/20261125-210509-batch-p17656`, fp-hob).
  - A steak on "Hob - Starting" became a bad process: the host's `CProgressIndicator.IsBad` went true. The rail showed BURNING exactly when vanilla's own warning sign was up (1 alert, 1 vanilla `WarningIndicator` active).
  - An earlier attempt never burned because day 1 ended in a game over: customers lost all lives, then `CheckGameOverFromLife` created `SGameOver` + `CGamePauseBlock`, which pauses the game, and `AdvanceTime` stops under `SGameOver`. So it wasn't the burn time.
  - The scenarios now set vanilla's `SCheatNoPatienceDecrease` (harness `singleton` command; it is honoured by `UpdateCustomerImpatience` and `UpdateQueuePatience`) and assert `gameOver == false`.
  - Side effect: vanilla hides the queue bar while queue patience isn't active (`IsHidden = !patience.Active` in `CustomerIndicatorView.UpdateView`), so with the cheat neither vanilla nor the rail shows a queue. The queue ticket is verified in fp-rr.

## Frame pacing and the cursor (2026-11-26)

Play-session report: a slight stutter every couple of seconds while looking around or walking in first person, not seen top-down; and the mouse cursor pinned visible in the middle of the screen. Measured with `CVSmooth` (`src/Testing/CVSmooth.cs`, scenario `fp-smooth.json`): one sample per rendered frame from `beginCameraRendering` of the main camera, look turned at a fixed deg/s through the `EyeCamera.TestYawRate` hook, CV's own time per frame (`CVPerf`: EyeCamera tick, render tweaks, IMGUI overlay) with flags for the periodic jobs that ran.

Harness machine settings (reported by the recorder): Input System `ProcessEventsInDynamicUpdate` (mouse delta is per frame, read in the same Update CV applies it), incremental GC on, `vSyncCount` 1, `targetFrameRate` 60 (the unfocused harness window still ran at 160-230 fps), `fixedDeltaTime` 0.02, `maximumDeltaTime` 0.1.

Before (`results/20261126-094120-fp-smooth-p8164`), 10 s each:

| Recording | Hitches | dt max | CV mean / max per frame | Frames with CV > 2 ms |
| --- | --- | --- | --- | --- |
| look only, first person on | 59 | 246 ms | 1.23 / 356 ms | 238 |
| walk + turn, first person on | 27 | 218 ms | 1.00 / 213 ms | 248 |
| walk, first person switched off | 6 | 19 ms | 0.06 / 2.6 ms | 19 |
| walk, preference off | 10 | 19 ms | 0.02 / 0.1 ms | 0 |

Causes, from the per-frame flags:

1. **The every-2-seconds stutter: `Escapes.DevUiOpen`.** Every 2 s it called `AccessTools.TypeByName("KitchenLib.DevUI.DevUIController")` and `Object.FindObjectOfType(type)`: 240 ms in one frame (the hitch carries the `devUiScan` flag). Only run while first person is live (`UpdateActive`), so it never showed top-down. Now a Harmony postfix on `DevUIController.Update` pushes `isEnabled`; nothing is looked up.
2. **Micro-stutter: `FindObjectsOfType`.** `ViewCache` refreshed its 6 lists round robin, each every 0.25 s: 24 `FindObjectsOfType` a second at 3-5 ms each, in bursts of six consecutive frames (10-26 ms frames against a 4-6 ms median). `ScanLocalPlayers` added one every 0.5 s, even with first person toggled off. Both now read the game's view registry, `EntityViewManager.EntityViews` (`Dictionary<ViewIdentifier, IObjectView>`, filled by `LocalViewRouter.CreateNewView`): one pass over the values, well under a millisecond. Every type CV reads (`CustomerIndicatorView`, `ProgressView`, `PlayerPingView`, `EventIndicatorView`, `ItemCollectionView`, `ApplianceView`, `PlayerView`) is the root view of its own entity: `CVTest.ViewSourceCheck` finds no view that `FindObjectsOfType` sees and the registry misses (the registry also holds inactive views; consumers already skip those).
3. **Walking judder: the eye smoothing.** It lerped from the frame that first saw a new physics position (`t = (Time.time - frameThatSawIt) / 0.02`), so whenever frames and 0.02 s steps were out of phase the eye stood still for a frame or jumped ahead (at 60 fps: 1, 1, 1, 1, 1, 0.83, 0.17 steps per frame, a 10 Hz judder; at 190 fps, eye speed per frame from 0.04x to 6.7x the chef's). Now it is Unity's own interpolation: `t = (Time.time - Time.fixedTime) / fixedDeltaTime` between the positions after the last two physics steps (with n steps in one frame, the earlier one is taken on the straight line). `Time.fixedTime` in Update is the time of the last physics step.
4. Smaller: the 30 s state log string was built every frame (now only when logged); `LocalViewRouter.UpdateScreenPositions` was called through `MethodInfo.Invoke` every frame (now a delegate).

Not causes: camera yaw per frame matched the commanded rate × `Time.deltaTime` exactly (error 0.00 deg) before and after, so nothing else writes the camera rotation; GC collections were the same with first person on and off (2-3 per 10 s, incremental, no hitch with a collection after the fix).

After (`results/20261126-101917-fp-smooth-p25012`): look 4 hitches, CV 0.16 ms mean, 1 frame over 2 ms; walk + turn 3 hitches, CV 0.17 ms mean, 0.5 ms max; first person off 1 hitch. Eye speed per frame against the speed of the physics segment it is crossing: new smoothing 0.72-1.23, no frame more than 25 % off; the old smoothing (`CVTest.SetLegacySmoothing`, same run) 0.15-2.69, 27 % of frames off. One unflagged CV frame of 27-31 ms remained once per session (301 ms in a busier batch, `results/20261126-102341-batch-p26532`); `CvMaxSplit` put it all in `OnGUI`, the moment the first ticket appeared.
**Found after that run: the first IMGUI text.** The game draws no IMGUI text, so the ticket rail's first label paid for loading the default font and rasterising its glyphs, mid-service. `Overlay` now measures and draws every character it uses off screen on its first Repaint, which runs as soon as the overlay exists (HQ / first prep with the preference on; logged as `HUD font warmed in N ms`, 28 ms in `results/20261126-110359-fp-smooth-p19096`). After it the look recording's worst CV frame was 4.4 ms.

The harness can't judge the feel; at the laptop's frame rate the old smoothing judder would have been worst, and both scan costs scale with the machine.

**Cursor.** Vanilla's only cursor writer is `Controllers.MouseUI.UpdateMouseVisibility`, every frame from `MouseUI.Update`: `Cursor.visible = realtimeSinceStartup - LastMoveTime < 10` (shown for 10 s after the mouse position last changed). Nothing in the game sets `Cursor.lockState`; there is no software cursor. While CV holds the lock, the mouse moving kept `LastMoveTime` fresh, so vanilla kept the locked cursor visible in the centre. CV now hides it when locking, and `MouseUICursorPatch` skips vanilla's method while locked, so the two never fight per frame; releasing shows it and vanilla's rule takes over on its next frame. The lock is released (and the cursor handed back) whenever first person goes off, peeks, a popup captures input, a local menu takes the input source's global lock, Alt / the DevUI / the Steam overlay are up, or the window loses focus. The global lock used to be checked only for players with a device; it now blocks look and cursor lock for every first-person player. `fp-smooth` checks `Cursor.visible` / `lockState` in each state through `CVTest.SetMouseLook` (stands in for a mouse player in a focused window) and `CVTest.Cursor`, which also compares with what vanilla's rule gives.

Final run with every `fp-*` scenario (`results/20261126-111922-batch-p21376`, all pass; only the usual Discord init exception): look CV 0.17 ms mean / 4.7 ms max, walk + turn 0.18 / 0.5 ms, eye speed 0 % of 1567 frames more than 25 % off (mean deviation small); the legacy smoothing in the same run 13 % off (0.05-4.22). Cursor in that run: vanilla's rule wanted the cursor shown (`VanillaVisible` true, the mouse had moved), and in first person it was hidden and locked, the exact play-session case; under the menu lock, a popup, a peek and with first person off it was unlocked and equal to vanilla's value.

## Native HUD and screen layout (2026-11-30, not yet checked in game)

- **Look.** The ticket rail, the edge arrows and the shared patience summary are built from vanilla's UI pieces under vanilla's UI container. The orthographic UI camera draws that container over the game. This is the same approach as Rolling Rivals' styled HUD (`mods/RollingRivals/src/Hud/Style/NativeUi.cs`). The shared code is `mods/ModCommon/hud/NativeHud.cs`.
  - `PanelElement`, the end-of-day summary's backing with a coloured stripe at the bottom, is used once per ticket (the stripe shows the patience colour and flashes red when urgent), per patience row (the kind's colour) and per ARM order slot.
  - `TextElement`: TextMeshPro in the game's font, coloured through rich text.
  - Patience bars are copies of the Shapes rectangle in `ConsentElement` (a dark track and a coloured fill, like vanilla's bars). Arrows are two copies of the Shapes line in `MoneyDisplayRow`, forming a chevron.
  - Dish snapshots are `SpriteRenderer`s (sorting order 5, z -0.1, over the panel).
- **Fallback.** If the container or a prefab is missing, the old IMGUI drawing is used at the same places, and this is logged once.
  - A missing prefab means IMGUI for the rest of the session.
  - A missing container or an exception is retried every 5 s.
  - A scene change destroys the root along with the container, and the root is rebuilt.
- **Layout** (`HudLayout`). Units are UI units: 10 from the bottom to the top of the screen, width 10 × aspect, centred on 0. IMGUI uses the same numbers at 72 reference pixels per unit on a 720-high screen.

| Piece | Where | Notes |
| --- | --- | --- |
| Top band | y 3.95 to 2.75 | Below vanilla's day bar and day label (Rolling Rivals' truck strip starts at 3.97). Holds CV's ticket rail or ARM's Order Display row; ARM stands down while the rail is up |
| Ticket width | at most 1.9, shrunk so every slot fits between 0.3 margins | 8 tickets + queue + alerts + "+N" fit at 4:3 (13.3 wide); each ticket shows as many dish icons as fit |
| Patience summary | left column: 0.15 from the left edge, 2.1 wide, from y 2.6 down, rows 0.47 high with 0.06 gaps | Bottom at 0.54 with 4 rows. Never in the top band |
| Edge arrows | inside a box 0.45 from the screen edges, with its top at band bottom - 0.45 (y 2.3) | While any copy of the summary holds its claim, the box's left side moves right of the patience column (2.25 + 0.45) |

- The top band and the left column share no y range, and the arrow box excludes both, so nothing overlaps at 16:9, 16:10, 4:3 or ultrawide (only the width changes). What vanilla draws elsewhere (money, prompts) is unchanged and needs a look in game.
- **ARM coordination.** `HudFlags.FirstPersonRail` is an AppDomain data slot holding a frame number.
  - CV raises it every frame that first person's HUD is visible with the ticket rail on (from `EyeCamera.Tick`, in Update).
  - ARM's HUD view reads it in `LateUpdate` and `OnGUI`, and counts it as up for that frame and the next.
  - Neither mod references the other.
