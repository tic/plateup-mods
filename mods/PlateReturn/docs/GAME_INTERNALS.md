# PlateUp internals used by PlateReturn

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
