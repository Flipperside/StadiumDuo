# Building Stadium Duo 0.2.3

Build on Windows with PowerShell, .NET Framework 4.8 and the Roslyn compiler. The release was compiled with the `net472` compiler in [Microsoft.Net.Compilers.Toolset 4.14.0](https://www.nuget.org/packages/Microsoft.Net.Compilers.Toolset/4.14.0). Use your own Steam installation of Fire Up the Stadium 1.0.6. No Unity project or game DLL is included here.

## Dependencies

- [BepInEx 5.4.23.6 for Windows x64](https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip). Keep the original ZIP. Its SHA-256 is `6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755`.
- [UnityDoorstop 4.6.0 source archive](https://api.github.com/repos/NeighTools/UnityDoorstop/zipball/v4.6.0). This is distributed with the loader and is not compiled during the build.
- The game's Managed folder provides Unity, Steamworks.NET and Newtonsoft.Json at compile time. Mono.Cecil comes from the BepInEx core directory. Setup reads the managed assembly name and keeps the checksums for known plug-in upgrades and the bundled loader.

## Compile

In a Visual Studio Developer PowerShell, adjust these example paths and run the following in the repository root.

```powershell
$game = 'D:\SteamLibrary\steamapps\common\Fire Up the Stadium'
$loader = 'D:\deps\BepInEx_win_x64_5.4.23.6.zip'
$doorstop = 'D:\deps\UnityDoorstop-4.6.0-source.zip'
.\package.ps1 -Game $game -BepInExZip $loader -DoorstopSource $doorstop -Compiler (Get-Command csc.exe).Source
```

The installer and standalone plug-in are in `dist`. To compile only the DLL with an extracted BepInEx folder, run `.\build.ps1 -Game $game -Loader 'D:\deps\BepInEx' -Compiler (Get-Command csc.exe).Source`. The loader folder must contain `BepInEx\core`. Do not distribute any files from the game directory.

## Design

- `Compatibility.cs` reads game and plug-in metadata once during startup. It checks direct game method and field references, required private entry points and supported save sections. Required co-op patches share a Harmony owner and roll back together on installation failure. Menu integration and gas routing have separate patch owners. These checks cannot detect every behavioral change.
- The Steam lobby and handshake use the plug-in version, gas feature state and the loaded game module ID. The game version and seat layout are also checked during sync. There is no fixed list of allowed game builds.
- `DockGas.cs` runs a second search only if the native pipe query finds no source. It follows active tee and drone dock links with its own visited set, without relying on private traversal helpers or specific IL instructions.
- Parked drones are absent from `DroneBrain.All`, so the host also sends their fuel and payment status in bounded batches. Guests check dock positions before applying updates.
- `MenuEntry.cs` inserts a `MenuButtonView` just after New Game. It advances the menu’s layout cursor by one row, preserving the game’s spacing with and without Continue. The button and F6 call the same `OpenPanel` method.
- `SteamLink.cs` uses the game’s existing Steam initialization, a friends-only Steam lobby with four slots and Steam Networking Messages. The lobby owner is the host. A version marker and seat layout hash are checked during connection.
- Each guest talks only to the host. The host forwards movement and paint strokes to the other guests and sends the authoritative economy and layout to everyone. Purchase responses and build acknowledgements go to the requesting player.
- `Peers.cs` and `Wire.cs` keep a separate session nonce, queue, sequence numbers, timeouts, ping and transfer buffer for each connection. A new guest receives a compressed snapshot, followed by ordered changes while loading. Movement and machine updates use a separate unreliable sequence. `Duo.cs` loads the visitor’s copy in memory with saving suppressed. Leaving reloads the personal game.
- `Progress.cs`, `Hooks.cs` and `Transfers.cs` handle purchases, fuel and shared state. The host checks expected level and price using the game's own shop logic. The guest never writes a Steam achievement for the host’s save.
- `Seats.cs` sends strokes and authoritative progress changes. A rolling sweep repairs drift. Once a partial seat settles, the host can send its paint mask.
- `Structures.cs` tracks layout revisions by group. The guest proposes a placement or removal and the host checks the group version and available balance. Conflicts return the host layout. The clients trust each other for tool strokes, placement data and construction cost. Do not treat this as an anti-cheat system.
- The multiplayer dialog in `Overlay.cs` uses the game’s `MenuUi`, `UpgradeTreeSkin` and TextMeshPro components at runtime. The ping label ignores pointer input. `Teammate.cs` renders three independently interpolated workers using Unity primitives and the host-assigned uniform colours.

The project uses the [Steam lobby workflow](https://partner.steamgames.com/doc/features/multiplayer/matchmaking) and [Steam Networking Messages](https://partner.steamgames.com/doc/api/ISteamNetworkingMessages). It does not change the game's App ID or replace Steam's libraries.
