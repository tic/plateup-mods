# FTF research: identity, HUD, phases, economy, lobby (for milestones E to H)

Written 2026-11-25 from the decompiled game and KitchenLib. Nothing here was run in game. Each claim cites `Assembly/Namespace/File.cs` and the method. Anything not confirmed from code is marked **UNVERIFIED (needs in-game check)**. Short names: KC = `Kitchen.Common/Kitchen/`, KM = `KitchenMode/Kitchen/`, RM = `Kitchen.RestaurantMode/Kitchen/`, FM = `Kitchen.FranchiseMode/Kitchen/`, KP = `Kitchen.Persistence/Kitchen/`, KL = `KitchenLib/`.

Ground rules that every recommendation below follows:

- Only the host runs ECS. Clients see host state only through view data.
- Mod `IViewData`/`IResponseData` types arrive as null on clients (AP2 `docs/GAME_INTERNALS.md`, "Mod view/response types don't cross the network"). ARM's Order Display HUD (`OrderTallyViewData`, a mod type) therefore only works on the host. It is the baseline for **drawing** a HUD (IMGUI `OnGUI`). AP2's smart grabber picker is the baseline for **networking**: host to clients in `AchievementDistributionView.ViewData { string Achievement }`, clients to host in `NameplateView.ResponseData { string NewName }`.
- Most vanilla systems are DOTS `Entities.ForEach` lambdas compiled into job structs. Harmony can't patch the middle of one. The reliable tool is a prefix on `OnUpdate` that returns `false` during an FTF match, plus an FTF system that does the per-truck version. Where this document says "replace", it means exactly that.

---

## 1. Colour control (Open research row 1)

**Answer: No.** The profile editor has no colour control. Vanilla has one colour grid UI, but it is bound to the local player's profile and can't be pointed at a truck. Use a paint interaction on the parked truck.

What the code shows:

- `KC/ProfileEditorView.cs` `Initialise`: the editor's submenus are exactly `ManageProfileMenu`, `SelectProfileMenu`, `ControlsMenu`, `LoadProfileMenu`, `DeleteProfileMenu`. `KC/ManageProfileMenu.cs` `Setup` adds only Rebind, Change, Delete and Cancel. There is no colour entry. `KC/ManageProfileEditors.cs` only opens that editor (`ViewType.ProfileEditor`) for the owner of a `COpensProfileEditor` + `CTriggerPlayerSpecificUI` appliance.
- The colour grid lives in the outfit station's grid menu: `Kitchen.Common/Kitchen.Modules/ColourGridMenu.cs` (`GridMenu<Color>`, built from a `GridMenuColourConfig` ScriptableObject asset through `KM/CostumeChangeIndicator.cs` `SetNewMenu`). Its selection handler writes the profile:
  ```csharp
  protected override void OnSelect(Color colour) { if (Player != 0 && colour.a > 0.1f) { ProfileAccessor.SetColour(Player, colour); ... } }
  ```
  `ColourGrid.BuildColours` (same namespace) defines the vanilla palette: `Color.HSVToRGB(0.05f * i, 0.75f, 0.75f)` for i = 0..19.
- The bedroom colour selector is an in-world interaction. `KC/ChangeColour.cs` (`InteractionSystem`, `AllowActOrGrab => true`):
  ```csharp
  if (!HasComponent<CColourSelector>(data.Target)) return false;
  if (HasComponent<COwnedByPlayer>(data.Target) && GetComponent<COwnedByPlayer>(data.Target).Player != data.Interactor) return false;
  ...
  int num = (data.Attempt.Type == InteractionType.Act) ? 1 : (-1);
  Colour.Color = Color.HSVToRGB(H + 0.05f * (float)num, S, V);
  data.Context.Set(data.Interactor, Colour);
  ```
  It always writes `CPlayerColour` on the **interactor**. `CColourByOwner` (`KC/CColourByOwner.cs`) is an empty tag. `KC/PlayerColourView.cs` `UpdateView` only sends `ViewData { PlayerID }` for `CColourByOwner` + `COwnedByPlayer`, and the client paints `_Color0` from `Players.Main.Get(Player).Profile.Colour`, which is client-side player info, not ECS.
- How player colour reaches clients: `KC/InfoManagerUpdateView.cs` `PlayerInfoFromEntity` sets `result2.Colour = GetComponent<CPlayerColour>(user).Color` in the networked `InfoManagerViewData`. `PlayerView.ViewData` (`KC/PlayerView.cs`) has no colour field (Inputs, Speed, IsPaused, IsHolding, IsInteracting, Process, InputSource, PlayerID).

**Recommended implementation (milestone H, HQ lot):**

- Components (host):
  - `CFtfParkedTruck { int Truck }` on each parked truck appliance in the lot.
  - `CFtfTruckLook { int Hue }` with Hue an index 0..19 into the vanilla palette above. Defaults: red 0, yellow 3, green 7, blue 12. Put it on the per-truck lobby entity. It is carried into the match with `CSceneChangeData` alongside `CFtfCrewRequest`, the same way `FtfMatchStart.Prepare` already does.
- System `CycleTruckStripe : InteractionSystem, IModSystem`, a copy of `ChangeColour`:
  - `AllowActOrGrab => true`. Act gives +1 and Grab gives −1, which is the bedroom feel.
  - `IsPossible`: the target has `CFtfParkedTruck` (hard condition only, per the "IsPossible controls highlight" lesson).
  - `Perform`: step the hue in that direction until it reaches an index that no other truck holds. Also skip ±1 of other trucks' hues, because adjacent 0.05 hues look alike.
  - Optional: restrict use to players standing in that truck's zone (section 5). Put that check in `Perform` and log refusals.
- Reaching clients: the hue goes into the FTF lobby/HUD channel string (section 3).
  - Each truck's prefab (parked and in match) is one of four KitchenLib `CustomAppliance`s ("FTF Truck 1..4"), so the client knows the truck index from the prefab itself.
  - A MonoBehaviour on the prefab, `FtfTruckLook { int Index }`, reads the client cache and sets the stripe renderer's colour with a `MaterialPropertyBlock`. Vanilla uses the `_Color0` property (`PlayerColourView`). The stripe's material and shader property are **UNVERIFIED (needs in-game check)**.
  - No ECS component reaches clients by itself.

---

## 2. Restaurant name (Open research row 2)

**How vanilla does it**

- **Generate.** `FM/BeginRestaurant.cs` (both `OnUpdate` and `InitialiseRandomRestaurant`):
  ```csharp
  if (!flag && GameData.Main.TryGet<Dish>(cDishChoice.Dish, out var output) && !output.StartingNameSet.IsNullOrEmpty())
  {   string text = output.StartingNameSet.Random();
      Set(cItemLayoutMap.Layout, new CStartingName { Name = text }); }
  ```
  `Kitchen.GameData/KitchenData/Dish.cs`: `public List<string> StartingNameSet` (filled by splitting a localised string on `/`). KitchenLib exposes it as `CustomDish.StartingNameSet`.
