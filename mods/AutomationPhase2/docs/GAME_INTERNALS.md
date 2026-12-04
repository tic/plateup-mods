# PlateUp internals used by Automation: Phase 2

These notes come from decompiling the game DLLs (`Kitchen.Common`, `KitchenMode`, `Kitchen.GameData`, `Kitchen.RestaurantMode`, `Assembly-CSharp`) and KitchenLib with `ilspycmd`, and from reading prefabs out of `resources.assets` with UnityPy. Re-check them after a game update.

## How to re-decompile

The decompiled output and inspection scripts were scratch files and are not committed. To recreate them:

```bash
docker run --rm -v "<PlateUp>/PlateUp_Data/Managed:/managed:ro" -v "$PWD/decomp:/out" mcr.microsoft.com/dotnet/sdk:8.0 bash -c \
  "dotnet tool install -g ilspycmd --version 9.1.0.7988 && /root/.dotnet/tools/ilspycmd -p -r /managed -o /out/KitchenMode /managed/KitchenMode.dll"
```

ilspycmd 8.x needs the .NET 6 runtime and fails in the sdk:8.0 image. Use 9.x.

For prefab hierarchies, use `pip install "UnityPy<2"` in `python:3.12-slim` and load `PlateUp_Data/resources.assets` and `sharedassets1.assets`.

## Customer leaving flow

