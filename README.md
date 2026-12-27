# PaoPaoLocalCoop

Unofficial mod for **PAO PAO**: local co-op on one PC with two controllers: two game windows side by side, or one screen per player when two screens are connected.

It is a single [BepInEx 6](https://builds.bepinex.dev/projects/bepinex_be) (IL2CPP) plugin, `CoopLocal.dll`. The package also contains an unmodified BepInEx, so that players have nothing else to install. There is no launcher or other `.exe`.

| Folder | Role |
|---|---|
| `CoopLocal/` | The plugin: "Local co-op" menu entry, two game windows, controller relay, input assignment, window layout |
| `SigTool/` | Dev helper that lists type and method signatures from game assemblies (not shipped) |
| `Package/` | Packaging script (`build.ps1`), BepInEx config and end-user docs |
| `Tools/` | Dev scripts (not shipped) |

`CoopLocal/_legacy/` holds old exploration code. It is not compiled.

Player documentation: [`Package/docs/README.txt`](Package/docs/README.txt).

The in-game texts are shown in French or English, depending on the game language.

## Build

Requirements: .NET 8 SDK, PAO PAO from Steam with BepInEx 6 IL2CPP installed and started once, so that `BepInEx/interop/*.dll` exists.

1. `dotnet build CoopLocal -c Release -p:GamePath="<PAO PAO folder>"` -> `CoopLocal/bin/Release/net6.0/CoopLocal.dll`
   (`GamePath` can be left out if the game is in Steam's default folder)
2. Put an unmodified BepInEx 6 IL2CPP win-x64 release in `Package/bepinex_base/`, with the extracted Unity base libraries in `BepInEx/unity-libs/`.
3. `Package/build.ps1` produces the zip in `Package/output/` and prints its SHA-256.

## How it works

1. On a normal launch, the plugin only adds "Local co-op" (Play / Options) to the main menu. Solo and online co-op are not affected.
2. Play restarts the game's own executable as window 1, and window 1 starts window 2 (`Launcher.cs`).
3. Window 1 also starts the game's executable with `-batchmode -nographics --coop-relay` (`Relay.cs`). Windows only gives controller input to the window in front, so this windowless process reads the controllers with XInput and shares their state with both windows through shared memory. It also decides which controller belongs to which player (`ControllerSlots.cs`) and follows it if Steam Input moves it to another XInput slot while playing (`SteamPads.cs`). It stops when they are closed.
4. The host uses the player's own platform account, like in solo, so it loads the solo character (`Session.cs`). Player 2 always has the id `0002`. Worlds hosted with 0.3.2 or older stored the host under the test id `0000`: `HostCharacter.cs` exchanges the two ids once, after a backup.

## What the mod changes

- Files: BepInEx, the plugin and its settings file are added to the game folder; game logs go to `%LOCALAPPDATA%\PaoPaoLocalCoop\logs`. No game file is modified. A world hosted with 0.3.2 or older is updated once, after a copy to `%LOCALAPPDATA%\PaoPaoLocalCoop\backups`. See the player readme to uninstall.
- Windows: places its two game windows, and gives a higher process priority to the one that is not in the foreground. If the player turns on the option, the taskbar is hidden while the game is in front (`Taskbar.cs`). The registry is not touched.
- Processes: it only starts `PaoPao.exe`, the game itself.
- Network: the mod contains no network code of its own and downloads nothing. BepInEx does not download anything either: `UnityBaseLibrariesSource` is empty in `Package/config/BepInEx.cfg` and the Unity base libraries are shipped extracted. The two windows connect to each other through the game's own multiplayer stack on the same PC.

## Third-party

BepInEx (LGPL-2.1) and others: see [`Package/docs/LICENSES.txt`](Package/docs/LICENSES.txt).