- **Store.** `RM/SetNameFromFranchise.cs` `OnUpdate` runs once (guarded by `CHasRun`). It takes the name from `CFranchiseItem.Name` or `CStartingName` on `SKitchenLayout`, sets `SRestaurantStartingName { FixedString64 Name }` (`KM/SRestaurantStartingName.cs`), and writes it into **every** `CRenameRestaurant { FixedString64 Name }` (`KM/CRenameRestaurant.cs`, an `IApplianceProperty`).
- **Where it's drawn.** The vanilla Nameplate appliance (`AssetReference.Nameplate = -483535085`) is placed by the setting decorators at `Decorator.GetNameplateTile(frontDoor)` (`KC/CountrysideDecorator.cs`, `FarmDecorator.cs` and others).
- **Edit.** `KM/PseudoRenameNameplate.cs` is an `ApplianceInteractionSystem` with an empty `Perform`. It exists only so `IsPossible` is true, which gives highlight and `CBeingActedOnBy`. `KM/NameplateView.cs` `UpdateView` (a `ResponsiveViewSystemBase<ViewData, ResponseData>` over `CRenameRestaurant` + `CLinkedView`, **per entity**) reads the first actor's Act press:
  ```csharp
  if (Require<CAttemptingInteraction>(interactor, out var comp2) && comp2.Type == InteractionType.Act && !comp2.IsHeld && Require<CPlayer>(interactor, out var comp3))
      requestingInputSource = comp3.InputSource;
  SendUpdate(linked_view, new ViewData { RequestingInputSource = ..., RestaurantName = name.Name.Value, StartingRestaurantName = ... });
  if (ApplyUpdates(linked_view.Identifier, d => result = d, only_final_update: true)) name.Name = result.NewName;
  ```
- **Client side.** `NameplateView.UpdateData` sets `Nameplate.text` (a `TextMeshPro`) to `RestaurantName` (`StartingRestaurantName` if `!PlatformSettings.AllowUGC`). On the machine whose input source acted, it opens the text box:
  ```csharp
  TextInputView.RequestTextInput(base.Localisation["INPUT_TITLE_RENAME_RESTAURANT"], "", 24, HandleNewName);
  ```
  `HandleNewName` returns `ResponseData { NewName }` through `ISpecificViewResponse.SetCallback`. Without UGC it cycles the dish `StartingNameSet` names instead.
- **Text input.** `KC/TextInputView.cs` has a static API, `RequestTextInput(title, text, max_len, Action<TextInputState,string>)`. It locks **all** local input on that machine (`InputSourceIdentifier.Default.SetLock(PlayerLockState.NonPause)`), registers as input consumer, and handles the software keyboard. A mod can call it directly on a client.
- **Network.** `NameplateView.ViewData` and `ResponseData` are vanilla types, so they cross the network. Each nameplate entity gets its own response queue by view identifier. AP2's picker already shares `NameplateView.ResponseData` and only removes entries with its own identifier, so the two can coexist.

**Hazards with several `CRenameRestaurant` entities**

- `RM/CreateEndgameStatsEntity.cs` (a `GameOverSystem`) does `if (HasSingleton<CRenameRestaurant>()) ... GetSingleton<CRenameRestaurant>()`. With more than one nameplate, `GetSingleton` would throw. This runs only under `SGameOver`, which FTF must not use anyway (section 4). Whether `HasSingleton` returns false or true for several entities is **UNVERIFIED** (Unity Entities internals).
- `SetNameFromFranchise` overwrites every nameplate once at run start. FTF must write its truck names **after** it: a system that runs once `CHasRun` exists, or one ordered `[UpdateAfter(typeof(SetNameFromFranchise))]`.

**Recommended implementation (milestone H)**

- One FTF nameplate appliance per truck: a KitchenLib `CustomAppliance` cloning the vanilla Nameplate prefab, with `Properties = { new CRenameRestaurant() }`. Place it on the truck's apron or ring so only that team can reach it (players are confined).
  - Vanilla `NameplateView.UpdateView` and `PseudoRenameNameplate` then do the whole rename flow (text box on the right client, answer to the host, write to that entity) with **no FTF networking code**.
  - Whether the cloned prefab keeps a working `NameplateView` subview and its private `Nameplate` TMP reference is **UNVERIFIED**. If it doesn't, copy the vanilla GDO's `Prefab`, as AP2 does with the Workstation in `AttachDependentProperties`.
- Add `CFtfNameplate { int Truck }` to that entity. FTF reads the name from `CRenameRestaurant.Name` on it. The truck entity can mirror it into `CFtfTruckName { FixedString64 Name }` for the HUD and results.
- **Initial name.** `FtfSetTruckNames` (runs once, after `SetNameFromFranchise`) writes each truck's pun name into its nameplate's `CRenameRestaurant.Name`. Pick names at random per recipe with no duplicates. The source can be FTF's own list (roadmap) or `Dish.StartingNameSet` as fallback.
- **Setup only.** During Countdown and Service, remove `CIsInteractive` from the nameplate entities and add it back at setup.
  - `KC/AttemptInteraction.cs` only targets `CIsInteractive` + `CPosition` entities (`InteractivesQuery`), so no `CBeingActedOnBy` is created and `NameplateView.UpdateView` never opens the box.
  - If removing `CIsInteractive` breaks the view highlight, prune instead (an `InteractionSystem` in `HighPriorityInteractionGroup` that marks Act on `CFtfNameplate` as performed during service). **UNVERIFIED** which one is cleaner.
- **Truck side text.** Every client draws the name from the HUD channel string (section 3) on a TMP in the `FtfTruckLook` MonoBehaviour. Set fonts lazily (the TMP lesson). The nameplate itself also shows the name through vanilla.
- **Max length** is 24, from the vanilla call. Without UGC, vanilla cycles the dish `StartingNameSet` names, so FTF trucks would show vanilla dish names on such platforms. That is acceptable.

---

## 3. Text and bars in the world and on the HUD

