# Food Truck Frenzy: customer flow research (milestones C and D)

Written 2026-11-25 from the decompiled `Kitchen.Common`, `KitchenMode`, `Kitchen.RestaurantMode`, `Kitchen.GameData`, `Kitchen.Layouts` and `KitchenLib`. The game could not be run. File references are `Assembly/Namespace/File.cs`; "KM" = `KitchenMode/Kitchen/`, "RM" = `Kitchen.RestaurantMode/Kitchen/`, "KC" = `Kitchen.Common/Kitchen/`. Most systems are compiled `Entities.ForEach` lambdas: "lambda" below means the method `OriginalLambdaBody` inside the system's generated job struct. Anything not read in code is marked **UNVERIFIED (needs in-game check)**.

[ROADMAP.md](ROADMAP.md) is the design. Where this file disagrees with [RESEARCH.md](RESEARCH.md) sections 2 to 6, this file has been checked against code (see "Corrections to RESEARCH.md" at the end).

## Summary

- **C (hatch): use a vanilla table set with an FTF-written seat.** The hatch is a KitchenLib appliance on the truck tile behind a vanilla `FeatureType.Hatch` wall. It carries `CApplianceTable` (individual, all four sides blocked so vanilla creates no chairs and finds no seats) and `CItemHolder`. FTF writes the one `CTablePlace` itself (seat = ring tile outside the hatch, `Chair = Entity.Null`) and seats the front-of-line customer itself, skipping `OpenTables`/`ResolveCustomerAssignments`. From there vanilla runs as normal: walk, think, order, food matching, item consumption, payment and leaving. FTF adds four small systems: auto-take the order, cut "eating" to zero and raise `CFtfServedEvent`, stand instead of sit, and suppress the vanilla schedule. Vanilla can't seat across rooms on its own: `FindTablePlaces` and `CreateChairs` both require the seat tile to be in the table's room, so a pure-vanilla seat outside the truck room fails.
- **D (lines): FTF owns the lines.** FTF spawns customers itself (`CreateCustomerGroup.NewGroup(generic, 1, false)`), picks a truck by weight, keeps per-truck lines, runs one line bar per truck (an FTF entity with the vanilla `CCustomerIndicator` + `ViewType.CustomerIndicator`), and handles expiry and transfer. The window bar is the window customer's own vanilla group patience. Two Harmony prefixes on `AssignMenuRequests` restrict each customer to its truck's dish. The vanilla queue is never fed, so its bar never shows.

---

## Part 1: the vanilla pipeline as it really is

### System groups and ordering (what is known)

| Group | Placement (attributes) | Members relevant here |
| --- | --- | --- |
| `CustomerSchedulingGroup` (RM) | no attributes, so its place in the frame is unknown | `CreateCustomerSchedule`, then `CustomersAreCats`, `SplitCustomerGroups`, `CustomerGroupsMaxSize` (all `UpdateAfter(CreateCustomerSchedule)`) |
| `CustomerCreationGroup` (RM) | no attributes | `CreateCustomerGroup` (DaySystem), `AttachCustomerProperties` (`UpdateAfter(CreateCustomerGroup)`) |
| `UpdateCustomerStatesGroup` (KC) | no attributes | all `GroupHandle*` systems, `CustomerAssignmentGroup`, `CustomerStateChangesBarrier` (OrderLast, plays `ECB.StateChanges`), `ApplyStateChangeEffectsGroup` (OrderLast, holds `GroupDeriveStatuses`) |
| `CustomerAssignmentGroup` (KM) | in `UpdateCustomerStatesGroup` | `ClearAssignments` (OrderFirst), every `WaitingGroupSystem`/`AssignmentSystem`, `ResolveCustomerAssignments` (OrderLast) |
| `TableUpdatesGroup` (KM) | no attributes | `CreateChairs`, `ClearUnusedChairs`, `ReplaceGhostChairs`, `ResetTableWarning` (OrderFirst), `AssembleTableSets`, `FindTablePlaces`/`FindGrabPoints` (`UpdateAfter(AssembleTableSets)`), `ManageStartDayWarnings`, `ClearTableUpdate` (OrderLast). All require `SPerformTableUpdate` |
| `ItemTransferPropose` / `ItemTransferAccept` / `ItemTransferPostResolve` (KC) | inside `InteractionGroup` | `TakeForCustomerOrders`, `AcceptIntoOrderSatisfaction`, `PostResolveSatisfactionsGroup` (OrderFirst in PostResolve) |
| default `SimulationSystemGroup` | no attributes | `UpdateQueuePatience`, `UpdateCustomerImpatience`, `AssignMenuRequests`, `MembersUpdateState`, `MoveCustomersToAssignedLocation`, `AssignCustomerLocations`, `UpdateCustomerGroupPosition`, `UpdateChairs`, `CountChairs`, `UpdateTableDirtyStatus`, `SpawnTableDirt`, `ManageCustomerIndicators`, `GroupOrderIndicator`, `ManageQueue` (`UpdateAfter(UpdateCustomerStatesGroup)`) |
| `DestructionGroup` (KC) | `EndOfFrameGroup`, OrderFirst | `DespawnCustomerGroups`, `DestroyCustomersAtNight`; `DestructionGroupBarrier` plays `ECB.DestructionGroup` |

`ECB.End` is `EndSimBarrier` (OrderLast in `SimulationSystemGroup`, KC/EndSimBarrier.cs). Whether it plays before or after `EndOfFrameGroup` is not stated in code. The order of unattributed systems relative to each other is decided by Unity's sorter: **do not rely on it. Every FTF system below names explicit `UpdateBefore`/`UpdateAfter` targets.**

Base gates: `GameSystemBase` requires `SGameplayMarker`; `RestaurantSystem` requires `SKitchenMarker`; `DaySystem` requires `SIsDayTime`.

### 1. Scheduling

`RM/CreateCustomerSchedule.cs` (`CustomerSchedulingGroup`, RestaurantSystem, requires `SKitchenParameters`), `OnUpdate`:
- Returns under `SPracticeMode`. `num = SDay.Day + (SIsNightTime ? 1 : 0)`: at night it schedules tomorrow.
- Customer types: `GetTypeProbabilities` over entities with `CCustomerSpawnDefinition` + `CCustomerType`. These come only from `EnableGroupEffect` in `RM/DelegateUnlockSystem.cs` (cards) and `RM/UnlockEffectsFromAppliances.cs` (appliances). Whatever probability is left goes to the type with `IsGenericGroup` (`FindCustomerType`). KitchenLib names it `CustomerTypeReferences.GenericCustomer = -260015680`.
- `parameters.CustomersPerHour *= Σ CCustomerSpawnModifier.BaseCustomerMultiplier` and `*= Σ PerDayCustomerMultiplier.Repeat(day)`.
- It builds a `ScheduleParameters` (day, `Players` = `CPlayer` without `CJoiningPlayer`, parameters, `Data.Difficulty.CustomersPerHourBase`/`IncreasePerDay`, status list, type tables, `SLargestTableSize`, `SPrepTime`). **It regenerates only when that struct's hash changes**: `if (hashCode != hash) { DestroyEntity(Schedule); GetCustomersForDay(...) }`. So a player joining mid-day rebuilds the whole schedule.

`DetermineTotalCustomers`:
```
dayLength / 25 * (CustomersPerHour * CustomerModifierRateModifier(Reduction)) * num4 * CustomerPlayersRateModifier(players) / courses
num4 = day 0: 1, day 1: 1.25, day 2: 1.5, else CustomersPerHourBase + IncreasePerDay * (day - 3)   (+ IncreasePerDay * (day-15)^1.5 past FinalDay 15)
courses = 1: 1, 2: 1.25, 3: 1.5
```
`ProgressionHelpers.GetDayLength(day) = 100 + day / 3 * 25` (integer division, KC/ProgressionHelpers.cs). `DifficultyHelpers.CustomerPlayersRateModifier` (KC/DifficultyHelpers.cs): 0→1, 1→0.8, 2→1, 3→1.25, 4+→1.5. The numeric `Difficulty` values are GameData: **UNVERIFIED**.

`GetCustomersForDay` (seeded `Seed(1997821, day)`):
- For each type, it adds `total * p / ExpectedGroupSize` `ScheduleGroup`s, shuffles them, and records `SAnalysis{Smallest,LargestGroupPossibility}`.
- Group `k` arrives at `k/total ± 0.1/total`. Group 0 arrives at 0 unless `CustomersAllRush`. Times above 1 occur only with `CustomersAfterClosingTime` (`num4 = 1.2`).
- Morning, lunch and dinner rush statuses add generic groups.
- `AddGroup` creates `CScheduledCustomer{GroupSize, TimeOfDay}` + `CCustomerType` (+ `CExtraScheduledCustomer`). It skips times already passed during the day: `if (!Has<SIsDayTime>() || ... || !(time < comp.TimeOfDayUnbounded))`.

