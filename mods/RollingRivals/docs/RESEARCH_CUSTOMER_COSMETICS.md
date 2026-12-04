# Research: cosmetics on customers (2026-12-03)

Question: can customers wear hats or accessories, so RR can mark special customers (persuaded, thieves, variant orderers, per-truck identity) by something other than colour?

**Short answer: yes, and vanilla already does it.** Every customer entity carries the same `CPlayerCosmetics` component that chefs do, and vanilla's own `PlayerCosmeticSubview` view system draws it and syncs it to clients. Setting `CPlayerCosmetics.Cosmetics` on a customer on the host gives that customer a vanilla hat on every machine, with no custom networking.

Abbreviations as in GAME_INTERNALS.md: KC = Kitchen.Common, KM = KitchenMode, RM = Kitchen.RestaurantMode, GD = Kitchen.GameData.

## What vanilla does

- **RM `CreateCustomerGroup.NewCustomer`** creates every customer with `typeof(CPlayerCosmetics)` (with `CCustomer`, `CCustomerState`, `CBelongsToGroup`, `CPosition`, `CRequiresView`, `CCustomerType`). Then:
  1. if `CustomerType.Cosmetics` (GD, `List<PlayerCosmetic>`) is not empty, it sets `CPlayerCosmetics { Cosmetics = new DataObjectList(type.Cosmetics.Random().ID) }`;
  2. otherwise it picks a random `PlayerCosmetic` with `CosmeticType == Hat` whose `CustomerSettings` (GD `PlayerCosmetic.CustomerSettings`, `List<RestaurantSetting>`) contains the current `CSetting.RestaurantSetting`. That is how seasonal/themed settings put hats on customers.
- **KC `PlayerCosmeticSubview : UpdatableObjectView<PlayerCosmeticSubview.ViewData>`**. Its `UpdateView` (`IncrementalViewSystemBase<ViewData>`) queries `CPlayerCosmetics` + `CLinkedView`, with no player filter, so customers are included. `ViewData` is a vanilla MessagePack `ISpecificViewData` with one field, `[Key(0)] DataObjectList Cosmetics`, so it reaches clients and late joiners (via `Rebroadcast`) like any vanilla view data. This side-steps the "modded view data does not serialise" problem CustomerTint had to work around.
- **Attachment**: `PlayerCosmeticSubview` has serialised `AttachmentPoints` (`List<{ CosmeticType Type; Transform Transform; }>`), `BoneSource` (the body `SkinnedMeshRenderer`), `HideHeadBones`. `AddAttachment` instantiates `PlayerCosmetic.Visual` under the matching attachment point; an outfit's `PlayerOutfitComponent.SetupBones(BoneSource)` rebinds it to the skeleton. `CleanAttachments` destroys any attached cosmetic no longer in the list, so changing or clearing the list mid-visit works. `SetHatVisibility` honours `BlockHats`, `HeadSize`, `HideBody`.
- `CosmeticType` is only `Null, Hat, Outfit`. `DataObjectList` is a fixed list (up to 127 ids), so a hat **and** an outfit can be worn together.
- The customer prefab (`MorphmanPlus`) already contains outfit renderers `Apron`, `Chef`(+`Hat`), `Handyman`, `Waiter`, `Cone`, `Hot Dog` (seen in game, GAME_INTERNALS "Customer tint"), consistent with the cosmetic subview being on it. **To verify in game**: that `Customer(Clone)` has a `PlayerCosmeticSubview` with a `Hat` attachment point (and whether it has an `Outfit` one). The `CreateCustomerGroup` code path strongly implies the hat point exists; outfits on customers are unproven.
- `CustomerView` itself has one built-in accessory: `LeftoversBag` (a child GameObject toggled by `ViewData.HasLeftoversBag`). Not reusable for new markers (fixed field, fixed meaning).
- No other customer accessory/face/expression system exists: no expression or mood field anywhere (see "Customer tint"); Halloween/Twitch markers are drawn by `CustomerNameSubview` (name tag), not on the body. Cats (`ViewType.CustomerCat`) are a different prefab; assume no hat point.

## Approaches, ranked