**Channel (one for all of FTF's HUD)**

- Host singleton `SFtfHudChannel : IComponentData, IModComponent`.
- Register with KitchenLib's `ViewUtils.RegisterView("FoodTruckFrenzy.Hud", typeof(SFtfHudChannel), typeof(FtfHudView), ViewMode.Screen, new Vector3(0.5f, 0.95f, 0f))`. That overload exists in `KL/KitchenLib.Systems/ViewCreator.cs` (`RegisterView(string, Type, Type, ViewMode, Vector3)`). `EnsureView` keeps exactly one entity with `CDoNotPersist`, `CPersistThroughSceneChanges` and `CRequiresView`.
- `FtfHudView : UpdatableObjectView<AchievementDistributionView.ViewData>`. The vanilla type is `KC/AchievementDistributionView.cs` `public struct ViewData : IViewData { [Key(0)] public string Achievement; }`. It has **no** `ICheckForChanges`, so the host system must be a plain `ViewSystemBase` that compares the last string itself and sends on change plus once a second. That is exactly AP2's `SmartGrabberPickerView.UpdateView`.
- Host system `SendFtfHud : ViewSystemBase, IModSystem` builds the whole string every frame. All values are host-computed:

  ```
  FTF1|<matchId>|<phase S/C/V/E/R>|<secondsLeft x10 int>|<day>|<finalDay>|<suddenDeath 0/1>
     |T<i>:<hue>;<rep or -1 if hidden>;<line len>;<state run/out/inert>;<crew>;<name, '|' and ';' escaped>   (one per truck)
     |P:<playerId>=<truck or -1 spectator>,...
     |M:<truck>=<money>,...
     |B:<banner payload or empty>
     |X:<results payload or empty>
  ```

  - Phase: Setup, Countdown, serVice, End-of-day banner, Results.
  - Clients parse it into a static `FtfClientState`.
  - Money for every truck is in the wire. Only the local truck's money is *drawn*. Hiding money from modders is out of scope.
- One string at about 10 Hz (only when it changes) is well within what AP2 already sends.

**(a) Top HUD strip.**

- `FtfHudView.OnGUI` draws the strip with IMGUI, the same technique as ARM's `OrderDisplayHudView` (`AdvancedRestaurantMechanics/src/OrderDisplay/OrderDisplay.cs`, `OnGUI`). One box per truck: stripe colour from the hue index, name, reputation bar (rep / 100), line length. Grey it if the truck is out.
- Day X of N and the timer:
  - Either draw them in the strip,
  - or patch the vanilla day label. `KM/DayDisplayView.cs` `UpdateData` writes `Day.text = $"{arg} {num}"` and `Preparation.text` (private `TextMeshPro Day`, `Preparation`). A client-side Harmony postfix on `DayDisplayView.UpdateData` can overwrite them via reflection with "Day X / N" and "Setup 1:23" or "3". A postfix only fires when vanilla data changes, so `FtfHudView.Update` must also rewrite those TMPs each frame (cache the `DayDisplayView` with `FindObjectOfType`).
- Countdown: draw large in the centre from the same channel.

**(b) Own truck money where vanilla shows money.**

- `RM/MoneyDisplayView.cs`: the host `UpdateMoneyDisplayView` sends one broadcast `ViewData { int Money = SMoney }` for the single `CMoneyDisplay` view created by `RM/CreateNewKitchen.cs` (`AddNewView<CMoneyDisplay>(ViewType.MoneyDisplay, ...)`). The client does `MoneyNumber.text = $"{Data.Money}"` (private `TextMeshPro MoneyNumber`). A broadcast can't differ per client, so the substitution must happen on the client:
  - Harmony prefix on `MoneyDisplayView.UpdateData` that returns `false` when `FtfClientState.Active`.
  - In `FtfHudView.Update`, find the local truck and write `MoneyNumber.text` by reflection. The local truck is the first `P:` entry whose player ID has `Players.Main.Get(id).IsLocalUser`, the same test vanilla views use (for example `ProfileEditorView.UpdateData`).
  - A local co-op pair split across two trucks on one screen sees the first local player's truck. This is an edge case to accept.

**(c) Results screen.**

- `X:` payload: placement order, then per truck its index, name, hue, final rep, served and lost.
- `FtfHudView.OnGUI` draws it full screen.
- The host keeps the run alive (no `SGameOver`, section 4) for N seconds or until the host presses a key, then transitions to HQ. Vanilla `RM/EndgamePopupView.cs` is tied to the vanilla game-over flow and is not reusable.

**(d) End-of-day banner.**

- `B:` payload: day number and per truck served, lost and rep delta.
- It is set by the host at `SIsNightFirstUpdate` and cleared after the banner time, when Setup starts.

**Other vanilla views that can carry data (vanilla types, so they cross the network)**

- `NameplateView.ViewData` (2 strings and an int, `ISpecificViewData` to a `NameplateView` subview).
- `GenericPromptIndicatorView.ViewData` (`FixedString64 AdditionalInfo`).
- `LoadLocationView.ViewData` (strings).
- `CustomerNameSubview` (string).
- `GroupSelectorView.ViewData` (`Bounds`, `float Progress`, `bool`); see section 5.
- `BlueprintView.ViewData`, `RerollBlueprintView.ViewData` and `ApplianceInfoView.ViewData` carry `int PlayerMoney`; see section 7.

`AchievementDistributionView.ViewData` is the only free-form string that is not tied to a specific subview type, so it is the one to use for the channel. Whether all of these are in the generated union is confirmed only for the two AP2 uses. Check after any game update.

---

## 4. Phases

**Vanilla start of day.** `RM/StartNewDay.cs` (`NightSystem`, `TimeManagementGroup`, `[UpdateAfter(AdvanceTime)]`) `OnUpdate`:

```csharp
if (HasSingleton<SGameOver>() || base.Time.IsPaused || !RequireRecalculation.IsEmpty || !CarriedAppliances.IsEmpty || !PreventStartDay.IsEmpty || !HasSingleton<SStartDayWarnings>()) return;
if ((Has<STriggerStartDay>() || (!TableSize.IsBlocking() && !PlayersNotReady.IsBlocking() && !MoreThanOneTable.IsBlocking())) && !PostUnopened.IsBlocking())
{   ... Clear<STriggerStartDay>(); Clear<SStartDayWarnings>();
    if (!Has<SPracticeMode>()) Persistence.FullWorld.Save(base.World.EntityManager, entityContext.Get<SSelectedLocation>().Selected.Slot);
    BecomeDay(); }
```

- `BecomeDay` does four things: `SDay = Day + 1`, `Set<SIsDayFirstUpdate>()`, `Set<SIsDayTime>()`, `Clear<SIsNightTime>()`. It also creates `SPerformTableUpdate { EnforcePaths = true, PathingSource = SPerformTableUpdate.DefaultPathingSource }` if missing.
- `CarriedAppliances` is `CHeldAppliance`. `PreventStartDay` is `CPreventStartDayPost`, which only parcels carry (`RM/PostHelpers.cs` `CreateApplianceParcel` and `CreateIngredientParcel`).
- `RM/CreateStartDayWarning.cs` (`NightSystem`) creates the `SStartDayWarnings` + `CPlayersReadyToStart` + `CCaptureInput { AllUsers = true }` + `CCapturePassthrough` entity with `ViewType.StartDayMessage` at screen (0.5, 0.95). This is the hold-to-ready UI.
- `RM/ManageStartDayWarnings.cs` (`TableUpdatesGroup`, `RequireSingletonForUpdate<SStartDayWarnings>`) fills in:
  - `PlayersNotReady` from `CPlayersReadyToStart.Ready`,
  - `TableSize`, `MoreThanOneTable` and `PopupsOpen`,
  - `PostUnopened` from `CPreventStartDayPost`, `CUnlockSelectPopupResult` and `CUnlockSelectPopup`,
  - `PlayersInCraneMode` as a warning only.

**Recommended phase hooks (milestone E). Every patch below checks `FTFFeatures.IsMatch`.**

| Concern | Hook |
|---|---|
| Vanilla start of day | Prefix `StartNewDay.OnUpdate`, return `false`. FTF `FtfStartDay` (NightSystem, `TimeManagementGroup`, `[UpdateAfter(typeof(AdvanceTime))]`) does `BecomeDay`'s four writes plus the `SPerformTableUpdate` when the Countdown reaches 0. Before that, the same system puts every `CHeldAppliance` back on a free tile of its truck's apron and opens or destroys parcels on the aprons. Vanilla `RM/CreateItemReturns.cs` would drop returns at the layout's min corner, outside every truck, so it is not usable here. |
| Ready-up UI | Prefix `CreateStartDayWarning.OnUpdate`, return `false`. With no `SStartDayWarnings`, `ManageStartDayWarnings` doesn't run (`RequireSingletonForUpdate`) and no hold-to-ready popup or input capture exists. Its other readers are `StartNewDay` (replaced), `StartPracticeMode` (disabled) and `ResetTableWarning`. **UNVERIFIED** that `ResetTableWarning` tolerates the singleton being absent. |
| Setup timer, ready pads, countdown | FTF singleton `SFtfPhase { Phase, float Remaining }`. A NightSystem sets Remaining on `SIsNightFirstUpdate`. Ready pads are in section 5. |
| Practice mode | There are three entry points. (1) `RM/CreatePracticeTrigger.cs` `OnUpdate` spawns `AssetReference.PracticeModeTrigger` at `GetPracticeTile()`: prefix, return `false`. (2) `RM/StartPracticeMode.cs` (`ApplianceInteractionSystem`) on `CTriggerPracticeMode` sets `CRequestPracticeMode`, then requests the popup. (3) `KC/PlayerManager.cs` `HandleRequest`, `case GameStateRequest.StartPractice: Set<CRequestPracticeMode>()` (pause menu). For (2) and (3), prefix `StartPracticeMode.OnUpdate`: destroy any `CRequestPracticeMode` entity and return `false`. `RM/StartPracticePopup.cs` `HandleDecision` is the only place that sets `SPracticeMode` + `STriggerStartDay`, so with no request no popup ever opens. |
| Morning autosave and the "continue run" slot | Every full-world write goes through `KP/FullWorldSaveSystem.cs` `Save(EntityManager from_manager, int slot)`. The callers are listed below the table. **One Harmony prefix on `FullWorldSaveSystem.Save`** returns `false` (with `__result = false`) when `from_manager` has `SFtfLot`/`SFtfMatch`. That covers all callers, and an FTF match never touches a slot. Also replace `StartNewDay`, as above. |
| End-of-day summary | Prefix `RM/CreateEndOfDayPopup.cs` `OnUpdate`, return `false` (`StartOfNightSystem` in `EndOfDayProgressionGroup`). This also skips its player-count money bonus (`DifficultyHelpers.MoneyRewardPlayerModifier`) and rent statuses on `SMoney`, which FTF doesn't want anyway. With no `CPopup`, `HandleNewShop`'s `Blockers` (`CProgressionOption`, `CProgressionRequest`, `CPopup`, `FindBonusUnlocks.SIsShowing`) clear. |
| Day clock and closing time | `RM/AdvanceTime.cs`: while `SIsDayTime` and `!ForcePause`, `TimeOfDayUnbounded += dt / DayLength`. It calls `BecomeNight()` only when `TimeOfDayUnbounded >= 1f && CustomerGroups.IsEmpty`. It is skipped under `SGameOver` or `SPracticeMode`. Keep it. "No new customers after closing" and "lines stay until served or lost" are already how it works. To freeze the clock (results, sudden-death transitions), set `STime.ForcePause = true`. |
| Restart day | `RM/RestartDay.cs` loads the slot autosave through `SceneType.LoadFullAutosave` (`KC/CreateSceneAutosaveLoad.cs`: `Persistence.FullWorld.Load(..., value.Selected.Slot)`, which falls back to `Session.ResetGame()`). With FTF never saving, that slot may hold an **older, unrelated run**. Prefix `RestartDay.OnUpdate` in FTF: destroy `CRestartDayEvent`s and return `false`. Also make sure `COfferRestartDay` (`RM/CheckGameOverFromLife.cs`) can't appear; vanilla lives are already suppressed. |
| End of match, back to HQ | Don't use `SGameOver`. `RM/ReturnToFranchise.cs` is a `GameOverSystem` that, on the first frame `SGameOver` exists, calls `StartSceneTransition(SceneType.Postgame)`. That is the vanilla game-over and Postgame flow with exp grant (`FM/AcceptExp.cs`). `CreateEndgameStatsEntity`, `CustomersLeaveOnGameOver`, `RemoveToolsAtGameOver` and `RemoveShoesAtGameOver` also run. Instead: mark `SFtfMatch.Ended`, set `STime.ForcePause`, show results (section 3c), then call `StartSceneTransition(SceneType.Franchise)` from an FTF `GenericSystemBase` (protected helper, `KC/GenericSystemBase.cs`). That is exactly what `KC/QuitToLobbyPopup.cs` `HandleDecision` does. **The current interim `EliminateTrucksAndEndMatch` (creates `SGameOver` + `CGamePauseBlock`) therefore lands in Postgame, not HQ. Replace it in E.** |

The callers of `FullWorldSaveSystem.Save`:

- `RM/StartNewDay.cs` (morning);
- `KC/PerformSaveRequests.cs`, `case SaveType.AutoFull`;
- `RM/FullSaveAtNight.cs`, which adds `CRequestSave { SaveType = SaveType.AutoFull }` on the first non-paused night frame, **including night 0 right after the restaurant is created**. That is the write that puts a new run into the "continue" slot;
- `RM/StartPracticePopup.cs` `CreateNewPopup`;
- `KC/PlayerManager.cs` `HandleRequest`, `case GameStateRequest.QuitToLobby` (guarded only by `SPreventSaving`, which `RM/PreventSavingDuringDay.cs` sets only during the day).

`FM/BeginRestaurant.cs`'s `SaveType.Auto` saves progression only (`Persistence.Progress.Save`), not a slot. The slot is chosen in HQ: `FM/CreateLocationsRoom.cs` `OnUpdate` selects the first `SaveState.Empty` slot into `SSelectedLocation`, or sets `Valid = false` when all 5 are full. Because the prefix makes FTF write nothing, the selected slot stays as it was.

---

## 5. Standing-area triggers

**How the HQ start pad works**

- `FM/CreateFranchise.cs` `CreateStartSelector` creates an entity with these components:
  - `SBeginGameSelector`,
  - `CGroupSelector { Bounds = new Bounds(LobbyPositionAnchors.StartMarker, new Vector3(6f, 10f, 2f)) }`,
  - `CMaintainInView { Radius = 4 }`,
  - `CRequiresView { Type = ViewType.GroupSelector }`.
- `KC/UpdateSelectorProgress.cs` (`GenericSystemBase`, Burst lambda over `CGroupSelector`, players = `CPlayer` + `CPosition` + `CItemHolder`):
  ```csharp
  bool flag2 = player_positions.Length > 0;
  for (...) if (!selector.Bounds.Contains(player_positions[i]) || player_held[i].HeldItem != default(Entity)) { flag2 = false; break; }
  if (flag2 && flag /*CSelectorEnabled*/) selector.Progress += dt * 0.5f; else selector.Progress -= dt * 3f;
  if (selector.Progress >= 1f && flag) ecb.AddComponent<CSelectorActivated>(e);
  ```
  It is all-or-nothing over **every** player, requires empty hands, and **never reports which players** are inside.
- `FM/BeginRestaurant.cs` runs on `SBeginGameSelector` + `CSelectorActivated` + `CGroupSelector` (`RequireForUpdate(Selectors)`). `FM/ActivateBeginSelector.cs` toggles `CSelectorEnabled`.
- View: `KC/GroupSelectorView.cs` `UpdateView` sends `ViewData { Bounds, Progress, IsActivated }`, a vanilla type. The client draws a border rectangle at the bounds and a fill whose width is `Progress * size.x`.

**Answer.**

- The vanilla **logic** can't be reused for per-truck pads or team zones: it counts all players and doesn't say who.
- The vanilla **view** can. Any entity with `CGroupSelector` + `CRequiresView { Type = ViewType.GroupSelector }` gets the fill drawn on every client.

**Recommended implementation**

- Components:
  - `CFtfReadyPad { int Truck }` (match) and `CFtfTeamZone { int Truck }` (HQ lot), each with `CGroupSelector { Bounds }` and `CRequiresView { Type = ViewType.GroupSelector }`.
  - **No** `CSelectorEnabled`, so vanilla never adds `CSelectorActivated`. Without it, vanilla `UpdateSelectorProgress` only decays `Progress` (−3·dt, clamped at 0) each frame.
  - Bounds use a y-size of 10, like vanilla, so `Contains` ignores height. The ready pad is 2 tiles: `size = (2, 10, 1)` or `(1, 10, 2)`.
- One FTF host system `UpdateFtfZones` with `[UpdateAfter(typeof(UpdateSelectorProgress))]`. Both are default-group `GenericSystemBase`s, which is **UNVERIFIED** but likely. Each frame it:
  - tests each `CPlayer` `CPosition` against each zone's `Bounds` (one zone per player),
  - writes membership to a `DynamicBuffer<CFtfZoneMember { int PlayerId }>` on the zone,
  - overwrites `CGroupSelector.Progress` with the value FTF wants shown. For a ready pad: 1 when the whole live crew stands on it, else crew-on-pad / crew. For an HQ zone: the global launch progress while the start rule holds, else members / 2.
  - Writing after the vanilla system means FTF's value is what `GroupSelectorView.UpdateView` sends.
- HQ start rule (G): all players in zones, at least 2 occupied, none above 2, each occupied truck has a card on its pedestal. While it holds, advance a launch timer. When it completes, run the `FtfMatchStart.Prepare` + `StartSceneTransition(SceneType.Kitchen)` path (as `BeginRestaurant` does) and write `CFtfCrewRequest` from the zone buffers.
- Whether `ViewType.GroupSelector` renders inside the Kitchen scene is **UNVERIFIED**. The view system is in `Kitchen.Common`, so it should.

---

## 6. Carried items and pedestals in HQ

**Vanilla**

- `FM/CreateDishOptions.cs` `CreateFoodSource`:
  - creates a `DishPedestal` appliance (`CCreateAppliance { ID = AssetReference.DishPedestal }` + `CPosition` + `CDishSource` + `CItemHolder`);
  - creates a `DishPaper` item (`CCreateItem { ID = AssetReference.DishPaper }` + `CHeldBy` + `CHome`);
  - links them both ways (`CItemHolder.HeldItem`, `CHome = pedestal`) and adds `CDishChoice { int Dish; FixedDishReason Reason }` (`KM/CDishChoice.cs`).
- `FM/DishChoiceView.cs` `UpdateView` sends `ViewData { int Dish }` (`ISpecificViewData`) for every `CLinkedView` + `CDishChoice`, so the paper draws its dish **on every client** with no extra work.
- The layout pedestal is the same idea with `CItemLayoutMap { Layout }` (`KM/CItemLayoutMap.cs`, filled by `FM/HandleLayoutRequests.cs`). `FM/BeginRestaurant.cs` reads the selected pedestal's held item.
- Carrying uses the generic transfer pipeline (`KC/TakeFromHolder.cs`): `TransferInteractionProposalSystem` in `ItemTransferPropose` creates two proposals, holder to player and player to holder (swap/drop). Proposals are `CItemTransferProposal { Status, Source, Destination, Item, ... }` (`KC/CItemTransferProposal.cs`) plus `CInteractionTransferProposal { Interactor, ... }`.
- Vanilla vetoes proposals in group `ItemTransferEarlyPrune` (`KC/ItemTransferEarlyPrune.cs`). `KC/PruneByLocks.cs` is the template:
  ```csharp
  if (proposal.Status != ItemTransferStatus.Pruned) { if (Has<CDemoLock>(proposal.Item)) proposal.Status = ItemTransferStatus.Pruned; ... proposal.PrunedBy = this; }
  ```
- Returning home: `KC/HolderHelpers.cs` `GoHome(EntityManager, Entity item)` moves an item from its current holder back to `CHome.Holder` (it needs the current `CHeldBy.Holder` to be a live entity).
- Player leaving: `KC/RemovePlayers.cs` adds `CReturnItem` to the held item, then destroys the player. In HQ, `FM/CreateItemReturns.cs` then places it in an `ItemReturnAppliance` at (-1,0,-5)+x, which is not the recipe table.

**Recommended implementation (milestone G)**

- **Recipe table.** One holder appliance per eligible dish: a KitchenLib `CustomAppliance` with `CItemHolder` and `CItemHolderFilter { AllowAny = true }`, or a clone of `DishPedestal`. Whether the vanilla `DishPedestal` asset has a holder filter is **UNVERIFIED**, so define your own.
  - On it, put a card created exactly like `CreateFoodSource`: `CCreateItem DishPaper`, `CHeldBy`, `CHome = slot`, `CDishChoice { Dish }`.
  - Tag the card `CFtfRecipeCard`. **Don't** add `CDishSource` to FTF slots. `BeginRestaurant` uses `CDishSource` holders for its random-dish list, and `SDishPedestal` is the vanilla office pedestal.
- **Truck pedestal.** One per parked truck: a holder appliance with `CFtfTruckPedestal { int Truck }`.
- **Owner tracking** (FranchiseSystem, host):
  - Each frame, for every `CFtfRecipeCard` whose `CHeldBy.Holder` has `CPlayer`, set `CFtfCardCarrier { PlayerId }`.
  - When a card sits on a `CFtfTruckPedestal` and has no `CFtfCardOwner`, set `CFtfCardOwner { PlayerId = carrier }`.
  - When it is back on a table slot or in hand, remove `CFtfCardOwner`.
  - The truck's recipe is the `CDishChoice.Dish` of the card on its pedestal.
- **Lock** (`[UpdateInGroup(typeof(ItemTransferEarlyPrune))]` system, host). For each `CItemTransferProposal` + `CInteractionTransferProposal`, prune when:
  - `proposal.Source` has `CFtfTruckPedestal`, the item has `CFtfCardOwner`, and the interactor's `CPlayer.ID != owner`. This covers take and swap, because the swap's take side also has the pedestal as Source.
  - Or `proposal.Item` is a `CFtfRecipeCard` and `proposal.Destination` is neither a player, a `CFtfTruckPedestal`, nor its own `CHome` slot. This keeps cards out of bins, counters and other slots.
  - Optional: prune placing onto a pedestal of a truck whose zone the player isn't in.
  - Set `Status = ItemTransferStatus.Pruned; PrunedBy = this;`.
- **Leaver returns the card** (FranchiseSystem, host):
  - For each card on a pedestal whose `CFtfCardOwner.PlayerId` matches no live `CPlayer.ID`, move it home: set the pedestal's `CItemHolder` to default, the slot's `CItemHolder` to the card, and the card's `CHeldBy` to the slot. That is what `GoHome` does; call `GoHome` itself when the current holder is alive.
  - Cards with `CReturnItem` (the leaver was carrying one): remove `CReturnItem` and do the same manual move, because the old holder (the player) is destroyed and `GoHome`'s `Set(comp.Holder, ...)` would hit a dead entity.
  - In case vanilla `CreateItemReturns` gets there first (system order **UNVERIFIED**), also send home any card whose holder is an `AssetReference.ItemReturnAppliance`.

---

## 7. Money, blueprints, rerolls

**Every read and write of `SMoney`** (`KM/SMoney.cs`, `int Amount`; `RM/ManageStatus.cs` creates it at 0 if missing):

| Site (method `OnUpdate` unless noted) | Does | FTF action |
|---|---|---|
| `KM/GroupHandleAwaitingOrder.cs` (`UpdateCustomerStatesGroup`) | **Customer pays.** When a group's order completes: `num2 = (reward * settings.Ordering.PriceModifier).ProbabilisticRound(); reward += num2; ... profit += reward; reward.Amount = 0;`. At the end of `OnUpdate`, `SMoney += profit.ProbabilisticRound()`. `CGroupReward` is filled earlier by `KM/GrantMoneyForSatisfactions.cs` `GrantReward` (dish `Reward` + `ItemGroup.Rewards`) | **Swap around it.** FTF system `[UpdateBefore(GroupHandleAwaitingOrder)]` in the same group records `SMoney` and each `CFtfCustomer` group's `CGroupReward`. FTF system `[UpdateAfter]`: `delta = SMoney - before`, restore `SMoney = before`, and credit `delta` to the trucks of the groups whose `CGroupReward` went from >0 to 0, split in proportion to their old reward. This is exact when one group pays per frame. Apply the handicap multiplier there |
| `RM/PurchaseAfterDuration.cs` | Blueprint buy. At most one per frame (`performed_purchase`): `sale.Price > player_money` skip, else `player_money.Amount -= sale.Price`, the letter becomes a held appliance, plus rebuy/refresh chances. Writes `SMoney` | **Replace**: copy the lambda body as an FTF system that charges the truck owning the letter, found from its position (section 7 note) |
| `RM/PreventDurationByCost.cs` | Adds or removes `CIsInactive` on `CForSale` letters (`sale.Price <= player_money`) and on `CRerollShopAfterDuration` triggers (`cost <= player_money`, cost = `SRerollCost`), so unaffordable holds don't progress | **Replace** with a per-truck version (truck money, truck reroll cost) |
| `RM/RerollShopAfterDuration.cs` | `if (duration.Active && money >= cost && duration.Remaining <= 0f) { money -= cost; cost = DifficultyHelpers.IncreasedRerollCost(cost); reroll = true; }`, then sets `SMoney` and `SRerollCost` and creates `CShopRerollRequest` | **Replace**, see rerolls |
| `RM/ApplyMoneyGrants.cs` | At night, sums unclaimed `CMoneyGrant` (an appliance/plant property) into `SMoney` | Replace per truck by the grant entity's position, or remove those appliances from the FTF shop and skip it |
| `RM/GrantMoneyAfterDuration.cs` | Appliances with `CGrantMoneyAfterDuration` add `reward.Amount` | Replace per truck by position, or remove from the shop and skip |
| `RM/BringNextCustomerAfterDuration.cs` | Booking desk: **jumps the shared clock** to the next scheduled customer and pays `3 + day/2` (ARM notes) | Remove the booking desk from the FTF shop and skip the system. Jumping the shared clock would be wrong in PvP |
| `RM/GrantMinimumMoney.cs` (`GameSystemBase`) | `SMoney = max(SMoney, sum CMinimumMoney)` (rosemary plant, `CMinimumMoney` property) | Skip in FTF and remove from the shop |
| `RM/ProvideStartingMoney.cs` | Only with `RestaurantStatus.FreeMoneyOnStart`: +50 once (`SProvided`) | Starting money, see below |
| `RM/ProvideTreatMoney.cs` | Only with `HalloweenTreatFreeMoney` | Ignore; the FTF setting has no such status |
| `RM/ClearMoneyAtStartOfDay.cs` | Only with `RestaurantStatus.ClearMoneyAtStartOfDay` | Ignore |
| `RM/CreateEndOfDayPopup.cs` | Player-count bonus and rent | Skipped (section 4) |
| `RM/UpdateMoneyTracker.cs` (`StartOfDaySystem`) | Reads `SMoney` into `SMoneyEarningsTracker` | Harmless |
| `RM/EffectExtensions.cs` | Unlock effects with `Money` | No cards; harmless |
| `RM/MoneyDisplayView.cs` | HUD money | Client override (section 3b) |
| `KM/BlueprintView.cs` `UpdateBlueprintView` | Sends `ViewData { PlayerMoney = SMoney, Price, ... }` per letter; the client tints affordability | **Replace** the host system with an FTF copy that sends the same vanilla `ViewData` with the letter's truck money (`SendUpdate(linked_view, data, MessageType.SpecificViewUpdate)`) |
| `KM/ApplianceInfoView.cs` `UpdateView` | Same for the info card's price tag (`PlayerMoney`) | Replace the same way |
| `RM/RerollBlueprintView.cs` `UpdateView` | `ViewData { Price = SRerollCost, PlayerMoney = SMoney }` | Replace the same way, with the truck's reroll cost and money |

Why not just swap `SMoney` around every system: `PurchaseAfterDuration`, `PreventDurationByCost`, `RerollShopAfterDuration` and the three views loop over **all** letters and triggers in one `OnUpdate`, so one swapped value can't be right for several trucks. Swap only where the effect can be attributed afterwards: `GroupHandleAwaitingOrder`.

**Truck lookup.** A host static `FtfTrucks.TruckAt(Vector3)` returns the truck whose truck, apron and ring rectangle contains the tile. Store the result on letters and triggers as `CFtfTruckOwned { Truck }` when they appear, so later lookups are cheap.

**Starting money.** Vanilla gives 0 unless the setting has `FreeMoneyOnStart` (+50, `ProvideStartingMoney`); no other starting grant exists in code. Which vanilla settings carry that status is asset data, **UNVERIFIED**. FTF: `CFtfTruckMoney { int Amount }` starts at the config value, defaulting to what vanilla would give (read `HasStatus(FreeMoneyOnStart)` in FTF once). Keep `SMoney` fixed (for example 0) during a match.

**Blueprint letters.**

- `RM/CreateShopRequests.cs` (`EndOfDayProgressionGroup`, `OrderFirst`) runs on `SIsNightFirstUpdate`.
  - Normal days: it makes `Max(1, TotalShopCount(day) - sum CRemovesShopBlueprint)` `CNewShop` requests (staples first).
  - Days `% 5 == 0`: 8 decoration + 2 special + 6 decor.
- `RM/HandleNewShop.cs` (`NightSystem`, after it) runs when there is no blocker. For each `CNewShop`:
  - It picks a shuffled `CShopBuilderOption` that is not `IsRemoved`, not already offered **this pass** (`TmpOffered`, cleared once per `OnUpdate`), matches the tags and passes the upgrade roll.
  - Position is `component.Location` when `FixedLocation`, else `FindTile(ref placed_tile, GetPostTiles())`.
  - It calls `PostHelpers.CreateBlueprintLetter(EntityManager, pos, applianceId, discountMult, forcePrice)` (closed letter: `CLetter`, `CLetterBlueprint { Price = PurchaseCost * mult }`, `CShopEntity`), or `CreateOpenedLetter` if `StartOpen`.
- `GetPostTiles` (`KC/GenericSystemBase.cs`) uses the rows beside the front door, or inside with `Pref.LettersSpawnInside`.

**Recommended:**

- Prefix `CreateShopRequests.OnUpdate`, return `false`. FTF's own `EndOfDayProgressionGroup` system on `SIsNightFirstUpdate` creates, for each running truck, 3 `CNewShop { Tags = ShoppingTagsExtensions.DefaultShoppingTag (Basic for staples), FixedLocation = true, Location = apron tile i }`. `HandleNewShop` is **not patched**: the fixed location puts each letter on its own apron.
- Create one truck's requests per frame. `TmpOffered` is reset per `OnUpdate`, so this stops the trucks from blocking each other's offers. Creating all at once means no two trucks get the same appliance on the same night. Pick the behaviour you want.
- FTF's `ShopBuilderFilter` (`ShopOptionGroup`, `IsRemoved = true`) applies the removal list, as ModCommon's `FeatureShopFilter` does.
- A `StartOfDaySystem` destroys unbought letters (`CShopEntity` with `CLetterBlueprint` or `CApplianceBlueprint`, not held) so they are gone when the day starts.

**Rerolls.**

- `RM/CreateRerollTrigger.cs` makes one `AssetReference.ShopRerollTrigger` at `GetRerollTile()` (front door +3). `RM/CreateRerollCostTracker.cs` sets `SRerollCost { Cost = 10 }` once. `DifficultyHelpers.IncreasedRerollCost` (`KC/DifficultyHelpers.cs`) is `cost + 10`. Nothing in code resets `SRerollCost`, so the vanilla reroll price climbs for the whole run.
- `RM/HandleShopReroll.cs` destroys **every** letter and blueprint and recreates a `CNewShop` at each one's position (`StartOpen = true`; Decoration tags on day % 5).
- FTF:
  - Prefix `CreateRerollTrigger.OnUpdate`, return `false`. Spawn one `ShopRerollTrigger` per truck on its apron (`CCreateAppliance` + `CPosition` + `CFtfTruckOwned`).
  - Add `CFtfRerollCost { int Cost = 10 }` per truck.
  - The replaced `RerollShopAfterDuration` charges the trigger's truck, climbs that truck's cost with `IncreasedRerollCost`, and itself destroys only that truck's letters and blueprints and recreates `CNewShop { FixedLocation = true, Location = old pos, StartOpen = true, Tags = DefaultShoppingTag }`. Never create `CShopRerollRequest`, so vanilla `HandleShopReroll` stays idle.
  - That the trigger asset carries `CRerollShopAfterDuration` + `CTakesDuration` is inferred from the system queries; **UNVERIFIED**.

**Client money.** Section 3b. `MoneyPopup` (`CMoneyPopup` from `GroupHandleAwaitingOrder`) still shows "+$" over the paying customer for everyone; that is acceptable.

---

## 8. Spectating with interaction off

**Vanilla crane mode**

- `RM/SetCraneStatus.cs` `OnUpdate`:
  ```csharp
  displayClass.remove_all_cranes = Has<SIsDayTime>() || !Has<SIsNightTime>() || !Has<SKitchenMarker>();
  // per player with CPlayer + CIsInteractor + CRequiresView:
  if (crane) { interactor.InteractionOffset = 0f; view.Type = ViewType.PlayerCrane; } else { interactor.InteractionOffset = 0.7f; view.Type = ViewType.Player; }
  // changed players: Unset<CIsCraneMode> if remove_all_cranes; Set<CRemoveView>(player)
  ```
- Crane mode is entered by `RM/ActivateCraneModeViaPing.cs` (holding ping, needs `CUpgradeAdvancedBuildMode`).
- **Crane mode does not turn interaction off.** It only zeroes the interaction offset. It is the advanced-build cursor, for moving appliances from above.
- `KC/PlayerCraneMovementComponent.cs` is the crane prefab's mover (rigidbodies, mouse target).
- No camera code reacts to crane mode; the camera keeps framing `CMaintainInView` targets. Players carry only `CMaintainWhenOutOfBounds { Radius = 2 }` (`KC/Player.cs` `CompleteJoining`).

**Interaction off.** `KC/AttemptInteraction.cs`: the per-player lambda's query requires `CInputData`, `CIsInteractor`, `CPosition` and `CPlayer`. `CIsInteractor` is added only once, in `Player.CompleteJoining`. A player without `CIsInteractor` can't make any interaction attempt (Act, Grab, ping targets).

**Recommended (milestone E)**

- On elimination, or for a late joiner:
  - drop the held item (`CReturnItem` won't work well; FTF places it on the apron or destroys it);
  - add `CFtfSpectator`;
  - **remove `CIsInteractor`** (remember its values to restore it at match end; vanilla defaults are `InteractionOffset 0.7`, `Radius 0.7`, `Mode Items`);
  - set `CRequiresView.Type = ViewType.PlayerCrane` and add `CRemoveView` so the view is rebuilt, as vanilla does.
- Because `SetCraneStatus`'s query requires `CIsInteractor`, it no longer touches spectators, so no patch is needed for daytime. Still prefix `SetCraneStatus.OnUpdate` to skip in FTF if non-spectators must never enter crane mode.
- FTF's confinement (`EnforcePlayerBounds`-style) must exempt `CFtfSpectator`, or confine them to the customer area. The camera already frames the whole lot by the layout `CMaintainInView` markers (`RM/CreateNewKitchen.cs`, per the RoT notes), so spectators need no camera work.
- **UNVERIFIED (needs in-game check):** whether the crane prefab moves freely by day, whether it collides with trucks, and whether `ManagePlayerCanPickUp` (`RM/ManagePlayerCanPickUp.cs`, which also queries `CIsInteractor`) or other systems misbehave with a player lacking `CIsInteractor`. Fallback: keep `CIsInteractor` and prune every `CInteractionTransferProposal` and every `InteractionSystem` attempt from spectators (an `HighPriorityInteractionGroup` system that marks their attempts performed).

---

## 9. Disconnects and joins

- **Player entity.**
  - `KC/Player.cs` `StartJoining` creates `CJoiningPlayer` + `CPlayer { ID = Identifier.PlayerID, Index, InputSource }` + `CPlayerColour` + `CPersistThroughSceneChanges`.
  - `CompleteJoining` adds `CInputData`, `CIsInteractor`, `CItemHolder`, `CUnplacedPlayer`, `CPosition.Hidden`, the view and so on.
  - `KC/PlayerManager.cs` keeps `Dictionary<InputIdentifier, Player>`. `GetPlayer(id, ...)` looks up by `PlayerID` and assigns `GetLeastUnusedIndex()`.
  - On disconnect, `Player.Disconnect` creates `CDisconnectPlayerEvent`. `KC/RemovePlayers.cs` adds `CReturnItem` to the held item and **destroys the player entity**, so every FTF component on it (`CFtfCrew`) is lost.
- **Identity across a reconnect.**
  - `InputIdentifier { SourceIdentifier InputSource; int PlayerID }` (`KC/InputIdentifier.cs`). `PlayerID` comes from the client's input data (`update.Data.User` in `HandleNewInputData`), which is assigned in `Controllers.dll` (not decompiled). The peer's display name comes from `Session.GetPeerInfo(cPlayer.InputSource, out NetworkPeerInformation info)` → `info.Name` (`KC/Session.cs`; see `InfoManagerUpdateView.PlayerInfoFromEntity`).
  - Whether `PlayerID` or `SourceIdentifier` survive a reconnect is **UNVERIFIED (needs in-game check)**.
- **Placement of a (re)joiner.** The new entity has `CUnplacedPlayer`. `KC/MoveUnplacedPlayers.cs` (query `CUnplacedPlayer` + `CPosition` + `CPlayer`) moves it to the `CPlayerSpawnLocation` matching its Index (else Index −1) and removes `CUnplacedPlayer` from all of them.

**Recommended (milestone G)**

- Host roster: `DynamicBuffer<CFtfRosterEntry { int PlayerId; FixedString64 PeerName; int Truck }>` on the `SFtfMatch` entity, filled at match start. It is saved with the run, which doesn't matter since there are no saves.
- System `PlaceFtfJoiners` (`[UpdateBefore(typeof(MoveUnplacedPlayers))]`) for every `CUnplacedPlayer` during a match:
  - Match the roster by `PlayerId`, else by `PeerName`.
  - If the truck is still running: add `CFtfCrew`, set `CPosition` on its apron, remove `CUnplacedPlayer`.
  - Otherwise: make the player a spectator (section 8) at the lot edge.
- Log both keys, so the first online test shows which one is stable.
- Crew changes come from `CFtfCrewSize`, recounted every frame, so the handicap recalculates by itself. A truck with 0 crew after it had players becomes eliminated (roadmap).
- Lobby: the leaver card rule is in section 6.

---

## 10. Save slots (after v1)

- `KP/Persistence.cs` `InitOnLoad` makes 5 `SaveStorage<Nothing>` directories, `Full/1` to `Full/5` (`MultiSaveCount = 5`). `FullWorld = new FullWorldSaveSystem(array, Progress)`. There is also a `Profile` storage, a `Progress` storage (`PackProgressionSaveSystem`) and a `Preferences` storage.
- `KP/FullWorldSaveSystem.cs`:
  - `Save(em, slot)`: calls `BeforeSaving` on `IPersist` systems, moves the persist entities into a temp world, runs `SerializeUtility.SerializeWorld`, then `SaveStorage.Set(bytes)`, moves the entities back and calls `AfterSaving`.
  - `Load(em, slot)`: deserialises into the temp world, swaps the entities in, calls `AfterLoading`, and re-inserts the pack save.
  - `All()`: yields `(World, SaveState)` per slot in order.
  - `Clear(slot)`.
  - Slots are 1-based (`TryGetSave`: `slot - 1`).
- Listing in HQ: `FM/CreateLocationsRoom.cs` iterates `All()`. Per slot it spawns a `LocationLoader` appliance with `CLocationChoice { State, Slot, Setting, Seed, FranchiseTier, RestaurantName (CRenameRestaurant), RestaurantSafeName, Day, ... }` (`KC/CLocationChoice.cs`, MessagePack, so it shows on clients through `FM/LoadLocationView.cs`). It also selects the first empty slot into `SSelectedLocation { Valid, Selected }`. `FM/UpdateLoadoutStatus.cs` blocks a vanilla start (`PickSaveSlot`) when `Valid` is false.
- Writes go to `SSelectedLocation.Selected.Slot` (section 4). A reload uses `SceneType.LoadFullAutosave` → `KC/CreateSceneAutosaveLoad.cs`.
- For separate FTF saves:
  - Construct extra `SaveStorage<Nothing>(Platform.Current, "FTF/1")` instances and a second `FullWorldSaveSystem` (its constructor is public).
  - Swap `Persistence.FullWorld` or redirect the slot in the `Save` prefix while a match runs.
  - Build an FTF lot browser that mirrors `CreateLocationsRoom`.
  - `SaveStorage` lives in an assembly that wasn't decompiled. Its constructor, `Initialise` and file layout are **UNVERIFIED**.

---

## Riskiest findings

1. The current interim match end (`SGameOver`) sends players to **Postgame**, not HQ (`RM/ReturnToFranchise.cs`). It will also run `CreateEndgameStatsEntity`, which calls `GetSingleton<CRenameRestaurant>` and would throw once there are several truck nameplates.
2. The "continue run" slot is written on **night 0** by `RM/FullSaveAtNight.cs`, not only each morning. Patch `FullWorldSaveSystem.Save` itself, not just `StartNewDay`. With no FTF saves, **Restart Day would load an unrelated older run** from the selected slot, so `RestartDay` must be blocked.
3. Vanilla `StartNewDay` refuses to start while any appliance is held or any parcel is unopened, even with `STriggerStartDay`. FTF needs its own start, which tidies held appliances first.
4. Crane mode does not disable interaction. Removing `CIsInteractor` does, but its side effects are **UNVERIFIED**.
5. Customer payment is summed across all groups in one `GroupHandleAwaitingOrder` frame. Per-truck attribution is by before/after snapshot and is exact only when one group pays per frame.
6. Player identity across a reconnect (`CPlayer.ID`, `SourceIdentifier`) is decided in `Controllers.dll` and the network layer, which weren't decompiled. Key the roster by both ID and peer name and check in game.