- `GroupHandleEating`: when a course's eating timer finishes, it adds `CTableSpawnDirt` to the table. `SpawnTableDirt` then creates that course's dirty plates (from the table's `CDirtItem` buffer) in `CTableSetParts[0]`'s `CItemStored`. With the `LeaveExtendedDirt` status (picky eaters), each item has a 50% chance of being swapped for `Item.ExtendedDirtItem`, which gives the leftover plates.
- **Observed in game:** when `CGroupStartLeaving` is processed, the last course's dirty plate is **not yet** on the table. The `CDirtItem` queue is empty and the table parts hold nothing. It appears a little later, so PlateReturn keeps collecting from the table for `CollectWindow` seconds after the group gets up.
- `GroupHandleStartLeaving` (`UpdateCustomerStatesGroup`): runs for groups with `CGroupStartLeaving`. It removes `CAssignedTable` and the table's `COccupiedByGroup`, and swaps each member's `CMoveToLocation` for `CCustomerLeaving`. Through the `ECB.StateChanges` command buffer it then replaces `CGroupStartLeaving` with `CGroupLeaving`. **This is the last point where the group still knows its table**, so PlateReturn hooks in with `[UpdateBefore]`.
- `CustomerView` (decompiled): the root GameObject has a NavMeshAgent, a Rigidbody and an Animator (`MovementSpeed`, `ShouldSit`, `ShouldQueue`); walking is animated by that Animator. `UpdateData` forces the root to y=0. Nothing in it toggles or re-creates child objects, so a model parented to the root is only moved with it. A courier's carried plate was first held 0.35 in front of the root; with a plate radius of roughly 0.2 (estimated, not measured) that likely put its back half inside the body, which the walk animation moves, and players reported the plate flickering while customers walked. Moved to 0.5 (not yet re-checked in game).
- A member of a leaving group with neither `CCustomerLeaving` nor `CMoveToLocation` has `CustomerView.ViewData.IsMoving` false, so its NavMeshAgent is off and it stays where it is. PlateReturn uses this to keep a group seated while the last course's plates appear (read from the code, not yet seen in game).
- `CustomerView`: customer movement is driven by the view's NavMeshAgent. A member's target is its `CMoveToLocation`, unless it has `CCustomerLeaving`, which overrides the target to the front door. Positions sync back into `CPosition`.
- `DespawnCustomerGroups`: destroys a `CGroupLeaving` group once every member is outside a 20×20 box around the origin.

## Storage appliances

- `CItemStorage { Capacity, IsStack, ActiveIndex, PreventManualCycling }` plus a `CItemStored` buffer is the multi-item holder.
- `TakeFromStorage` hands out `stored[ActiveIndex]`.
- `AcceptIntoStorage` accepts any `ItemCategory.Generic` item, but only into entities with `CAcceptIntoStorage`. PlateReturn leaves that component off and uses its own `AcceptIntoPlateReturn`, which filters to plates.
- `IsStack` + `CItemHolder`: `UpdateForcedStackStorage` and `CycleStorageAppliance` keep the top item in the holder and the rest in storage. Table parts work this way, so a table's top plate can be in `CItemHolder`.
- Automation (`GrabItems`, `PushItems` in KitchenMode): grabbers only pull from a `CItemHolder` or a `CItemProvider`, never from `CItemStorage`. Conveyors only push into an **empty** `CItemHolder`, which allows Generic items unless a `CItemHolderFilter` says otherwise. Storage-only appliances are invisible to automation, which is why the Plate Return uses the table layout: holder for the top item plus stack storage. To let pushers stack plates onto an occupied return, `PushPlatesIntoPlateReturn` runs after `PushItems` with its own timer. `PushItems` resets `Progress` when the target is busy. The target tile is `Rotation.RotateOrientation(CConveyPushRotatable.Target or Up).ToOffset()`, negated if `Reversed`, and `Orientation` lives in `Kitchen.Layouts.dll`.
- Views:
  - `ItemStorageView` toggles N pre-built GameObjects, so every item looks the same.
  - `ItemVariableStorageView` instantiates each stored item's real prefab at slot transforms. Tables use this one in their "Table Dirt Attachment". Its fields (`Storage`, `GenericStorage`, `MoveHeldItemPosition`) are private `[SerializeField]`s.

## Prefabs

- Workstation (`ApplianceReferences.Workstation`): the root has `HoldPointContainer`, with `HoldPoint` at y=0.544. The white mat is the `ChoppingBoard` child, which uses the material `Plastic - White`. `Plastic - Red` also exists.
- The table's dirty-plate slots are under "Table Dirt Attachment/Dirty Plates/Storage 1 (n)": a loose pile roughly 0.06 apart vertically with slight jitter.

## Item IDs

- `ItemReferences.PlateDirty`, `PlateDirtywithfood`, `PlateDirtywithBone`: dirty plates and leftover plates.

## Modding gotchas

- No DOTS source generation in a mod build, so `Entities.ForEach` can't be used. Use `EntityQuery.ToEntityArray` with `EntityManager`.
- Mod ECS components implement `KitchenMods.IModComponent`, and systems implement `IModSystem`.
- `IApplianceProperty` / `IAttachableProperty` live in the `KitchenData` namespace, not `Kitchen`.
- `ResolveTransfers` builds its `SystemReference → IAcceptTransfers/ISendTransfers` lookup once, in `PostInitialisation`, before mod systems exist. A mod `TransferAcceptSystem` must add itself to the private `AcceptTransfers` dictionary. Otherwise every acceptance it makes is dropped and the log shows `Failed to find both resolvers for … (=> TakeFromHolder)/… (=> )`.
- **Observed in game:** items stored in a mod appliance's `CItemStored` don't survive a save and reload, but the buffer entries do, pointing at dead entities. The mod has to prune entries whose entity no longer exists, or they block the slots for good.
- Appliance "front": buffets put customers at `ForwardPosition`, but the Workstation model's cabinet doors face `BackwardPosition`. Players can use counters from any side.
- KitchenLib reads `CustomAppliance.Prefab` inside `AttachDependentProperties(gameData, …)`, so vanilla GDOs (such as the Workstation prefab) can be fetched from `gameData` there.

## Scene transitions

- `TransitionUtilities.StartTransition(SceneType)` creates the `SPerformSceneTransition` singleton. The pause menu's "quit to lobby" uses `SceneType.Franchise`. `SceneType.LoadFullAutosave` reloads the restaurant from its start-of-day autosave, and `ManageTransitions` maps it to `SceneType.Kitchen`.
- `CRestartDayEvent` (KitchenMode) is handled by `RestartDay` (Kitchen.RestaurantMode), which starts the `LoadFullAutosave` transition. DevTools uses it for "Restart day".

## Fire

- `CFireImmune` is respected only by `SpreadFire`, `ConstantFires` and `CleanFires`. Most other fire sources (`BreakOnFailure`, `BreakOnBadDuration`, `CatchFireDuringProcess`, `CatchFireAfterProcess`, `CustomersLeavingSetFires`, `CustomersWithLowPatienceSetFires`, `CompletingResearchStartsFire`) add `CIsOnFire` directly through an ECB. So the Fume Hood adds `CFireImmune` **and** removes `CIsOnFire` from the covered appliance every frame, before `CreateFireSubEntity`.

## Mess

- Appliance mess comes from `CCausesSpills { ID, Rate, OverwriteOtherMesses }`. `CreateNewSpills` reads it while the appliance has `CApplyingProcess` or `CTakesDuration`. The Grease Trap moves each adjacent appliance's `CCausesSpills` into `CGreaseTrapped` and puts it back when the appliance is no longer covered.
- Messes live on `OccupancyLayer.Floor`: `CreateNewMesses`, `Mop` and `AutoMop` all call `GetOccupant(pos, OccupancyLayer.Floor)`. The floor protector is a Floor-layer appliance. That is why the Fume Hood uses `OccupancyLayer.Ceiling` instead, which no vanilla appliance uses. Placement and pick-up on the ceiling layer are not yet confirmed in game.

## Bins

- `CApplianceBin { Capacity, CurrentAmount, EmptyBinItem, SelfEmptyTime }`. `TakeFromBin` (the player interaction) hands out `EmptyBinItem` (the trash bag) and sets `CurrentAmount = 0`. It refuses when `EmptyBinItem == 0`, which is what sets the compactor apart. It already marks full-bin transfers `AllowAutomatedInteraction`, but nothing automated uses that.
- `GrabTrashBags` runs between `PushItems` and `GrabItems` and copies `GrabItems.AttemptGrabFromProvider`: the grabber is idle (`State == None`), its cooldown is done, its holder is empty, the source tile is `CPosition.Forward(-1) + position`, and `TileManager.CanReach` passes.

## Grabbers and interaction modes

- `CConveyPushRotatable.Target` is a rotating grabber's output. Vanilla `InteractRotatePush` (`LowPriorityInteractionGroup`, Items mode) cycles Left → Up → Right.
- `InteractionMode.Appliances` is the prep/build mode, where Act rotates the appliance (`RotateAppliances`). An `InteractionSystem` with `RequiredMode => Appliances` in `HighPriorityInteractionGroup` runs first. Once it marks the attempt `Performed`, later systems skip it (a `Possible` result doesn't block them).
- Act input: `AttemptInteraction` reads each player's networked `CInputData.State.InteractAction` (`Controllers.ButtonState`: `Up, Released, Held, Pressed, Consumed`) on the host and makes a `CAttemptingInteraction { Type = Act, IsHeld }` every frame Act is `Pressed` (IsHeld false) or `Held` (true). `InteractionSystem.RequirePress` (default true) skips held frames; `RequireHold` takes only those. The accessibility "Act hold mode" (`ProfileFlags.UseActHoldMode`, `PlayerData.IsActHoldUser`) turns a tap into a latched hold in `Controllers.InputSource`.
- How grabber editing shares Act with `RotateAppliances` (`GrabberHoldAct`): it claims every Act attempt on an editable grabber (`RequirePress => false`), records the press, edits after 0.4 s of hold, and if Act is released first (seen in `BeforeRun` from `CInputData`) does the rotation itself with the same checks as `RotateAppliances`. Options rejected: a new rebindable action (like XLR's bird's-eye, `Controllers.Maps` postfix) is read only on the local machine, so a client's press would need its own client -> host message and the host would have to guess the target; Notify (the ping button) on an appliance is vanilla's appliance info popup and ping, and holding it is crane mode; "Act with empty hands" doesn't separate anything, since vanilla rotation is also empty-handed. Hold-Act rides on vanilla networked input, keeps tap = rotate, and works on any device. Cost: the vanilla rotation fires on release, and Act-hold-mode users always get the edit.
- Smart grabbers: `CConveyPushItems.GrabSpecificType`, `SpecificType`, `SpecificComponents` (an `ItemList`). Empty filter is `SpecificType == 0` (new smart grabbers; `GrabItems` skips the check for 0). Vanilla only ever sets a filter (`ConfigureGrabbers`) and never clears one, and `ConveyItemsView.UpdateData` calls `GameData.Main.GetPrefab(SmartFilter)` (`Prefabs[id]`, throws for 0) whenever the filter changes, so clearing a live grabber broke its view. The mod puts an empty inactive GameObject at `Prefabs[0]` on every machine (`EmptyFilterPrefab`), so the swap shows nothing.

## Washing (research item 1)

- **Washing is an item process, not an appliance timer.** `ApplyItemProcesses` runs on every item that is held (`CHeldBy`) or stored (`CStoredBy`) by an appliance. It looks up `ProcessesView.GetRelevantProcess(item, appliance)`, which returns an `ApplianceProcessPair { Process, IsAutomatic, Speed, IsBad }` with `Speed = appliance process speed / the item's process Duration`. Progress goes up by `dt * Speed * actors` (players acting on the appliance in Items mode; a `CProcessTool` adds its `Factor` instead of 1; `TransferOnly` automated interactors don't count) or `dt * Speed` for automatic processes (the soaking sink). `CApplianceSpeedModifier` effects multiply it. `ResolveStatusChanges` turns the item into the process result (`CChangeItemType`) once Progress reaches 1.
- **So wash time scales per plate.** Each plate is its own process. A sink with one holder washes one plate at a time, so N plates take N times as long. If a sink also stores plates, every stored plate progresses in parallel. Pre-wash copies this exactly: it runs per leftover plate, in parallel for every leftover plate in the sink, at twice the rate that plate's clean version would wash at on that sink (half the time), with the same actor rule.
- How many plates each sink holds lives in the appliance assets (`CItemHolder` and maybe `CItemStorage`), not in code. Not checked with UnityPy. The pre-wash code handles both the holder and a storage buffer.
- **Leftover plates.** `Plate - Dirty with food` / `with Bone` are made by `SpawnTableDirt`, which swaps a plain dirt item (`CDirtItem`) for its `ExtendedDirtItem`. Pre-wash maps each leftover back to that plain item (fallback `DisposesTo`, then `PlateDirty`; never to itself) and logs the map as `[AP2] Pre-wash: X -> Y`. In-game testing showed a pre-washed leftover picked up at the 0.99 display cap coming out clean, so the leftover appears to have a vanilla Clean recipe of its own (asset data, not checked). Pre-wash therefore owns the leftover's `CItemUndergoingProcess` in a pre-wash sink: it overwrites it after `ApplyItemProcesses` and caps it below 1, so vanilla never finishes it there.
- **What makes a sink look busy.** `DetermineApplianceApplyingProcess` copies the held item's `CItemUndergoingProcess` into the appliance's `CApplyingProcess` (used by `ApplianceProcessView` for sound/animation) when `Appliance` is that appliance and either `Actor == Entity.Null` (treated as automatic) or `Actor` is still in `CBeingActedOnBy`. Vanilla `ApplyItemProcesses` adds no `CItemUndergoingProcess` until someone acts on a manual appliance, and when nobody acts it leaves the component untouched (old `Actor`, so the appliance goes idle). Writing a manual process with `Actor = null` makes the sink animate and play sounds with nobody washing.
- **Progress on removal.** `FinishCarriedProcesses`: an item held by a player loses `CItemUndergoingProcess` if Progress < 0.9 (or bad/splitting); at >= 0.9 it gets Progress 1 + `IsSpecialFinish` and `ResolveStatusChanges` completes it. `GrabItems` and `PushItems` also strip it. So taking a plate out resets its wash. Pre-wash keeps its real progress in `CPreWash { Progress, Sink }` and drops both components as soon as the plate is no longer held/stored by that sink, which also cancels the 90% special finish (otherwise the leftover would turn straight into a clean plate).
- **Item type changes.** `ResolveStatusChanges` adds `CChangeItemType`; `ApplyItemTypeChanges` runs `EntityContext.ChangeItemType` (public extension in `ItemExtensions`), which sets the new `CItem`, removes `CItemUndergoingProcess` and re-adds item properties. Pre-wash calls `ChangeItemType` directly so the plate is plain at once.
- **The dishwasher** (`ApplianceReferences.DishWasher`) is excluded by ID and keeps its vanilla behaviour. Its timer is `CTakesDuration` + `CApplyProcessAfterDuration`, which copies `1 - Remaining/Total` into the held item's process progress.
- **Which appliances are sinks:** any appliance with a non-bad relevant process for `ItemReferences.PlateDirty`, minus the dishwasher. That covers the wash basin, sink, soaking sink, power sink and the starting sinks, and modded sinks too.
- **Which items are leftover plates:** every item that is some item's `ExtendedDirtItem`, plus the two vanilla IDs as a fallback. Each maps to its `DisposesTo` (or `PlateDirty`). Any item that is itself some leftover's plain item, and `PlateDirty` always, is removed from the map: if a plain dirty plate ended up treated as a leftover, its "plain" target had no wash on the sink, so pre-wash dropped its `CItemUndergoingProcess` every frame and it could never be washed (seen in-game after a pre-wash). A leftover whose source is a clean item maps to that item's `DirtiesTo`. Check the `[AP2] Pre-wash:` log lines to see the final map.
- Turning an item into another: add `CChangeItemType { NewID }`, the same thing `ResolveStatusChanges` does.

## Holders and filters

- `CItemHolderOnlySpecificItem { ItemID }`: vanilla `AcceptIntoHolder` and `PushItems` only put that item into an empty holder. The Garbage Disposal uses it for Food Scraps. Stacking onto an occupied disposal needs the mod's own accept and push systems, as with the Plate Return.
- Items made in a system: `new EntityContext(EntityManager).CreateItem(id)`, then set `CItemHolder` + `CHeldBy` or add `CItemStored` + `CStoredBy`.

## Smart grabbers

- `CConveyPushItems.GrabSpecificType` marks a smart grabber. `SpecificType` is the item, and `SpecificComponents` must be equivalent to the grabbed item's `CItem.Items` (`GrabItems` checks `IsEquivalent`). A non-group item's `Items` is `new ItemList(id)`. `ConfigureGrabbers` sets both from the first item a player hands the grabber.

## Sorting items for the smart grabber picker (research item 2)

GameData has no item type field, so the tabs are derived:

- **Meals:** `Dish.UnlocksMenuItems[].Item` of every dish whose `Type` isn't `Extra`.
- **Toppings:** `Dish.UnlocksIngredients[].Ingredient`, `Dish.ExtraOrderUnlocks[].Ingredient`, and menu items of `Extra` dishes.
- **Raw:** what providers hand out (`CItemProvider.ProvidedItem` in any appliance's `Properties`) and items with a `DedicatedProvider`.
- **Ingredients:** `Dish.MinimumIngredients`, results of non-bad item processes, and components of `ItemGroup.DerivedSets`.
- **Other:** everything else.
- **An item can be in several tabs.** It goes in every one of Meals, Toppings and Raw that it matches (cheese is handed out by a provider and unlocked as a topping, so it's under Raw and Toppings). Ingredients is meant for in-between products, so it only takes items that are in none of those three. Other takes items in no tab. All shows everything. Only `ItemCategory.Generic` items with a prefab are listed. Names are the GDO's Unity `name` (items have no localised name).

**What's in the run** (host only, since clients have no simulation): seeds are `CMenuItem.Item` (and its `SourceDish`'s `MinimumIngredients`), `CAvailableIngredient.Ingredient`, `CPossibleExtra.Ingredient`, and every `CItemProvider.ProvidedItem` in the world. From the seeds it follows non-bad process edges both ways, group components and `SplitSubItem` until nothing new turns up.

With a registered scope (`PickerCatalog.RegisterScope`) returning dishes, the seeds are instead: `CMenuItem.Item` whose `SourceDish` is one of those dishes, those dishes' `UnlocksIngredients`, `ExtraOrderUnlocks` and `MinimumIngredients`, the scope's extra items, and only the providers the scope accepts.

## Views and client -> host answers

- KitchenLib's `ViewUtils.RegisterView(name, singletonType, componentType)` makes its `ViewCreator` keep one entity of `singletonType` with `CRequiresView` alive, and its `LocalViewRouter` patch gives that view a GameObject with `componentType` added.
- Host -> clients: a `ViewSystemBase` calls `SendUpdate(CLinkedView.Identifier, data)`. On the host, `LocalViewRouter` gets the data object directly. Remote clients get it inside `EntityUpdate { IViewData Data }`.
- Clients -> host: a `ResponsiveObjectView<TView, TResp>` returns a response from `HasStateUpdate`. `LocalViewRouter.Update` wraps it in `ResponseUpdateCommand { IResponseData Data, Type HandleType = view.ResponseType, ViewIdentifier }`. On the host that goes straight to `PerformCommandRouter`. On a client it goes to `NetworkRouter` as `CommandUpdate { ICommandUpdate Command }`, and the host's `NetworkRouter` passes it to `PerformCommandRouter` (`RouterManager.SetupRouters`). `PerformCommandRouter` keeps **one handler per `HandleType`** (`Dictionary<Type, IHandleStateUpdates>`, built from `World.Systems`, last one wins) and calls `HandleStateUpdate(identifier, data)`. `ResponsiveViewSystemBase` adds `(identifier, data)` to its protected `Updates` list, and `ApplyUpdates(identifier, ...)` takes them out per identifier.

### Mod view/response types don't cross the network

`IViewData`, `IResponseData`, `ICommandUpdate` and `INetworkData` are `[AutoUnion]` interfaces, but their formatters are **pre-generated** in `Kitchen.MessagePack.Generated.dll` (`Kitchen.Formatters.Kitchen.IResponseDataFormatter` and `IViewDataFormatter`, registered through `GeneratedResolver` in `MessagePackInitialisation`). Each holds a fixed `typeToKeyAndJumpMap` of vanilla types (17 for `IResponseData`, 126 for `IViewData`). `Serialize` writes **nil** for any type not in the map, so a mod's `[MessagePackObject]` view data or response arrives as null. It only "works" on the host, which never serialises. KitchenLib has no networking helper (its achievement views use their own `ViewData`, which hits the same wall on clients). Decompile `Kitchen.MessagePack.Generated.dll` to see the lists.

**What the smart grabber picker does instead:** it rides on vanilla types that carry a string.

- Host -> clients: `AchievementDistributionView.ViewData { string Achievement }`. The picker view is `UpdatableObjectView<AchievementDistributionView.ViewData>`, and `UpdatableObjectView` routes by view identifier, then `data is T`, so the vanilla achievement view never sees it. The string is `AP2SGP2|session:player:current:id.id.id|...`, one entry per open picker (`PickerWire`); each machine opens the entries for its local players. It's sent on change and once a second.
- Clients -> host: `NameplateView.ResponseData { string NewName }`, with `ResponseType` = that type, so `PerformCommandRouter` hands it to `NameplateView.UpdateView`. That system only calls `ApplyUpdates` for its own nameplate identifiers and never clears the whole list, so our entries wait there. The picker's host system finds the same handler (last system in `World.Systems` whose `HandleType` is `NameplateView.ResponseData`), reads `ResponsiveViewSystemBase<NameplateView.ViewData, NameplateView.ResponseData>.Updates` by reflection, and removes the entries with its own identifier that decode as `AP2SGA1|session|item|cancelled`.
- Reusing a vanilla type as our own `TResp` with our own `ResponsiveViewSystemBase` would not work: it would fight the vanilla system for the one handler slot of that type.
- Re-check after a game update: the two carrier types must still be in the generated union lists, and `NameplateView.UpdateView` must still leave other identifiers' updates alone.

### Opening a native menu for one player

- `PlayerPauseView` (a `LocalMenuView<MenuAction>`) is the pause menu. It stays alive (its `Hide` only hides `Container`) and is a low-priority input consumer. The pause button calls `CreateForPlayer(player)` then `SetPlayer(player)`. `CreateForPlayer` rebuilds the menus (KitchenLib's `PlayerPauseView.SetupMenus` patch adds mod menus registered with `PauseMenuPreferencesesMenu.RegisterUsableMenu(type)`; they need a `(Transform, ModuleList)` constructor), locks input with `PauseAndLockMenu` and shows the pause main menu. `TakeInput` then sends only that player's input to `ModuleList.HandleInteraction`, which handles controller, keyboard and mouse (elements are `MouseElement`s). Back on the root menu, or the pause button, hides it.
- The picker calls those protected methods by reflection, then `SetMenu(pickerType, skip_stack: false, remove_current_from_stack: true)` so the picker replaces the main menu at the bottom of the stack and Back closes the view. It polls `ActivePlayer` / `IsDismissed` / `ActiveMenuStack` to notice the view closing (that's a cancel). A menu redraws by asking for its own type with `RequestSubMenu(type, skip_stack: true)` (clears the `ModuleList` and calls `Setup` again). `Menu.HideOtherElements = true` hides the controls panel beside the pause menu.
- Vanilla in-world menus (`CostumeChangeIndicator`, `DishSelectionIndicator`) build a `GridMenu` from prefab references instead, which a mod can't easily make from code.
- Vanilla menus that belong to one player check `Players.Main.Get(playerId).IsLocalUser` in `UpdateData` and lock that player's input with `InputSourceIdentifier.DefaultInputSource.SetInputLock(playerId, PlayerLockState.NonPause)` (in `Controllers.dll`).

## Shop

- Shop options are `CShopBuilderOption` entities. `ShopBuilderFilter` subclasses (`[UpdateInGroup(typeof(ShopOptionGroup))]`) filter them. Setting `IsRemoved = true` keeps an appliance out of that day's shop. ModCommon's `FeatureShopFilter` uses this for disabled features.

## Persistence

- A mod singleton (`IComponentData, IModComponent`) should be saved with the run, so it survives the start-of-day autosave reload. ModCommon's feature lock relies on this. Not yet confirmed in game.
- `GenericSystemBase.AfterLoading(SaveSystemType)` is the hook for "a save was just loaded".