Group size: `KitchenData/CustomerType.GetGroupSize` = `Random.Range(Min + (Relative ? Params.MinimumGroupSize : 0), Max + (Relative ? Params.MaximumGroupSize : 0) + 1)`. `KitchenParameters.Defaults` sets min 1, max 2 (`Add` clamps max ≥ min ≥ 1). `CScheduledCustomer.IsCat` is set only by `RM/CustomersAreCats.cs` (status `HalloweenTreatCustomersAreCats`) and practice cats. Group size is changed after scheduling by `RM/SplitCustomerGroups.cs` (status `HalloweenTrickSoloDining`), `RM/CustomerGroupsMaxSize.cs` (`HalloweenTrickMaxDiningGroups`) and `RM/AutoGrowGroupSizes.cs` (StartOfNightSystem, only with status `AutumnGroupSizesGroup`, `Min/MaximumGroupSize++` every 3rd day). `SKitchenParameters` is created by `KM/ManageParameters.cs` (`CurrentCourses` = 1 + starters? + desserts?).

### 2. Spawning

`RM/CreateCustomerGroup.cs` (`CustomerCreationGroup`, DaySystem) spawns every `CScheduledCustomer` with `TimeOfDayUnbounded > TimeOfDay` and destroys the schedule entity. **`RM/BringNextCustomerAfterDuration.cs` does not spawn**: it is the booking-desk appliance, which jumps `STime` forward to the next scheduled time and grants `3 + day/2` money.

`public Entity NewGroup(CustomerType type_data, int customer_count, bool is_cat)` creates:
- **Group:** `CCustomerGroup, CPosition, CPatience, CCustomerSettings, CGroupArrive, CGroupMealPhase{Starter}, CGroupReward, CGroupMember (buffer), CCustomerType`. `CPatience(PatienceReason.Seating)` is **inactive**. Settings: `Base/Patience = PatienceValues.Default.ApplyModifiers(type.PatienceModifiers, 0f)`, and the same for Ordering.
- **Member** (`NewCustomer`, protected): `CCustomer{Scale 1, Speed 1}, CPlayerCosmetics, CCustomerState{Normal}, CBelongsToGroup{Group, IndexInGroup}, CPosition, CRequiresView{Customer or CustomerCat, PhysicsDriven = true}, CCustomerType`, plus `TwitchNameList.CAssignName` (not for cats). Cosmetics come from `type.Cosmetics`, or a setting hat. There is no colour component.
- **Spawn point:** `new Vector3(Bounds.min.x - 10f + Random.Range(-3, 3), 0f, -6 + Random.Range(-1, 1))`, where `Bounds` is the layout's `CBounds`.

`RM/AttachCustomerProperties.cs` (`UpdateAfter(CreateCustomerGroup)`) attaches `CustomerType.Properties` to the group and each member once, using the marker `AttachCustomerProperties.CAttached`. `RM/CRandomisedWaitTimes.cs` is one such property and rewrites `BasePatience`.

`PatienceValues.Default` (Kitchen.GameData/KitchenData/PatienceValues.cs): Eating 3, Thinking 3, Seating 150, Service 150, WaitForFood 90, GetFoodDelivered 15, FoodDeliverBonus 2. `OrderingValues.Default`: Starter/Dessert/Sides modifier 0.25, MessFactor 1, everything else 0/false.

### 3. Arrival and the vanilla queue

- `KM/GroupHandleArrive.cs` (`UpdateCustomerStatesGroup`). Lambda on `CGroupArrive + CGroupMember`: `RemoveComponent<CGroupArrive>`, `AddComponent<CQueuePosition>`, `AddComponent<CGroupQueue>` (all via `ECB.StateChanges`), and `queue.Add(new CQueue{Member = e})` directly on the buffer of the **single** `SQueueMarker` entity. That entity is created with `CPatience` + `CQueue` + `CAffectedBy` by `KM/ManageCustomerSingletons.cs` (`GameTransitionsCreateGroup`).
- `KM/ManageQueue.cs` (`UpdateAfter(UpdateCustomerStatesGroup)`) prunes entries without `CQueuePosition`. Slot `i` is `GetFrontDoor() + (0,0,-1.5) + (i+1, 0, 0)`; members sit on a 0.5-radius ring around it; `CMoveToLocation{StoppingDistance 0.25, facing -x}`. `GetFrontDoor` (KC/GenericSystemBase.cs) reads `CFrontDoorMarker` on `SLayout`; `get_external_tile` subtracts `(0,0,1)`, so "outside" is -z.
- `KM/GroupDeriveStatuses.cs` (`ApplyStateChangeEffectsGroup`) rebuilds `CGroupPhaseQueue/Order/Food` and `CAtTable` every frame from the state tags. `CGroupArrive`, `CGroupQueue`, `CGroupWait`, `CGroupWaitingForTable` and `CGroupAtWaitingTable` all give `CGroupPhaseQueue`. `CAtTable` is derived from ChoosingOrder, ReadyToOrder, AwaitingOrder, AwaitingExtra, Eating and AtWaitingTable. **`CAtTable` is never set directly.**
- **Queue patience is one bar for the whole queue**, stored on the `SQueueMarker` entity (`KM/UpdateQueuePatience.cs`, `OnUpdate`):
  - It returns under `SCheatNoPatienceDecrease`, status `CannotLose`, or an open restart popup.
  - It drains only while some queued group is within Chebyshev 3 of the external front-door tile (`(comp - frontDoor).Chebyshev() < 3f`).
  - Rate: `dt * weather * (HasQueuePatienceBoost ? 0.75 : 1) / Difficulty.QueuePatienceTime * PatiencePlayerCountModifier(players) * min(5, 1.1^queuers) / Σ CQueueModifier`. Assignment boosts (`CQueuePatienceBoost`) subtract time.
  - With nobody near the door (and no `NoQueueReset`), the bar is replaced by a fresh inactive one.
  - **On expiry:** `component = new CPatience(PatienceReason.Queue); base.EntityManager.CreateEntity(typeof(CLoseLifeEvent));`. The bar resets, one anonymous life is lost, and **nobody leaves the queue**.
- A group's own `CPatience` does not drain in the queue. `UpdateCustomerImpatience` sets `num = 0f` unless the group has `CAtTable` or `CAssignedStand`, and the group's bar is inactive until seated anyway.

### 4. Table assignment, walking and sitting

**Assignment (each frame, `CustomerAssignmentGroup`):**
- `KM/ClearAssignments.cs` destroys every `CAvailableAssignment`/`CWaitingGroup`.
- Waiting groups:
  - `KM/CustomersInQueue.cs`: query `CCustomerGroup + CGroupPhaseQueue + CPatience + CQueuePosition`, none `CAssignedMenu`. It emits `State = Queue`, `PatienceRemaining = QueuePosition` (front first), and `IsUrgent` when queue patience < 0.1.
  - `KM/CustomersAtWaitingTables.cs`.
  - `KM/CustomersWithMenu.cs`: host-stand menus, with `ForceLocation` set.
- Offers:
  - `KM/OpenTables.cs`: every `CTableSet` without `COccupiedByGroup` and **with `CTableReadyForCustomers`**. `MaxCapacity = GetBuffer<CTablePlace>(item).Length`, `State = FullTable` (or `WaitingTable`), `Attractiveness` from `CTableSetModifier`.
  - `KM/OpenHostStands.cs`.
  - `KM/ForcedLocations.cs`: offers any group's `ForceLocation` table set **without checking occupancy**.
- `KM/ResolveCustomerAssignments.cs` (OrderLast):
  - Groups are sorted by `GroupComparer`: forced first, then higher `GroupState`, then lower `PatienceRemaining`. Offers are sorted by `LocationComparer`: higher state, then higher attractiveness.
  - Two passes: exact-size first, then any fit (`CanFit`: `MaxCapacity >= MemberCount`). `WillMoveTo`: `State < location.State` and the forced location matches if one is set.
  - If any pathable host stand exists, `FullTable` offers go only to urgent or forced groups.
  - **At most one assignment per frame** (`flag2` breaks every later loop).
