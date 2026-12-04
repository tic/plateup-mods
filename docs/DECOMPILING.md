# Decompiling the game

Reading vanilla's code is the quickest way to check how a system works (component fields, which system writes what, readonly struct fields). Don't install .NET tools on the host; run the decompiler in Docker, like the builds.

Recipe (used by agents during RR v0.2.1, 2026-12):

- Image: `mcr.microsoft.com/dotnet/sdk:8.0`.
- Tool: `ilspycmd` 8.2 (`dotnet tool install -g ilspycmd --version 8.2.*`), run with `DOTNET_ROLL_FORWARD=Major` so it runs on the newer runtime.
- Input: the game's managed DLLs (the folder each mod's `env/.env` points the build at as `ManagedDir`), mounted read-only. The game's own code is in the `Kitchen*.dll` assemblies there (the docs' prefixes KM, RM, KD refer to them).
- Output: a scratch folder outside the repo (e.g. `ilspycmd -p -o /out/<Assembly> /managed/<Assembly>.dll`). Don't commit decompiled code.

Mod docs refer to vanilla systems by name (e.g. RM `HandleNewDish`, KM `AssignMenuRequests`); search the output for them.
