# ModCommon

Shared C# source compiled into each mod in the collection (see [../../docs/MOD_ROADMAP.md](../../docs/MOD_ROADMAP.md)). It is not a mod and is never installed on its own. Each mod's `.csproj` pulls it in with:

```xml
<ItemGroup>
  <Compile Include="../ModCommon/src/**/*.cs" LinkBase="ModCommon" />
</ItemGroup>
```

Each mod gets its own copy of these types inside its own assembly. Mods never reference each other, so the identical type names don't clash.

## What's here

- [src/Features.cs](src/Features.cs): `Feature`, `FeatureSet` (the feature list, each feature backed by a `BoolSetting`), `IFeatureLock`, and `FeatureLocks<TLock>` for reading a mod's run lock from any `EntityManager`.
- [src/FeatureSystems.cs](src/FeatureSystems.cs): `FeatureLockSystem<TLock>` creates the run lock when a restaurant loads without one. `FeatureShopFilter<TLock>` removes disabled features' appliances from the shop.
- [src/Settings/](src/Settings): the settings runtime. `ModSettings` (loads the mod's embedded `settings.json`, creates the KitchenLib preferences, hands out typed handles, builds the in-game pages), the handles `BoolSetting`, `ChoiceSetting`, `IntSetting`, `FloatSetting` and `StringSetting` ([SettingHandles.cs](src/Settings/SettingHandles.cs)), and the generated menu pages ([SettingsPages.cs](src/Settings/SettingsPages.cs)).
- [tools/SettingsCheck/](tools/SettingsCheck): the build-time validator for `settings.json`. A net8.0 console app, not compiled into any mod. See "Build-time checks" below.
- [src/ModInfo.cs](src/ModInfo.cs): `ModInfo.Version(assembly)` (plain `X.Y.Z`, passed to `BaseMod`) and `ModInfo.BuildVersion(assembly)` (full informational version, e.g. `0.1.0+dev.abc1234`, logged at load). Stamped by [../Directory.Build.targets](../Directory.Build.targets) from each mod's `mod.json`. Depends on nothing but `System.Reflection`, so DevTools and TestHarness compile just this file.
- [src/Coverage.cs](src/Coverage.cs): `Coverage` (the appliance an add-on covers: the tile it faces, its own tile, or its neighbours clockwise from up, not through walls) and `ModUtil` (placed-appliance check, prefab cloning, plain box models, material lookup).

## Settings: `settings.json`

Every KitchenLib preference a mod has is declared in `mods/<Mod>/settings.json`: label, type, default, limits and visibility. Format and the reasoning: [../../docs/MOD_MANAGER_PROPOSAL.md](../../docs/MOD_MANAGER_PROPOSAL.md) section 2; the JSON Schema is [../../docs/schemas/settings.schema.json](../../docs/schemas/settings.schema.json). The mod DLL carries the file as the manifest resource `ModSettings.json`, so the mod manager can read it from the DLL.

Beyond the proposal, a group may set `menuInfo` (the info line under the page title) and `menuCompact` (one spacer after the info line instead of one before each item). A page that holds a run-locked features group shows what the current run has locked in instead of `menuInfo`.

### Adding a setting or a feature toggle

1. Add it to `settings.json`. Keep existing `prefsId`s and keys exactly (saved values are stored under them). A feature needs the next free `bit`: bits are stored in saved runs (the run lock), so **never renumber or reuse one**.
2. Read it through a handle, looked up once by `"group.key"`:

   ```csharp
   public static class CEVSettings
   {
       public static readonly ModSettings All = ModSettings.Load(typeof(Mod).Assembly, "CEV"); // "CEV" prefixes log lines
       private static readonly ChoiceSetting FovChoice = All.Choice("camera.fov");
       public static float Fov => FovValues[FovChoice.Value];   // the C# side maps choice values to meanings
   }
   ```

   `.Value` clamps to the declared limits (a choice that is not one of the declared values reads as the default). `Set(value)` clamps and saves. A missing key or the wrong type logs `[CEV] settings: ...` as an error and throws when the class initialises.
3. In `OnPostActivate`, call `All.RegisterMenus<TLock>()` (or `All.RegisterMenus()` for a mod with no run lock). It creates one page in the main menu and the pause menu per `menuPage` from the `menu` settings, in declaration order. Nothing else is needed for a toggle or a selector. Pages are limited to six per mod. `menuPage: null` means the mod builds that page by hand (FTF's match settings); it should still read and write through the handles.

Never create preferences by hand: the build rejects `new PreferenceManager(`, `RegisterPreference(` and `new Preference{Bool,Int,Float,String}(` anywhere outside `mods/ModCommon/`.

### Adding feature toggles to a mod

1. Declare the mod's lock singleton: `public struct S<Mod>Features : IComponentData, IModComponent, IFeatureLock`. It has to be a distinct type in each mod, because it is saved with the run.
2. Add a group with `"kind": "features"` and `"runLocked": true` to `settings.json`, one `bool` `menu` setting per feature, each with its `bit`.
3. In a static class: `All = ModSettings.Load(...)`, `Set = All.Features`, and a `Feature` per toggle with `Set.Get("key")`. For a feature that sells appliances use `Set.Appliances("key", () => ids)`, which attaches them in C# (modded GDO IDs only exist at runtime).
4. Derive concrete, non-generic classes: `FeatureLockSystem<TLock>, IModSystem` and `FeatureShopFilter<TLock>, IModSystem`.
5. In `OnPostActivate`, call `All.RegisterMenus<TLock>()`.
6. Start each feature system's `OnUpdate` with `if (!FeatureLocks<TLock>.IsOn(EntityManager, feature)) return;`.

[../AutomationPhase2/src/AP2Features.cs](../AutomationPhase2/src/AP2Features.cs) is the reference example.

### Build-time checks

[../Directory.Build.targets](../Directory.Build.targets) checks every mod that has a `settings.json` before compiling it:

- The file is validated by [tools/SettingsCheck](tools/SettingsCheck): known types, required fields per type, `default` within the limits or among the choices, unique keys per group, unique `bit`s (0 to 31) per features group, unique `prefsId`s, a `menuPage` on every group that has `menu` settings, a `menu` int or float with at most 50 steps, and no `menu` strings. The validator is built once with `dotnet` inside the build container (into `tools/SettingsCheck/out/`, git-ignored) and rebuilt only when its source changes. Errors read `settings.json: error SETTINGS: <setting>: <what is wrong>`.
- The file is embedded as the manifest resource `ModSettings.json`.
- Mod source outside `mods/ModCommon/` may not contain `new PreferenceManager(`, `RegisterPreference(` or `new Preference{Bool,Int,Float,String}(`. DevTools and TestHarness (no `settings.json`) get this check too.

## Behaviour notes

- The lock only exists on the host (clients don't run the simulation). On a client, the pause-menu page shows only the client's own preferences, not what is locked in.
- With no lock (HQ, menus), `IsOn` returns false.
- Features hold at most 32 per mod (one bit each).
- Handles read the live KitchenLib preference object, so a change made through KitchenLib's preference file or by the TestHarness's reflection-based `Prefs` is picked up on the next read.