- `MakeAssignment`: a `CQueuePatienceBoost` if the group came from the queue; removes `CQueuePosition`, `CGroupAtWaitingTable`, `CGroupWaitingForTable`, an old `CAssignedTable` (and that table's `COccupiedByGroup`), `CAssignedStand`, `CAssignedMenu`; `RemoveComponent<CGroupQueue>` when the offer is `FullTable`. It then calls `group.System.Accept` and `assignment.System.Accept`, and adds `CGroupStateChanged` + `CUpdateGroupInstruction`.
- `OpenTables.Accept`: `table.COccupiedByGroup{Group}`, `group.CAssignedTable{Table = set}`, `Add<CGroupGoingToTable>`.

**Walking and sitting:**
- `KM/MoveCustomersToAssignedLocation.cs` (BurstCompile, needs `CUpdateGroupInstruction`): for member `i`, `CPosition cPosition = dynamicBuffer[i]` (the `CTablePlace` is converted to its `SeatPosition`); `CMoveToLocation{Location = seat + seat.Forward(0.1), DesiredFacing = seat + seat.Forward(1), StoppingDistance = 0, Chair = place.Chair}`. **It indexes `CTablePlace[i]` for every member, so the buffer must hold at least as many places as the group has members.**
- `KM/GroupHandleGoingToTable.cs`: once every member is within 1.0 of its `CMoveToLocation`: `patience = settings.NewPhase(Thinking)` + `CGroupChoosingOrder` (or `Seating` + `CGroupAtWaitingTable`). It reads `CTableSet[table].IsWaitingTable` through an indexer, so the table must be a real table-set entity.
- `KM/AssignCustomerLocations.cs` (`CAtTable + CAssignedTable`): writes `CCustomerTablePlacement{SeatPosition, TablePosition}` to members from `CTablePlace[i]`.
- `KM/UpdateCustomerGroupPosition.cs`: while `CAssignedTable && CAtTable`, the group's `CPosition` is the table set's position. Otherwise it is the members' average.
- `KM/MembersUpdateState.cs` (Burst): `CCustomerState` = Queue (`CGroupPhaseQueue`), AtTable (`CGroupAtWaitingTable`/`PhaseFood`/`PhaseOrder`), Normal (`CGroupStartLeaving`). `CCustomerState` is read only by `CustomerView` (`ShouldSit` = AtTable, `ShouldQueue` = Queue).
- `KM/UpdateChairs.cs` marks a chair occupied if `HasComponent<CApplianceChair>(target.Chair) || HasComponent<CPosition>(target.Chair)`. With `Entity.Null`, both checks are false and nothing happens.
- `KM/UpdateCustomerGroupSettings.cs`, every frame for groups with `CAssignedTable`: `Patience = BasePatience.ApplyModifiers(CTableSetModifier.PatienceModifiers, 0f)`, and the same for Ordering. **Change `BasePatience`/`BaseOrdering`, never `Patience`/`Ordering`.**

**Table sets (`TableUpdatesGroup`, only while `SPerformTableUpdate` exists):**
- **When it runs.** `SPerformTableUpdate` is requested by:
  - `RM/StartNewDay.BecomeDay` (`EnforcePaths = true`);
  - `RM/RequestTableUpdateAtNight.cs` (**every night frame**; `EnforcePaths = true`, `PathingSource = (-15,0,0)`, `ReplaceWithDisabledGhosts` on the first night frame);
  - `KM/PickUpAndDropAppliance.cs`.

  `KM/ClearTableUpdate.cs` (OrderLast) destroys it.
- `RM/CreateChairs.cs` (OrderFirst): for each table and each local side not blocked by `PreventsSitting(o)`, the rotated neighbour tile gets a ghost chair (`CApplianceGhostChair`, later a real `AssetReference.Chair`) when it is empty, **in the same room** (`if (OccupiedSpaces.Contains(vector) || room != base.TileManager.GetRoom(vector)) continue;`) and not the front door.
- `RM/MarkUnpathableChairs.cs` runs `NavMesh.CalculatePath(spec.PathingSource, pos)` and sets `ghost.IsPathable`. `RM/ReplaceGhostChairs.cs` (only on `SIsDayFirstUpdate`) turns pathable, enabled ghosts into real chairs and destroys the rest.
- `KM/AssembleTableSets.cs`:
  - Tables with `CHeldBy`, `CDestroyApplianceAtDay` or `CForSale` are removed from their set.
  - Each unassigned `CApplianceTable + CPosition` gets `CreateTableSet`, which adds `CTableSet, CDirtItem[], CTableSetGrabPoints[], CTableAffectedBy[], CTablePlace[], CTableSetParts[] (+ part)`, `CPartOfTableSet` on the part, `CPosition` (the part's), `CTableSetModifier`.
  - Non-individual tables join adjacent same-ID, same-room tables.
- `KM/FindTablePlaces.cs` (`UpdateAfter(AssembleTableSets)`) runs `places.Clear()` on **every** set, then for each part and each local orientation:
  ```
  if (component.PreventsSitting(orientation)) continue;
  if (room != TileManager.GetRoom(vector)) continue;                         // seat tile must be in the table's room
  if (!HasComponent<CApplianceChair>(occupant) || AssignedPlaces.Contains(occupant) || ... ||
      (component2.BackwardPosition - cPosition).Chebyshev() > 0.2f) continue; // a chair entity must be there, facing away from the table
  if (spec.EnforcePaths) { NavMesh.CalculatePath(spec.PathingSource, vector, -1, Path); if (Path.status != 0) continue; }
  places.Add(new CTablePlace { SeatPosition = new CPosition(vector, LookRotation(cPosition - vector)), TablePosition = cPosition, Chair = occupant });
  ```
- `KM/FindGrabPoints.cs`: every part is a grab point of its set, plus any reachable (`TileManager.CanReach`) neighbour with `CApplianceGrabPoint`.
- `KM/CountChairs.cs` (every frame): `ChairCount` = places whose chair is not a disabled or unpathable ghost. With `Entity.Null` the `HasComponent` is false, so the place counts.
- `KM/UpdateTableDirtyStatus.cs` (every frame, unoccupied sets): **not ready** if the set has `CTableSpawnDirt`, or any part has `CPreventUse`, holds an item (`_ComponentDataFromEntity_CItemHolder_3[parts[i]].HeldItem != default`, **an indexer, so every part must have `CItemHolder`**), or stores an item. `OrderingModifiers.SeatWithoutClear` cancels this. Otherwise it adds `CTableReadyForCustomers` via `ECB.End`.
- `RM/DetermineMaxTableSize.cs`: `SLargestTableSize` = the largest `ChairCount` among non-waiting sets.

**What makes a vanilla table valid:**
- a `CApplianceTable` with `CPosition`;
- not held, for sale or marked for destruction;
- at least one non-blocked side whose tile is in the **same room**, holds a `CApplianceChair` entity whose back faces the table, and (when `EnforcePaths`) is reachable on the navmesh from `(-15,0,0)`;
- empty: no held or stored items, no pending dirt.

A "seat" is a `CTablePlace` element: a seat pose, the table position and a chair entity. **The seat must be in the table's room and a chair must exist.** A table against a wall with one open side works if that side's tile is in the same room: sides facing the wall reach a different room or room 0 and are skipped. A hatch between rooms does not help. `LayoutBlueprint.HasReachingFeature` makes a hatch reachable for **players** (`TileManager.CanReach`), but both `CreateChairs` and `FindTablePlaces` compare room IDs, not reachability.

### 5. Ordering

- `KM/GroupHandleChoosingOrder.cs`:
  - The phase starts at `Starter`. If the phase has no menu items (or a dessert roll skips it), `phase = phase.Next()` (Starter→Main→Dessert→Complete). At `Complete` the group gets `CGroupStartLeaving`.
  - Otherwise `choosing.RemainingTime = settings.Patience.Thinking` (seconds; patience is inactive, `NewPhase(Thinking)`). Then `patience = NewPhase(Service)` (active, full) and `CGroupReadyToOrder`.
- **Taking the order** (`KM/GroupHandleReadyToOrder.cs`): `if (!HasComponent<CGroupPromptedForOrder>(e) && !has_instant_order) return;`.
  - `CGroupPromptedForOrder` comes from `KM/GroupPromptForOrder.cs`, a player interaction (`ItemInteractionSystem`) on any `CPartOfTableSet` whose set is occupied by a ReadyToOrder group. The alternative is the global status `CustomersOrderImmediately`.
  - It then fills `CRequestWaitingForItem` (every member for Main; starters by chance; a side for Main with chance `1-(1-SideChance*mod)^side_count`), sets `patience = NewPhase(WaitForFood)` and adds `CGroupAwaitingOrder`.
- `KM/AssignMenuRequests.cs` (default group, lambda on groups with `CRequestWaitingForItem`, main thread). For each request:
  - It first tries twitch `CManualOrder` and `COrderEncourager` appliances in the same room (`AttemptOrderSpecific`, **private**). Otherwise it calls `public void AddItemToGroupMember(EntityContext ctx, Entity group, int member_index, NativeArray<Entity> menu_entities, NativeArray<CMenuItem> menu_items, MenuPhase phase, ref float bonus_time)`.
  - `AddItemToGroupMember` calls `PickRandomMenuItem(menu_items, phase)`: a weighted pick among items whose `Phase == phase`; -1 if none, in which case **no item is ordered**. Then `OrderItem` creates the requested item entity (`CRequestItemOf{Group}`, ItemGroup configuration from `CAvailableIngredient` of that menu item) and appends `CWaitingForItem{ItemID, Item, Reward, MemberIndex, IsSide, DirtItem = DirtiesTo?.ID, Extra, SourceMenuItem = SourceDish, Satisfied = AutoSatisfied}`. `ExtraTimeGranted` goes into `bonus_time`, then `AddPatience(bonus, allow_over: true)`.
  - Menu items are queried as `CMenuItem` without `CDisabledMenuItem`. `CMenuItem{Item, Weight, Phase, SourceDish}` is created in `RM/HandleNewDish.cs` (EndOfDayProgressionGroup, triggered by a `CNewDish`) with `SourceDish = dish.ID`, together with `CAvailableIngredient`, `CMenuItemMain/Starter/Dessert/Side`.
- The order bubble (`KM/GroupOrderIndicator.cs`) needs `CWaitingForItem + CGroupMember + CAssignedTable` (and `CCustomerTablePlacement` on members, read through an indexer). It creates a `ViewType.ItemCollectionView` entity at the table set's position and removes it when the group is no longer Awaiting, AwaitingExtra or Eating.

### 6. Delivery, satisfaction, payment, leaving

- `KM/TakeForCustomerOrders.cs` (`ItemTransferPropose`): for every table set with `COccupiedByGroup`, it proposes moves (`TakeFromHolder`, `TakeFromProvider`, `TakeFrom*Split`) from each of its `CTableSetGrabPoints` into the set entity with `TransferFlags.OnlyOrderSatisfaction` (and from pathable buffets). An item placed on the table is matched automatically within a frame; no extra interaction is needed.
- `KM/AcceptIntoOrderSatisfaction.cs` (`ItemTransferAccept`): finds the first unsatisfied `CWaitingForItem` that `OrderingHelpers.IsRequestSatisfied(ctx, request, candidate)` accepts (or that a side can be taken from). `AcceptTransfer` sets `Satisfied = true`, handles a provided side or satisfy-anything, and **destroys the delivered item: `ctx.Destroy(comp2.Item);`**.
- `PostResolveSatisfactionsGroup` (`HandleSatisfiedOrder(..., ref COrderAcceptance details)`):
  - `KM/GrantMoneyForSatisfactions.cs`: `CGroupReward.Amount += FlatFee + item reward (+ItemGroup rewards, +CUnlockRewardBoost, ×patience if PayBasedOnPatience) + BonusPerDelivery`.
  - `KM/AddDirtItems.cs`: `CDirtItem{DirtiesTo}` on the table set, only if `DirtiesTo != null`. FTF clears `DirtiesTo`, so this is a no-op.
  - `KM/HandleDeliveryPatience.cs`: the first non-side delivery switches patience to `NewPhase(GetFoodDelivered)` (15 s by default); later ones add `FoodDeliverBonus`.
- `KM/GroupHandleAwaitingOrder.cs`:
  - When every `CWaitingForItem` is `Satisfied` (or is an optional side), it sets `patience = NewPhase(Eating)` and adds `CGroupEating{RemainingTime = settings.Patience.Eating * CEatingTimeFactor.Factor}`. It applies `PriceModifier` to the reward, calls `CommitCompletedGroups.AddEvent`/`CommitGroup`, shows a money popup, and adds the reward to `profit`. **Money is paid here** (`SMoney.Amount + profit` at the end of `OnUpdate`).
  - With **no** `CWaitingForItem` entries, "all satisfied" is vacuously true and the group goes to Eating with reward 0.
  - The change-mind logic (`ChangeMindModifier`, Halloween) can send the group back to ReadyToOrder.
- `KM/GroupHandleEating.cs`, while eating:
  - Mess roll: `Random.value < members * 0.4 * dt * MessFactor` unless `PreventMess`. It creates a `CMessRequest` at a member's position.
  - Extras: `Extra != 0`, chance `0.2 * dt`, leads to `CGroupAwaitingExtra` with `GetFoodDelivered` patience.
  - At 0: `phase.Next()` (or repeat with `RepeatCourseModifier`), `NewPhase(Thinking)`, back to `CGroupChoosingOrder`, and `CTableSpawnDirt` on the table.
- After the last course, Choosing reaches `Complete` and adds `CGroupStartLeaving`.
- `KM/GroupHandleStartLeaving.cs`:
  - It adds `CTableSpawnDirt{ReuseConsumables = Random < ConsumableReuseChance}` to the table and removes `CAssignedTable`, the table's `COccupiedByGroup`, menu/stand occupancy, `CGroupAwaitingOrder`, `CGroupReadyToOrder` and `CQueuePosition`.
  - For each member **that has `CMoveToLocation`**, it removes it and adds `CCustomerLeaving`.
  - It creates an anonymous **`CGroupServedEvent`, also on failures**, then `CGroupLeaving`.
- `RM/SpawnTableDirt.cs`: dirt items go into part[0] storage; non-reused `CDestroyAfterTableUsed` attachments are destroyed; `CTableSpawnDirt` is removed.
- `KM/CustomerView.cs` `UpdateSystem`: `if (ctx.Has<CCustomerLeaving>(entity)) { moveTarget = new Vector3(-30f, 0f, front_door.z); }`.
- `RM/DespawnCustomerGroups.cs` (`DestructionGroup`): `bounds = new Bounds(Vector3.zero, new Vector3(20f, 10f, 20f))`. A leaving group and its members are destroyed once **every** member is outside |x| ≤ 10, |z| ≤ 10.

### 7. Failure (lost customers)

Every `CLoseLifeEvent` in the code:

| Where | Trigger | What happens to the customers |
| --- | --- | --- |
| `KM/UpdateQueuePatience.cs` line ~123 | Shared queue bar < 0 | Bar resets; **nobody leaves** |
| `KM/UpdateCustomerImpatience.cs` line ~219 | Seated group's `CPatience.RemainingTime <= 0` (Active only) | `CGroupStartLeaving`, then the normal leave path (section 6). With `DestroyTableIfLeave` the table parts get `CIsBroken` instead of a lost life |

`UpdateCustomerImpatience` lambda (groups without `CGroupLeaving`/`CGroupStartLeaving`):
- `num = 1`; 0 with `InfinitePatienceIfQueue` while the vanilla queue is non-empty; 0 unless `CAtTable || CAssignedStand`.
- ×4 when the status `CustomersLosePatienceInRoom` applies and a player in the room faces them; ×0.5 with `BonusPatienceWhenNearby` and a player within 2.
- `settings.AddPatience(ref patience, -dt * num * player_factor)`, where `AddPatience` divides by `Patience[reason]` seconds and `player_factor = DifficultyHelpers.PatiencePlayerCountModifier(players)` (0→0.5, 1→0.65, 2→1, 3→1.1, 4+→1.15). **The real duration is `Patience[reason] / player_factor` seconds.**
- `CGivePatienceReset` refills the bar.

`RM/HandleLifeLoseEvent.cs` counts and destroys the events and decrements `SKitchenStatus.RemainingLives`. FTF's `SuppressVanillaLives` (`UpdateBefore(HandleLifeLoseEvent)`) already destroys them during a match. **The event is anonymous: it does not say which group or table caused it.** `RM/CustomersLeaveOnGameOver.cs` (GameOverSystem) adds `CGroupStartLeaving` to every group under `SGameOver`.

### 8. Day end and night

- `RM/AdvanceTime.cs` (`TimeManagementGroup`): `TimeOfDayUnbounded += dt / DayLength` during the day; `if ((singleton.TimeOfDayUnbounded >= 1f && CustomerGroups.IsEmpty) ...) BecomeNight();`. **The day does not end while any `CCustomerGroup` exists**, including leaving groups that haven't despawned. It is frozen under `SGameOver`/`SPracticeMode`.
- Spawning stops by itself: `CreateCustomerGroup` is a DaySystem and vanilla schedule times are ≤ 1 (except `CustomersAfterClosingTime`).
- `RM/DestroyCustomersAtNight.cs` (NightSystem, `DestructionGroup`) destroys every `CCustomer`/`CCustomerGroup`. `KM/EnforceBounds.cs` clamps every `CPatience` to `[0, StartTime]` each frame.

### 9. Patience display

All patience bars use one vanilla view, `KM/CustomerIndicatorView.cs`. Its `ViewData` is `{HasPatience, Patience, PatienceReason, Drink, WantsDrink, IsHidden, PatienceFactors, IsObfuscated, IsActivelyDecreasing}`, a vanilla MessagePack type, so it is network-safe. `UpdateSystem` has two jobs:
- **job0**: every entity with `CLinkedView + CCustomerIndicator` gets `ViewData` from its `CCustomerIndicator{HasPatience, Patience, PatienceReason, Drink, WantsDrink, PatienceFactors}`, with `IsObfuscated = HasStatus(HiddenPatienceBars)`, `IsActivelyDecreasing = true`, and `IsHidden` always false.
- **job1**: the `SQueueMarker`'s indicator gets `IsHidden = !patience.Active`, `IsActivelyDecreasing = LastUpdateRate != 0`.

The bar is drawn as `Patience²` (`SetBar(Clamp01(p*p*1.01-0.01))`) and flashes below 0.5.

Who creates indicators:
- `KM/ManageCustomerIndicators.cs` (`IndicatorManager`, `ViewType.CustomerIndicator`, `ViewMode.World`): one per `CCustomerGroup` that has `CAtTable` or `CAssignedStand`, `CPosition`, `CPatience` and no `CGroupLeaving`. Its `UpdateIndicator` copies the group's `CPatience` into `CCustomerIndicator` and puts the indicator at the group position + 0.1y, which is the table position while seated (section 4).
- `KM/ManageQueueIndicator.cs` (`ViewType.QueueIndicator`): one, always, at `GetFrontDoor() + (0,0.5,0)`, hidden while the shared queue bar is inactive.
- Indicators carry `CIndicator{Source}`. `KC/DestroyOrphanedIndicators.cs` destroys any whose source lacks `CHasIndicator`, so **an FTF-made bar must not carry `CIndicator`** unless its source keeps `CHasIndicator`.

Players in line (no `CAtTable`) have no vanilla bar. **Vanilla bars therefore appear only on seated groups and on the shared queue, and the queue bar is hidden unless the vanilla `CQueue` holds someone near the front door.**

### 10. Movement and pathing

- Customers are moved by a Unity **NavMeshAgent in `CustomerView`**:
  - `Agent.SetDestination(Data.MoveTarget)` when `isOnNavMesh`.
  - A stuck check every 2 s; after 10 s stuck it warps to the target.
  - `SetPosition` warps the agent when the ECS position differs by more than 0.5.
- `CRequiresView.PhysicsDriven = true`, so `KC/UpdateViewPositions.cs` (`CheckForPhysicsUpdate`) reads the host's view position back into ECS `CPosition`. **The host's navmesh decides where customers really are.** Clients simulate their own agents and are corrected by warps.
- The navmesh is built once, in `KC/LayoutView.cs` `UpdateData`, on first init: `Builder.Build(); UpdateNavmesh();`. `UpdateNavmesh` (public) rebuilds all `Surfaces`, but nothing else calls it.
  - The surface collects child physics colliders on layers `"Statics"` and `"NavMesh Level Geometry"`.
  - Its floor is a `BoxCollider` with `center (-10,0,0)`, `size (40, 0.01, 20)`, so **the walkable floor spans x ∈ [-30, 10], z ∈ [-10, 10]**. Walls and statics inside it carve holes.
  - Appliances carve with `NavMeshObstacle`: KitchenLib copies the Countertop's obstacle onto custom appliance prefabs when `AutoGenerateNavMeshObject` (default true; KitchenLib.Customs/CustomAppliance.cs). That vanilla appliances carry one is inferred, **UNVERIFIED**.
  - Colliders added after the first build are ignored unless `UpdateNavmesh()` is called again.
- Doors and features: `LayoutBuilder.BuildWalls` builds a wall between differing rooms unless there is a feature; `FeatureType.Hatch` builds `HatchPrefab` (`BuildWallBetween(..., is_hatch: true)`); door features build a door prefab with a hidden hatch object. That door colliders aren't baked as blockers is inferred from customers walking through front doors, **UNVERIFIED**.
- Reachability for player interaction is separate from navmesh. `LayoutExtensions.CanDirectReach`: same room, or `HasReachingFeature`, where `IsReaching` = any door or `Hatch`.
- **For customers to cross a large lot to a spot outside a truck wall:**
  1. The whole lot must be inside x ∈ [-30,10], z ∈ [-10,10] **or** FTF must add a larger floor collider on layer `NavMesh Level Geometry` under the LayoutView and call `LayoutView.UpdateNavmesh()` on every machine (postfix on `LayoutView.UpdateData`, like `src/Lobby/GarageDoor.cs`). The second is plausible but **UNVERIFIED**.
  2. Nothing between the lot and the ring tile may be a collider on `Statics`/`NavMesh Level Geometry` (this matters for milestone B's player confinement).
  3. The spawn point and the leave target `(-30, 0, frontDoor.z)` must be on the navmesh and connected.
  4. Leaving groups pop out of existence at |x| or |z| > 10.

---

## Part 2: milestone C, the serving hatch

### Can a hatch be a vanilla one-seat table with its seat outside the truck room?

Each system the hatch must pass:

| System | Check | Seat outside the truck room |
| --- | --- | --- |
| `AssembleTableSets` | `CApplianceTable + CPosition`, not held, for sale or `CDestroyApplianceAtDay` | **Passes** (individual table, `CImmovable` keeps `MarkOutsideAppliancesForDestruction` off it) |
| `CreateChairs` | `room != GetRoom(vector)` → skip | **Fails**: no chair is created on the ring tile |
| `FindTablePlaces` | same-room check, a `CApplianceChair` occupant facing away, and a navmesh path from `(-15,0,0)` | **Fails** on room and chair; the path depends on the layout |
| `CountChairs` / `DetermineMaxTableSize` | count of `CTablePlace` | 0, which also trips the `TableSize` start-day warning |
| `OpenTables` / `ResolveCustomerAssignments` | `MaxCapacity = CTablePlace.Length = 0`, so `CanFit` fails | **Fails**: never offered |
| Everything after seating (`MoveCustomersToAssignedLocation`, `GoingToTable`, ordering, `TakeForCustomerOrders`, `AcceptIntoOrderSatisfaction`, eating, leaving, indicators) | needs a table set with a `CTablePlace` per member; doesn't care about rooms | **Passes** once a place exists |

So pure vanilla can't do it. It fails in exactly two places, chairs and places, both inside `TableUpdatesGroup`. Everything downstream is room-agnostic.

A pure-vanilla variant does exist: put the table on the **ring tile** (lot room) behind a `Hatch` feature and let vanilla put a chair on the next lot tile. Players reach it across the hatch, because `TileManager.CanReach` honours reaching features in `AttemptInteraction`. It needs no seat writer, but it puts the customer on a chair two tiles out, blocks the ring tile, shows a chair, depends on `PathingSource (-15,0,0)` being connected, and real chairs appear only on `SIsDayFirstUpdate`. **Keep it as fallback 1** (it is a layout change, not a code change).

**Fallback 2, an FTF-owned flow without a table set,** is feasible because `AssignMenuRequests` works on any group with `CPatience, CPosition, CCustomerSettings, CRequestWaitingForItem, CGroupMember`, and `OrderingHelpers.IsRequestSatisfied(ctx, request, candidate, out side)` is public. It would have to reimplement:
- delivery: a hand-over interaction or transfer system, because `TakeForCustomerOrders` needs an occupied `CTableSet`;
- the order bubble: a manual `ItemCollectionView` entity with a `CDisplayedItem` buffer, `CInterfaceOf` and `CPosition`;
- the window bar: manual `CCustomerIndicator`, because the vanilla one needs `CAtTable`;
- payment and the reward sum;
- cleanup of requested items.

That is about five pieces more code to maintain than the recommendation, for no extra safety, so it is not recommended unless the table-set path fails at runtime.

### Recommendation: vanilla table set, FTF-written seat, FTF seating

**Layout contract** (milestone B must provide this; the sizes stay provisional):
- The truck room's front wall has a `FeatureType.Hatch` between **hatch tile H** (inside the truck) and **window tile W** (the ring tile outside). This gives the hatch wall prefab, and players can reach across.
- W is in a room other than the truck (ring or lot). W and the lane outward from it are on the navmesh (Part 1 §10) and reachable from the customer entrance. **Milestone B must confine players without baked colliders between ring and lot.** Use an ECS position clamp in the style of `RM/EnforcePlayerBounds.cs`, or colliders on a layer outside `Statics`/`NavMesh Level Geometry` that customers' rigidbodies ignore (the layer collision matrix is **UNVERIFIED**).
- A front door feature exists, because `GetFrontDoor` feeds the leave target `z` and the player-bounds teleport. The path to `(-30, frontDoor.z)` must be open.

**Appliance:** KitchenLib `CustomAppliance` "FTF Serving Hatch":
- `Prefab`: a Countertop clone or similar. With `AutoGenerateNavMeshObject` left true, the obstacle carves tile H only.
- `IsPurchasable = false`; also keep it out of the shop filter.
- `Properties`:
  - `new CItemHolder()`: required, because `UpdateTableDirtyStatus` indexes `CItemHolder` on every table part.
  - `new CApplianceTable { IsIndividualTable = true, PreventSittingUp = true, PreventSittingDown = true, PreventSittingLeft = true, PreventSittingRight = true }`, so vanilla creates no chairs and finds no places, and never joins neighbours.
  - `new CImmovable()`: it can't be picked up (`PickUpAppliance`/`PickUpAndDropAppliance` check it) and isn't destroyed as "outside".
- No `CItemStorage` and no table modifiers.

FTF creates the hatch at match build (entity with `CCreateAppliance{ID}` + `CPosition(H, rotation facing W)`) and adds the host-only marker `CFtfHatch { int Truck; Vector3 Window; }`, with W taken from the layout's hatch feature rather than from the rotation.

**New components** (host-only, `IModComponent`):
- `CFtfHatch{Truck, Window}`.
- `CFtfAtWindow` (group tag).
- `CFtfServed` (group tag).
- `CFtfInLine{int Seq}` (D).
- `CFtfLineBar{float Remaining; Entity Indicator}` (D, on the truck).
- `CFtfTruckRecipe{int Dish; int Stars}` (D, on the truck).

Existing: `CFtfCustomer{Truck, WalkAways}`, `CFtfLeaving`, `CFtfServedEvent{Truck}`, `CFtfWalkAwayEvent`.

**Systems.** Every one returns unless `FTFFeatures.IsMatch(EntityManager)` and `SFtfMatch` exists and is not `Ended`; that guard is what leaves normal runs untouched. They use `EntityManager` directly (main thread).

| # | System | Placement | Job |
| --- | --- | --- | --- |
| C1 | `FtfHatchSeats` | `[UpdateInGroup(TableUpdatesGroup)] [UpdateAfter(FindTablePlaces)]` (`ClearTableUpdate` is OrderLast), plus a self-heal pass in a second, unattributed system | For each `CFtfHatch` part with `CPartOfTableSet`: set the set's `CTablePlace` buffer to exactly one place: `{ SeatPosition = new CPosition(W, quaternion.LookRotation(H - W, up)), TablePosition = H, Chair = Entity.Null }`. `FindTablePlaces` clears it on every table update (every night frame, `BecomeDay`, appliance drops), so it must run after it. Log once per set: truck, H, W, set entity, and `NavMesh.CalculatePath(entrance, W).status` |
| C2 | `FtfSuppressVanillaSchedule` | `[UpdateInGroup(CustomerSchedulingGroup)] [UpdateAfter(CreateCustomerSchedule)] [UpdateAfter(SplitCustomerGroups)] [UpdateAfter(CustomerGroupsMaxSize)] [UpdateAfter(CustomersAreCats)]` | Destroy every `CScheduledCustomer`; `Set(new CreateCustomerSchedule.SAnalysis { SmallestGroupPossibility = 1, LargestGroupPossibility = 1 })` so `ManageStartDayWarnings.TableSize` (`LargestTableSize < SAnalysis.LargestGroupPossibility`) doesn't block day start. No Harmony needed |
| C3 | `FtfSpawnCustomers` | DaySystem-style (needs `SIsDayTime`) | In C: a fixed interval. In D: the volume rule. Calls `World.GetExistingSystem<CreateCustomerGroup>().NewGroup(genericType, 1, false)`, then sets the member's `CPosition` to the lot entrance (the vanilla spawn `Bounds.min.x - 10` may be off the navmesh) and tags the group (as C4) in the same call |
| C4 | `FtfTagArrivals` | `[UpdateInGroup(UpdateCustomerStatesGroup)] [UpdateBefore(GroupHandleArrive)]` | Safety net for any `CGroupArrive` group in a match. Remove `CGroupArrive` (so the vanilla queue never sees it). `CGroupMealPhase.Phase = Main` (skips starters). `BaseOrdering`: `PreventMess = true`, `RepeatCourseModifier = 0`, `ChangeMindModifier = 0`. `BasePatience.Thinking = 1`, `Eating = 0`. Add `CFtfCustomer{Truck}` (C: the one crewed truck), `CGroupQueue` (Queue animation, `CGroupPhaseQueue`), `CFtfInLine{Seq = counter++}`, and a `CMoveToLocation` for the member (needed later by `GroupHandleStartLeaving`) |
| C5 | `FtfSeatWindowCustomer` | `[UpdateInGroup(CustomerAssignmentGroup)] [UpdateAfter(ResolveCustomerAssignments)]` | Per truck whose hatch set exists, has `CTablePlace.Length >= 1`, has no `COccupiedByGroup`, and `!Has<SPerformTableUpdate>()`: take the lowest-`Seq` `CFtfInLine` group and do what `MakeAssignment` + `OpenTables.Accept` do. See the steps below. Reset the truck's line bar (D) |
| C6 | `FtfAutoPrompt` | `[UpdateInGroup(UpdateCustomerStatesGroup)] [UpdateBefore(GroupHandleReadyToOrder)]` | `AddComponent<CGroupPromptedForOrder>` to `CFtfCustomer + CGroupReadyToOrder` groups. The order is taken without a player; `Service` patience lasts one frame |
| C7 | `FtfServeAndLeave` | `[UpdateInGroup(UpdateCustomerStatesGroup)] [UpdateBefore(GroupHandleEating)] [UpdateBefore(GroupHandleStartLeaving)]` | Groups with `CFtfCustomer + CGroupEating`. See the steps below |
| C8 | `FtfWindowLoss` | same placement as C7 | `CFtfCustomer + CGroupStartLeaving`, without `CFtfServed`/`CFtfLeaving`, and no `SGameOver`: this can only be a window-patience expiry (`UpdateCustomerImpatience`). In C: raise `CFtfWalkAwayEvent` and add `CFtfLeaving`; vanilla then walks them off. In D: the expiry rules in Part 3 |
| C9 | `FtfStandAtWindow` | `[UpdateAfter(MembersUpdateState)]` (default group; views run later in `ViewSystemsGroup`) | For members of `CFtfAtWindow` groups, set `CCustomerState.CurrentState = Queue` (standing). This overrides `AtTable` so the customer doesn't sit in mid-air. `CCustomerState` is read only by `CustomerView`. Whether the Queue or Normal idle looks better is **UNVERIFIED** |

C5 steps, in this order:
1. Remove `CFtfInLine`, `CGroupQueue`, `CGroupArrive`.
2. `AddComponentData(set, new COccupiedByGroup{Group = g})`.
3. `AddComponentData(g, new CAssignedTable{Table = set})`.
4. Add `CGroupGoingToTable`, `CGroupStateChanged`, `CUpdateGroupInstruction`, `CFtfAtWindow`.
5. Set `BasePatience.WaitForFood = GetFoodDelivered = WindowSeconds × bonus × PatiencePlayerCountModifier(players)`. Multiplying by the factor cancels the vanilla player-count drain.

From there vanilla does `MoveCustomersToAssignedLocation` (to W + 0.1 toward H), `GroupHandleGoingToTable` (arrival within 1.0), Choosing and ReadyToOrder. **Bypassing `OpenTables` also bypasses `CTableReadyForCustomers`.** Food pre-placed on the hatch is matched as soon as the next customer orders, instead of blocking the hatch, which it would under `UpdateTableDirtyStatus`.

C7 steps:
1. Check that the `CWaitingForItem` buffer has at least one `Satisfied && !IsSide` entry. Otherwise log `[FTF] Window customer at truck {t} had nothing to order`, add `CFtfLeaving` and skip the reputation change.
2. `RemoveComponent<CGroupEating>`.
3. Add `CGroupStartLeaving`, `CGroupStateChanged`, `CFtfServed`.
4. Create an entity with `CFtfServedEvent{Truck}`.

`GroupHandleStartLeaving` then frees the table (`COccupiedByGroup` removed, `CTableSpawnDirt` added and immediately cleared by `SpawnTableDirt` because `DirtiesTo` is null), sets `CCustomerLeaving` and `CGroupLeaving`. This skips messes, extras, repeat courses and desserts. Eating time is zero because the group never runs a single `GroupHandleEating` tick.

**What runs unchanged:**
- assembling the hatch's table set, grab points and `CountChairs`;
- `MoveCustomersToAssignedLocation`, `GroupHandleGoingToTable`, `AssignCustomerLocations`, `UpdateCustomerGroupPosition`, `UpdateCustomerGroupSettings`;
- Choosing, ReadyToOrder, `AssignMenuRequests` (with the D filter), `GroupOrderIndicator` (the bubble at the hatch);
- `UpdateCustomerImpatience` (the window bar), `ManageCustomerIndicators` (the window bar view);
- `TakeForCustomerOrders`, `AcceptIntoOrderSatisfaction` (consumes the item), `GrantMoneyForSatisfactions`, `HandleDeliveryPatience`, `GroupHandleAwaitingOrder` (pays `SMoney`);
- `GroupHandleStartLeaving`, `CustomerView` leaving, `DespawnCustomerGroups`.

**Bypassed (no patches):** `CreateChairs`/`FindTablePlaces` for the hatch (C1 overwrites), `OpenTables`/`ResolveCustomerAssignments` (C5), `GroupHandleArrive`/`ManageQueue`/`UpdateQueuePatience` (never fed), `GroupHandleEating` (C7), the vanilla schedule (C2). **Harmony targets in C: none.**

**The item:** vanilla `AcceptTransfer` destroys the delivered dish, and `AddDirtItems` is a no-op with `DirtiesTo = null` (`src/ToGo/ToGoServingware.cs`). To-go box art is H.

**Reputation:** C7 raises `CFtfServedEvent{Truck}`, which the existing `ApplyReputationEvents` consumes. Do **not** use vanilla `CGroupServedEvent`: `GroupHandleStartLeaving` raises it on every leave, failures included.

**Multiplayer:** all of this is host ECS. Clients receive only vanilla views:
- `CustomerView` (positions are physics-driven from the host);
- `CustomerIndicatorView` (window bar);
- `ItemCollectionView` (bubble);
- `MoneyPopup`;
- the hatch's appliance view, which is the KitchenLib GDO, present on clients because every player runs FTF.

No modded `IViewData`. If FTF extends the navmesh, do it in a `LayoutView.UpdateData` postfix on **every** machine so client agents don't jitter.

**Assumptions that remain (C):**
1. Customers can path to W, and W isn't carved away by the hatch wall or obstacle (**UNVERIFIED**; vanilla chairs beside walls suggest it works).
2. The `HatchPrefab` collider blocks walking but not interaction (**UNVERIFIED**, asset data).
3. Customers standing on the ring don't trap players and vice versa (physics, **UNVERIFIED**).
4. The Queue animation at the window looks acceptable.

### C test log lines (add them)

- `[FTF] Hatch seat truck {t}: H {h} W {w} set {e} path {status}` (C1, once per set and on change).
- `[FTF] Seat truck {t}: group {g} line {n}` (C5).
- `[FTF] Order truck {t}: item {itemId} dish {SourceMenuItem}` (log in the D Harmony prefix, or by reading `CWaitingForItem` when `CGroupAwaitingOrder` appears).
- `[FTF] Served truck {t}` (C7).
- `[FTF] Window lost truck {t} walkAways {w} -> {outcome}` (C8).
- A watchdog: a `CGroupGoingToTable` group older than 15 s logs `[FTF] Window customer not arriving: dist {d}`.

---

## Part 3: milestone D, lines and patience

**Lines replace the vanilla queue.** Vanilla never sees FTF groups (C4 removes `CGroupArrive` before `GroupHandleArrive`, so `CQueue` stays empty). The vanilla queue bar's `CPatience` therefore never activates and stays hidden (job1: `IsHidden = !Active`). No patch is needed for `GroupHandleArrive`, `ManageQueue`, `UpdateQueuePatience` or `CustomersInQueue`: `CustomersInQueue` needs `CQueuePosition`, which FTF never adds.

`FtfManageLines` (`[UpdateAfter(UpdateCustomerStatesGroup)]`, like `ManageQueue`):
- Per truck, order its `CFtfInLine` groups by `Seq`.
- Slot `k` = `W + Outward × (k+1)`, where `Outward = normalize(W - H)`. Bend sideways when a lane would leave the lot or reach the next truck's lane.
- Members get `CMoveToLocation{Location = slot, DesiredFacing = slot - Outward, StoppingDistance = 0.25}`, written only when the slot changes.
- Never touch `CFtfAtWindow` groups.

"Line length" for a truck = (window occupied ? 1 : 0) + its `CFtfInLine` count.

**Truck choice** (in C3 when a customer spawns, and in transfers):
- Candidates: trucks that are not `CFtfEliminated` and have crew (uncrewed trucks are inert).
- Weight `w_t = handicap_t / (1 + L_t)^k`, with `handicap = crew / maxCrew` (1 until F) and `k` = config (default 1). Pick by weighted random.
- No candidate: don't spawn.

**Each truck orders only its recipe.** `CFtfTruckRecipe{Dish}` lives on the truck entity. Two Harmony prefixes:
- `AssignMenuRequests.AddItemToGroupMember(EntityContext ctx, Entity group, int member_index, NativeArray<Entity> menu_entities, NativeArray<CMenuItem> menu_items, MenuPhase phase, ref float bonus_time)` (public).
- `AssignMenuRequests.AttemptOrderSpecific(EntityContext ctx, CItem data, NativeArray<Entity> menu_entities, NativeArray<CMenuItem> menu_items, MenuPhase phase, Entity group, ref float bonus_time, int member_index)` (private; target it with `AccessTools.Method`).

Prefix signature: `static void Prefix(AssignMenuRequests __instance, Entity group, ref NativeArray<CMenuItem> menu_items, out NativeArray<CMenuItem> __state)`. If `group` has `CFtfCustomer` and an FTF match is running:
1. Copy `menu_items` to a `TempJob` array.
2. Set `Phase = MenuPhase.Complete` on every entry whose `SourceDish != truck dish`. This keeps indices aligned with `menu_entities`, and `PickRandomMenuItem` skips other phases. Zeroing weights would not be enough: `Random.Range(0, total)` can return 0 and select a zero-weight item.
3. Assign it to `menu_items` and put it in `__state`.

A Postfix disposes `__state`. A truck dish with no item for the phase leaves the request empty; C7's check catches that. Prerequisite: every truck's dish must have `CMenuItem` entities, created by `RM/HandleNewDish.cs` from a `CNewDish`. Log the distinct `SourceDish` values of `CMenuItem` at day start.

**Window bar:**
- It is the window customer's own vanilla `CPatience`, drawn by vanilla `ManageCustomerIndicators` because the group has `CAtTable`, positioned at H.
- It runs `WaitForFood` after the order is taken, then `GetFoodDelivered` after a partial delivery.
- C5 sets both to `WindowSeconds × bonus × PatiencePlayerCountModifier(players)`. Multi-item orders reset the bar to full on the first delivery (`HandleDeliveryPatience`), which is accepted.
- `ExtraTimeGranted` from the ordered item extends the bar (`AddPatience(..., allow_over: true)`).
- Patience is inactive while the customer walks from the line to the window and while Thinking (1 s), so the bar shows full then.

**Line bar** (`FtfLineBars`, unattributed, host):
- Per running crewed truck, keep `CFtfLineBar{Remaining}` on the truck entity. `waiting` = its `CFtfInLine` groups whose member is within 1.0 of their slot, so the bar doesn't run while customers are still walking across the lot. That is a design choice; drop the "arrived" condition if the roadmap means otherwise.
- `waiting == 0`: `Remaining = 1` and destroy the indicator.
- Otherwise:
  - Ensure an indicator entity exists, `CreateEntity(CCustomerIndicator, CPosition, CRequiresView{Type = ViewType.CustomerIndicator, ViewMode = ViewMode.World})`. **Do not add `CIndicator`** (`DestroyOrphanedIndicators` would kill it).
  - `Remaining -= dt / (LineSeconds × bonus)`.
  - Write `CCustomerIndicator{HasPatience = true, Patience = Remaining, PatienceReason = PatienceReason.Queue}` and `CPosition` = slot 0 + 0.1y.
- Vanilla job0 turns this into the vanilla `CustomerIndicatorView.ViewData`, which is network-safe.
- On line advance (C5 seats someone): `Remaining = 1`.
- On `Remaining <= 0`: the expiry rule for the lowest-`Seq` group (longest waiting in this line; transferred customers join at the back), then `Remaining = 1`. One expiry removes one customer.

**Only two bars per truck:** the window bar (vanilla, automatic) and the line bar (FTF). Vanilla adds no others: there are no `CAssignedStand` groups, and the queue bar stays inactive. The `HiddenPatienceBars` status would obfuscate both, which is correct.

**Expiry and transfer:**
- Rule: `transfer = WalkAways == 0 && otherCandidates > 0 && Random.value < TransferChance (0.35, clamp 0.25..0.5)`. Otherwise the customer leaves.
- Reputation: `-10` if `WalkAways == 0`, else `-5` (`Reputation per transferred customer lost`).
- Leaving: add `CFtfLeaving`. A transferred customer gets `WalkAways = 1` and leaves the lot on their next loss.
- **Rework needed:** `ReputationRules.OnQueuePatienceExpired` and `ApplyReputationEvents.ApplyWalkAway` (`src/Match/`) encode the old Q-B rule: always go to another truck first, and pick the target uniformly. D must move the decision into the expiry systems (they know the customer and can move it) and make the event carry only `{Truck, Loss}` and the counters.
- **Line customer:**
  - Leave: remove `CFtfInLine`, `CGroupQueue`; add `CFtfLeaving`, `CGroupStartLeaving`. `GroupHandleStartLeaving` gives members with `CMoveToLocation` `CCustomerLeaving` (which C4 guaranteed).
  - Transfer: set `CFtfCustomer.Truck`, `WalkAways = 1`, give a new `Seq` (back of the target's line); `FtfManageLines` walks them there.
- **Window customer** (C8, before `GroupHandleStartLeaving`):
  - Leave: keep the vanilla `CGroupStartLeaving`, add `CFtfLeaving`.
  - Transfer: **unseat in place** with `EntityManager`. Steps below.

Window unseat steps:
1. Destroy every `CWaitingForItem[i].Item` entity. While the group still exists they are not orphans, so `DestroyOrphanedRequestItems` would not catch them.
2. Remove `CGroupStartLeaving, CGroupAwaitingOrder, CGroupAwaitingExtra, CGroupReadyToOrder, CGroupPromptedForOrder, CGroupChoosingOrder, CGroupGoingToTable, CGroupEating, CWaitingForItem, CWaitingForItem.Marker, CAssignedTable, CFtfAtWindow`.
3. Remove `COccupiedByGroup` from the hatch set.
4. `CPatience = new CPatience(PatienceReason.Seating)` (inactive); `CGroupMealPhase = Main`.
5. Add `CGroupQueue, CGroupStateChanged, CFtfInLine{new Seq}`.
6. Remove `CCustomerTablePlacement` from the member.

The bubble and the vanilla indicator clean themselves up: `GroupOrderIndicator` drops `CHasItemCollectionIndicator` when not Awaiting/Eating, and `ManageCustomerIndicators` drops the indicator when `CAtTable` is gone. Log `EntityManager.GetComponentTypes(group)` on every unseat for the first playtest. This is **UNVERIFIED** end to end. The simpler alternative, destroying the group and spawning a fresh one at the same spot, needs a `DestructionGroup`-timed destroy because of pending `ECB.End` commands on the old group, and it shows a visual pop.

**Recipe bonus:** `bonus = 1 + 0.15 × (stars - 1)` (`Dish.Difficulty`, as in `RecipePool`). It applies to `WindowSeconds` (C5) and `LineSeconds`. The sudden-death shrink (E) multiplies the same two numbers.

**Volume:** `FtfSpawnCustomers` (needs `SIsDayTime`, host). This replaces the vanilla schedule, which C2 suppresses.
- `N(day) = BasePerTruck × crewedRunning × (1 + DailyIncrease × (day - 1))` (config; compare with vanilla's `dayLength/25 × num4 × playersMod`).
- Each frame: `acc += dt × N / STime.DayLength`; while `acc >= 1 && STime.TimeOfDayUnbounded < ClosingFraction (1.0)`: spawn one and `acc -= 1`.
- `SIsDayFirstUpdate`: spawn one per candidate truck so nobody starts idle.
- Eliminations change `crewedRunning`, and the rate follows on the next frame.
- It ignores `CustomerPlayersRateModifier`, `SKitchenParameters` and spawn modifiers by construction.

**Closing time:** the spawner stops at `TimeOfDayUnbounded >= 1`. `AdvanceTime` already waits for `CustomerGroups.IsEmpty`, so lines drain (served or lost, bars keep running) before night. `DestroyCustomersAtNight` cleans up anything left.

**Plain customers only:**
- FTF spawns only the generic type (`IsGenericGroup`, or `CustomerTypeReferences.GenericCustomer`) with `is_cat = false`.
- Special types and cats exist only through the vanilla schedule (`CCustomerSpawnDefinition`, `CustomersAreCats`), which C2 destroys.
- `AttachCustomerProperties` still attaches the generic type's `Properties`. That list is believed empty, **UNVERIFIED** (log it once).

**Group size 1:** `NewGroup(type, 1, false)`. `SplitCustomerGroups`, `CustomerGroupsMaxSize` and `AutoGrowGroupSizes` only touch `CScheduledCustomer` or `SKitchenParameters`, neither of which FTF uses. No patch needed.

**Elimination** (hook into `EliminateTrucksAndEndMatch`): for that truck's line and window groups, add `CFtfLeaving` and `CGroupStartLeaving`, with no reputation change. Remove `CFtfInLine`; the window group is handled by vanilla `GroupHandleStartLeaving`. Destroy its line-bar indicator.

**Game over guard:** `CustomersLeaveOnGameOver` adds `CGroupStartLeaving` to every group under `SGameOver`, which the interim match end creates. C8 must ignore everything while `SGameOver` exists or `SFtfMatch.Ended`.

---

## Part 4: risks, most likely first

| # | Risk | How it shows up |
| --- | --- | --- |
| 1 | Navmesh doesn't cover the lot or W, or B's confinement colliders block customers: spawned customers stand still, or never reach the window | C1 log `path {status}` not `PathComplete`; C5 watchdog `[FTF] Window customer not arriving`; add a watchdog for line members whose `CPosition` hasn't moved for 5 s while more than 1.0 from their slot. Visually: customers frozen at the entrance |
| 2 | Leaving customers can't reach `(-30, frontDoor.z)` or never leave the 20×20 despawn box, so **the day never ends** (`AdvanceTime` waits for zero groups) | Clock past 100 % with groups present. Log `CGroupLeaving` groups older than 30 s with position |
| 3 | `MoveCustomersToAssignedLocation` (Burst) reads `CTablePlace[0]` on an empty buffer if seating races a table update; Burst may not bounds-check | Customers walk to (0,0,0) or garbage, or a crash. C5 must check `Length >= 1` and `!Has<SPerformTableUpdate>()`; log the buffer length when seating |
| 4 | Start-day `TableSize` warning (`SLargestTableSize` 0 when C1 didn't run, or `SAnalysis` not overridden) blocks the day | Ready-up won't start the day; log `SLargestTableSize` and `SAnalysis` on the first night frame |
| 5 | Window unseat for a transfer misses a component, so the customer freezes, sits, or vanilla throws | Exception in `Player.log` from a `GroupHandle*` system; log the component list on unseat |
| 6 | Menu filter: wrong dish, empty order (dish not unlocked, so no `CMenuItem` with that `SourceDish`), or a side/extra from another truck | `[FTF] Window customer ... had nothing to order`; order log shows a foreign `SourceMenuItem` |
| 7 | Window bar never drains or drains at the wrong speed (patience written to `Patience` instead of `BasePatience`; player factor; table modifiers) | Window bar stuck full or too fast; log `CPatience.Reason/RemainingTime` and `CCustomerSettings.Patience.WaitForFood` at seating |
| 8 | Customer sits in mid-air or faces the wrong way at the window (C9 ordering vs. `MembersUpdateState`, seat rotation) | Visual only |
| 9 | Players or ring geometry block W (customer can't get within 1.0) | Same as #1 watchdog |
| 10 | Clients without the extended navmesh show jittering customers (warp every 0.5) | Visual on clients only; compare host and client |
| 11 | A stray vanilla group (schedule rebuilt mid-day before C2 runs, or another mod spawning) gets seated by `OpenTables` at a hatch | `[FTF] Untagged customer group` from C4; a group at a hatch without `CFtfCustomer` |
| 12 | Food left on the hatch between customers is matched by the next order (intended), or a wrong dish sits there forever (the hatch is not blocked, because seating bypasses readiness) | Visual; consider letting players pick it back up |
| 13 | Losses counted at match end (`CustomersLeaveOnGameOver`) | Reputation changes after "Match over"; C8 guard |
| 14 | Hatch interaction priority: players might hit the hatch's `GroupPromptForOrder` or another interaction | Harmless; watch for unexpected prompts |

---

## Corrections to RESEARCH.md (sections 2 to 6)

- **§4.3 is wrong.** `BringNextCustomerAfterDuration` doesn't spawn customers; it is the booking-desk time skip plus a money grant. `CreateCustomerGroup` (DaySystem, `CustomerCreationGroup`) spawns.
- **§4.2.** `GetGroupSize` adds the `KitchenParameters` bounds only when `RelativeGroupSize`, and its upper bound is inclusive (`Random.Range(min, max + 1)`). `AutoGrowGroupSizes` grows sizes only under status `AutumnGroupSizesGroup`, every 3rd day.
- **§4.6 / §6.** Queue expiry costs a life but **removes nobody**; the shared bar just resets. `CGroupServedEvent` fires on every leave, failures included, so it can't mean "served".
- **§4 "Serving through the window".** A one-seat table works only with the seat in the **same room** and a chair entity (`CreateChairs` and `FindTablePlaces` room checks). A vanilla `FeatureType.Hatch` exists and gives player reachability across rooms, but table code ignores it.
- **§5.** `AddDirtItems` is a `PostResolveSatisfactionSystem`; dirt lands in the table's part[0] storage via `SpawnTableDirt`. `AssignMenuRequests` only records `DirtItem` in the order.
- **§1b / "navmesh box".** Confirmed: `LayoutView` floor collider centre (-10,0,0), size 40×20, built once on init. Also relevant: the leave target `(-30, frontDoor.z)` and the despawn box `(0, 20×10×20)`.

## Suggested follow-ups for the project docs

- Add to `plateup/docs/MOD_ROADMAP.md` "Lessons that cost time": vanilla tables only seat customers in the table's own room. `CGroupServedEvent` is not a success signal. The day never ends while a leaving customer is stuck inside the 20×20 despawn box.
- Milestone B: write the layout contract from Part 2 into the B plan (Hatch feature at H|W, W reachable on the navmesh, no baked confinement colliders, front door present, lot inside the navmesh box or an explicit navmesh extension).