### 1. Set `CPlayerCosmetics` on the host (recommended)
Host system: for each customer entity to mark (members of the RR group, `CGroupMember` buffer), write `CPlayerCosmetics { Cosmetics = new DataObjectList(hatId) }` (or `Add` a second id for an outfit). Vanilla's `PlayerCosmeticSubview.UpdateView` sends it on change; clients attach the hat.
- **Sync**: free, vanilla. Late join: vanilla `Rebroadcast`. No Harmony.
- **Which hats**: any `PlayerCosmetic` in `GameData.Main.Get<PlayerCosmetic>()` with `CosmeticType == Hat` (filter `DisableInGame`, and `RequiresDLC` if the host and clients may differ; the id must exist on every machine, which is true for vanilla base content). Pick by **name at runtime** (log the list once: `ID`, `name`, `CosmeticType`) and store a small RR table, e.g. persuaded = one hat, thief = another, variant orderer = a third. Per-truck identity via hats is possible but only if there are enough visually distinct hats; colour is already doing that job, so reserve hats for **roles**.
- **Interaction with vanilla**: the setting's or customer type's random hat is overwritten; RR should save nothing, just accept that a marked customer loses its seasonal hat. Clearing the mark = restore original list (store the original in an RR component, e.g. `CRrOriginalCosmetics`, or just `DataObjectList.Empty`).
- **Gameplay side effects**: `DetermineShoeBonus` reads `CPlayerCosmetics` but only for `CPlayer` entities; nothing else reads it for customers. Hats do not touch `ViewData` of `CustomerView`, so no movement side effects.
- **Effort**: small. One host system (~60 lines), a hat-id lookup, a test hook (count customer views whose `PlayerCosmeticSubview` has the expected attached cosmetic) and a scenario. Half a day including scenario.
- **Risks**: hat ids/names change between game updates (resolve by name with a logged fallback); some hats may clip with the customer head or be too subtle at camera distance (pick in a play-test); `BlockHats`/`HideBody` outfits could hide the body tint — only use hats, or check those flags; if the customer prefab lacks the attachment point for a type, `AddAttachment` silently does nothing (test hook catches it).

### 2. Custom cosmetic via KitchenLib `CustomPlayerCosmetic`
KitchenLib (already a dependency of AdvancedRestaurantMechanics, not of RR) can register custom `PlayerCosmetic`s with a custom `Visual` prefab (e.g. a coloured cone, a "!" marker, a mask built from primitives). It then flows through approach 1 unchanged.
- **Sync**: same as 1, but every client must have the mod (true for RR anyway) so the id resolves; KitchenLib registers deterministic ids.
- **Effort**: medium (adds a KitchenLib dependency to RR, prefab built in code, must keep it out of the chef outfit selector: a cosmetic registered in GameData may appear in the player wardrobe unless hidden via `DisableInGame`/unlock data — verify).
- Worth it only if no vanilla hat reads clearly enough.

### 3. Client-side GameObject on the `CustomerView` (CustomerTint pattern)
Spawn a primitive or a cloned vanilla mesh under the customer's head bone from a Harmony postfix, driven by a code that already reaches clients. RR already has the transport: `CustomerNameSubview.ViewData.CustomOrder` codes (`CustomerTintCode`, `SendCustomerTint`) — extra role bits could be packed into that code, and the postfix would `Instantiate` a marker under the head transform (find by bone name under `MorphmanPlus`).
- **Sync**: existing RR trick; packs more meaning into an already-overloaded field; must coexist with Twitch `CManualOrder` precedence rules.
- **Effort**: medium. Bone lookup, lifetime (dies with the view), and the code-space change.
- Only preferable for markers that are not hats (floating icons, auras) or that must change often without going through ECS.

### 4. Repurpose `LeftoversBag` / `Scale` / `Speed`
Rejected: fixed vanilla meanings and visible side effects (same reasoning as CustomerTint).

## Recommendation

Use approach 1. Concretely:
- `CRrCustomerMark : IComponentData, IModComponent { int Role; }` on the RR group (host), set by whatever makes a customer persuaded / a thief / a variant orderer.
- Host system `ApplyCustomerMarks` (match only, config `customerMarks`): for groups whose mark changed, for each `CGroupMember`, `SetComponentData(member, new CPlayerCosmetics { Cosmetics = new DataObjectList(RrMarkHats.For(role)) })`; role 0 restores `DataObjectList.Empty` (or the stored original).
- `RrMarkHats`: resolves role -> `PlayerCosmetic.ID` from `GameData.Main.Get<PlayerCosmetic>()` by name once per session, logs the full hat list the first time (helps choose), warns and skips on a missing name.
- Test hook: per marked customer, find its view (`EntityViewManager` / `CLinkedView`), get `GetSubView<PlayerCosmeticSubview>()`, check its private `AttachedCosmetics` (reflection) contains the expected id; scenario `rr-customer-marks`.
- Keep the tint for per-truck identity; hats for roles. Persuaded customers that transfer keep their hat automatically (it is on the customer entity).

## Open questions to check in game (first scenario)
1. `Customer(Clone)` has `PlayerCosmeticSubview` with a `Hat` attachment point; does it also have `Outfit`?
2. The list of hat cosmetics (`ID`, name, `DisableInGame`, `RequiresDLC`) and which read clearly at gameplay zoom.
3. Hats render with the body tint unaffected (hat renderers are separate; `CustomerTint` only touches renderers named `Body`, but a hat prefab with a child named `Body` would be tinted — the existing "more than one Body" warning would flag it).

Worth adding to GAME_INTERNALS.md once verified: "customers carry `CPlayerCosmetics`; `PlayerCosmeticSubview` syncs it".
