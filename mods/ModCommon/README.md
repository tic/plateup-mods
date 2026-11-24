# ModCommon

Shared C# source compiled into each mod in the collection (see [../../docs/MOD_ROADMAP.md](../../docs/MOD_ROADMAP.md)). It is not a mod and is never installed on its own. Each mod's `.csproj` pulls it in with:

```xml
<ItemGroup>
  <Compile Include="../ModCommon/src/**/*.cs" LinkBase="ModCommon" />
</ItemGroup>
```

Each mod gets its own copy of these types inside its own assembly. Mods never reference each other, so the identical type names don't clash.

## What's here

- [src/Features.cs](src/Features.cs): `Feature`, `FeatureSet` (the feature list plus KitchenLib preferences that hold the host's choices), `IFeatureLock`, and `FeatureLocks<TLock>` for reading a mod's run lock from any `EntityManager`.
- [src/FeatureSystems.cs](src/FeatureSystems.cs): `FeatureLockSystem<TLock>` creates the run lock when a restaurant loads without one. `FeatureShopFilter<TLock>` removes disabled features' appliances from the shop.
- [src/FeatureMenu.cs](src/FeatureMenu.cs): `FeatureMenu<TLock>`, the "<Mod> Features" page under Mod Preferences in the main menu and the pause menu. In a run, it also shows what is locked in.
- [src/Coverage.cs](src/Coverage.cs): `Coverage` (the appliance an add-on covers: the tile it faces, its own tile, or its neighbours clockwise from up, not through walls) and `ModUtil` (placed-appliance check, prefab cloning, plain box models, material lookup).

## Adding feature toggles to a mod

1. Declare the mod's lock singleton: `public struct S<Mod>Features : IComponentData, IModComponent, IFeatureLock`. It has to be a distinct type in each mod, because it is saved with the run.
2. Make a static `FeatureSet` and `Add` each feature. Pass `appliances:` for features that sell appliances.
3. Derive concrete, non-generic classes: `FeatureLockSystem<TLock>, IModSystem`, `FeatureShopFilter<TLock>, IModSystem`, and `FeatureMenu<TLock>` with a `(Transform, ModuleList)` constructor.
4. In `OnPostActivate`, call `Set.LoadPreferences()` and `FeatureMenu<TLock>.Register<YourMenu>(Set)`.
5. Start each feature system's `OnUpdate` with `if (!FeatureLocks<TLock>.IsOn(EntityManager, feature)) return;`.

[../AutomationPhase2/src/AP2Features.cs](../AutomationPhase2/src/AP2Features.cs) is the reference example.

## Behaviour notes

- The lock only exists on the host (clients don't run the simulation). On a client, the pause-menu page shows only the client's own preferences, not what is locked in.
- With no lock (HQ, menus), `IsOn` returns false.
- Features hold at most 32 per mod (one bit each).
