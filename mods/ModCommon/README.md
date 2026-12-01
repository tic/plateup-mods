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
- [src/ModInfo.cs](src/ModInfo.cs): `ModInfo.Version(assembly)` (plain `X.Y.Z`, passed to `BaseMod`) and `ModInfo.BuildVersion(assembly)` (full informational version, e.g. `0.1.0+dev.abc1234`, logged at load). Stamped by [../Directory.Build.targets](../Directory.Build.targets) from each mod's `mod.json`. Depends on nothing but `System.Reflection`, so DevTools and MechChef compile just this file.
- [src/Coverage.cs](src/Coverage.cs): `Coverage` (the appliance an add-on covers: the tile it faces, its own tile, or its neighbours clockwise from up, not through walls) and `ModUtil` (placed-appliance check, prefab cloning, plain box models, material lookup).

- [hud/PatienceHud.cs](hud/PatienceHud.cs): the patience summary panel (left of the screen, lowest queue / seating / ordering / food patience over all groups). **Not under `src/`**: it needs Kitchen view types plus `UnityEngine.IMGUIModule` and `UnityEngine.TextRenderingModule`, so only Chef View and XL Restaurants compile it, with an extra `<Compile Include="../ModCommon/hud/PatienceHud.cs" LinkBase="ModCommon" />`.
  - Data comes from the `CustomerIndicatorView`s every client already has (host-sent vanilla view data), so it needs no networking and works on non-host clients. Hidden indicators are skipped and obfuscated patience shows "? ? ?", so it never shows more than vanilla.
  - Kinds from `KitchenData.PatienceReason`: Queue (`Queue`, `QueueInDarkness`, `QueueInRain`, `QueueInSnow`), Seating, Ordering (`Service`), Food (`WaitForFood`, `GetFoodDelivered`). `Thinking` and `Eating` are timers, not patience, and are left out.
  - Dedupe: each mod calls `PatienceHud.Show(priority)` every frame it wants the panel. Each assembly has its own copy, so the claim (frame, priority, owner assembly) lives in `AppDomain` data slots (`tic.PatienceHud.Claim`); only the highest-priority claim of the frame draws. First person (2) outranks the follow camera (1).
  - Drawn with vanilla's UI pieces from `hud/NativeHud.cs` (below), so a mod that compiles `PatienceHud.cs` must compile `NativeHud.cs` too. IMGUI only as a fallback. `Report()` includes `Look` (`native`, `fallback` or `none`).
- [hud/NativeHud.cs](hud/NativeHud.cs): HUD in the game's own look, plus the screen layout and flags that several mods share. Compiled by Chef View, XL Restaurants and Advanced Restaurant Mechanics (`<Compile Include="../ModCommon/hud/NativeHud.cs" LinkBase="ModCommon" />`). It needs references to `ShapesRuntime`, `Unity.TextMeshPro` and `UnityEngine.UI`, and no Harmony.
  - `NativeUi`, `NativeRoot` and the handles `UiText`, `UiPanel`, `UiRect`, `UiBar`, `UiArrow`, `UiImage` build HUD pieces from vanilla's UI prefabs (`PanelElement`, `TextElement`, the Shapes rectangle in `ConsentElement`, the Shapes line in `MoneyDisplayRow`) under vanilla's UI container. This is Rolling Rivals' `Hud/Style` approach, made reusable. `NativeRoot` handles the life cycle: build on first use, IMGUI fallback when the kit is incomplete, retry every 5 s after a failure, rebuild after a scene change. No MonoBehaviours, so copies in several mods don't clash.
  - `HudLayout` is the shared screen layout in UI units, laid out so the pieces never overlap at any aspect ratio:
    - top band (y 3.95 to 2.75): Chef View's ticket rail or ARM's Order Display row;
    - left column (from y 2.6 down): the patience summary;
    - arrow box: the edge arrows.
  - `HudFlags` holds process-wide flags in AppDomain slots, read the same way as the patience claim. `FirstPersonRail` is raised by Chef View every frame its ticket rail is up, and ARM's row stands down while it is. `PatienceSummaryShown` tells Chef View's arrows to keep clear of the left column.

## Settings: `settings.json`

Every KitchenLib preference a mod has is declared in `mods/<Mod>/settings.json`: label, type, default, limits and visibility. Format and the reasoning: [../../docs/MOD_MANAGER_PROPOSAL.md](../../docs/MOD_MANAGER_PROPOSAL.md) section 2; the JSON Schema is [../../docs/schemas/settings.schema.json](../../docs/schemas/settings.schema.json). The mod DLL carries the file as the manifest resource `ModSettings.json`, so the mod manager can read it from the DLL.

Beyond the proposal, a group may set `menuInfo` (the info line under the page title) and `menuCompact` (one spacer after the info line instead of one before each item). A page that holds a run-locked features group shows what the current run has locked in instead of `menuInfo`.

### Adding a setting or a feature toggle

1. Add it to `settings.json`. Keep existing `prefsId`s and keys exactly (saved values are stored under them). A feature needs the next free `bit`: bits are stored in saved runs (the run lock), so **never renumber or reuse one**.
2. Read it through a handle, looked up once by `"group.key"`:

   ```csharp
   public static class CVSettings
   {
       public static readonly ModSettings All = ModSettings.Load(typeof(Mod).Assembly, "CV"); // "CV" prefixes log lines
       private static readonly ChoiceSetting FovChoice = All.Choice("camera.fov");
       public static float Fov => FovValues[FovChoice.Value];   // the C# side maps choice values to meanings
   }
   ```

   `.Value` clamps to the declared limits (a choice that is not one of the declared values reads as the default). `Set(value)` clamps and saves. A missing key or the wrong type logs `[CV] settings: ...` as an error and throws when the class initialises.
3. In `OnPostActivate`, call `All.RegisterMenus<TLock>()` (or `All.RegisterMenus()` for a mod with no run lock). It creates one page in the main menu and the pause menu per `menuPage` from the `menu` settings, in declaration order. Nothing else is needed for a toggle or a selector. Pages are limited to six per mod. `menuPage: null` means the mod builds that page by hand (RR's match settings); it should still read and write through the handles.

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
- Mod source outside `mods/ModCommon/` may not contain `new PreferenceManager(`, `RegisterPreference(` or `new Preference{Bool,Int,Float,String}(`. DevTools and MechChef (no `settings.json`) get this check too.

## Behaviour notes

- The lock only exists on the host (clients don't run the simulation). On a client, the pause-menu page shows only the client's own preferences, not what is locked in.
- With no lock (HQ, menus), `IsOn` returns false.
- Features hold at most 32 per mod (one bit each).
- Handles read the live KitchenLib preference object, so a change made through KitchenLib's preference file or by MechChef's reflection-based `Prefs` is picked up on the next read.
