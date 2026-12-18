# Building Stadium Duo 0.1.0

Build on Windows with PowerShell, .NET Framework 4.8 and the Roslyn compiler. The release was compiled with the `net472` compiler in [Microsoft.Net.Compilers.Toolset 4.14.0](https://www.nuget.org/packages/Microsoft.Net.Compilers.Toolset/4.14.0). Use your own Steam installation of Fire Up the Stadium 1.0.5. No Unity project or game DLL is included here.

## Dependencies

- [BepInEx 5.4.23.6 for Windows x64](https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip). Keep the original ZIP. Its SHA-256 is `6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755`.
- [UnityDoorstop 4.6.0 source archive](https://api.github.com/repos/NeighTools/UnityDoorstop/zipball/v4.6.0). This is distributed with the loader and is not compiled during the build.
- The game's Managed folder provides Unity, Steamworks.NET and Newtonsoft.Json at compile time. `FireUpTheStadium.dll` must have SHA-256 `13A023734305B7F02F0F26F31B6589D513424D4179FD49290A4A2CE3241183CE`. The loader is pinned to this build because the plug-in relies on game-specific methods, save sections and private members.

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

- `SteamLink.cs` uses the game’s existing Steam initialization, a friends-only Steam lobby with two slots and Steam Networking Messages. The lobby owner is the host. A version marker and seat layout hash are checked during connection.
- `Wire.cs` and `Duo.cs` frame reliable messages in sequence and stream a compressed world snapshot in chunks. Movement uses a separate sequence of disposable updates. The visitor loads the host’s save sections in memory, with saving suppressed. Leaving reloads the personal game.
- `Progress.cs`, `Hooks.cs` and `Transfers.cs` handle purchases, fuel and shared state. The host checks expected level and price using the game's own shop logic. The guest never writes a Steam achievement for the host’s save.
- `Seats.cs` sends strokes and authoritative progress changes. A rolling sweep repairs drift. Once a partial seat settles, the host can send its paint mask.
- `Structures.cs` tracks layout revisions by group. The guest proposes a placement or removal and the host checks the group version and available balance. Conflicts return the host layout. The clients trust each other for tool strokes, placement data and construction cost. Do not treat this as an anti-cheat system.
- `Overlay.cs` and `Teammate.cs` draw the bilingual menu, connection state and a partner made from Unity primitives.

The project uses the [Steam lobby workflow](https://partner.steamgames.com/doc/features/multiplayer/matchmaking) and [Steam Networking Messages](https://partner.steamgames.com/doc/api/ISteamNetworkingMessages). It does not change the game's App ID or replace Steam's libraries.
