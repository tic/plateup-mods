# plateup-mods
A collection of PlateUp mods that are cool.

## Layout

- [mods/](mods/): one folder per mod, each with its own `README.md` (what it does, how to build and install it). [mods/ModCommon/](mods/ModCommon/) is shared source compiled into each mod, not a mod. [mods/TestHarness/](mods/TestHarness/) runs scripted in-game tests.
- [mods/build-mod.sh](mods/build-mod.sh): shared build, called by each mod's `build.sh`. It builds in a .NET SDK Docker container against your local PlateUp and KitchenLib DLLs (set in each mod's `env/.env`, copied from `env/.env.template`).
- [linter/csharp.props](linter/csharp.props): shared C# build/lint settings that every mod's `.csproj` imports.
- [docs/](docs/): cross-mod planning and research (roadmap, proposals).

History before this repo existed was carried over from a monorepo where these files lived under `plateup/`.
