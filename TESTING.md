# Verification for 0.2.3

Tests ran on Windows with Fire Up the Stadium 1.0.6 (Steam build 27502057).

- The release DLL loaded an isolated stadium with two connected docks. Both received gas. Changing only the game module ID in a test copy produced a new lobby key, and the same DLL loaded the saved chain successfully.
- Renaming the private resume field in another test copy left co-op disabled. The log identified the missing field. Gas still reached both docks.
- The previous 1.0.5 assembly passed the installation and startup checks. Mixing it with 1.0.6 assets crashed Unity during asset loading. A complete matching 1.0.5 installation was unavailable for gameplay testing. Keep all files on the same Steam build.
- Four local game processes used an instrumented plug-in with test transport. The host and guests synchronized seat progress, upgrades, money, a robot and a track piece. A guest rejoined. Guests returned to their individual balances after leaving.
- All four processes received gas through three docks, lost it when the feed was removed and recovered when it was reconnected. A loop without a source stayed unpowered. A branch through a tee resolved the source.
- The Russian and English menu tests found a single working Multiplayer button. F6 opened and closed the panel.
- Setup passed clean installation, upgrades from 0.1.0 through 0.2.2, removal, conflict checks, and rejection of a malformed file and an unrelated managed assembly.

Four separate Steam accounts and future game releases have not been tested.

# Verification for 0.2.2

## Drone dock gas routing

- An isolated game instance running the 0.2.1 release saved two docks with two connected pipes. Only the first dock had gas. A second process loaded the same save with the 0.2.2 release DLL. Both docks had gas, with the original two pipes still connected.
- Four isolated copies of Steam build 27486494 ran an instrumented plug-in over a local test transport. The host connected a source to one port and linked the second port to a dock with an empty drone. A guest extended the chain backwards from a third dock. The other guests, including a late joiner, saw all three docks supplied.
- The host paid for refuelling. All three guests received increasing fuel levels. After disconnection all four reported the same remaining fuel (0.1283866 L), the same balance and no gas supply.
- Closing the three docks into an unpowered loop supplied none. Reconnecting the source restored gas on all four copies. A tee branch also resolved the source through a dock.
- The installer passed clean install, reinstall, in-place upgrades from 0.1.0, 0.2.0 and 0.2.1, removal, conflict checks, shared loader preservation and rejection of an unknown game build.

The test used game methods for placement. Four independent Steam accounts over the internet and very large dock networks remain untested.

# Verification for 0.2.1

## Main menu and installer

An isolated game process used a test camera, a simulated Steam browser and Unity input events.

- In Russian, Multiplayer appeared between New Game and Customization with and without Continue. The last button cleared the version label.
- A pointer hit on Multiplayer opened the same co-op panel as F6. The panel became the controller navigation scope. Closing the panel returned to the main menu.
- Switching to English and returning from Settings rebuilt the list with a single Multiplayer button. A second pointer click reopened the panel.
- Two F6 presses on a virtual keyboard opened and closed the panel.
- Setup passed fresh installation, direct upgrades from 0.1.0 and 0.2.0, repeated installation, removal, conflict handling and preservation of another plug-in.

The network protocol is unchanged from 0.2.0. A live mixed-version Steam session and physical controller input remain untested.

# Verification for 0.2.0

## Four-process integration run

Four isolated Windows copies of Fire Up the Stadium 1.0.5 loaded BepInEx and an instrumented build of the mod. Each had a separate save directory. A local file transport carried the mod’s binary packets between game processes. The test disabled Steam, supplied identities and drove actions through game methods. The release uses Steam Networking Messages and contains no test driver.

| Check | Observed result |
| --- | --- |
| Join an existing stadium | Two guests joined a host. A third joined after the first purchases. All four loaded a layout with 20,876 seats. |
| Independent avatars | Each process built three partner models and received positions for each. |
| Simultaneous upgrade | Two guests requested the same 200-cent level. The host applied one level. The four upgrade trees matched. |
| Tool purchase | All four inventories contained the match and lighter. Different players could keep different tools selected. |
| Shared restoration | All four databases reported the same four completed test seats. |
| Guest construction | One guest placed a robot. A different guest placed a rail. All four reported one robot, one rail and a balance of 24,998,710 cents. |
| Single guest resync | After reloading from the host, all four showed the same balance, upgrades, tool ownership, seats, robot and rail. |
| One guest leaves | The three remaining processes recorded the next completed seat and 24,998,830 cents. |
| Return to local games | Guest saving was suppressed while visiting. Each guest returned to the original balance of 779, 780 or 781 cents, with local saving enabled, no upgrades and no shared construction. |
| UI | Rendered the F6 browser, four-person party and ping label in the game using a test camera and simulated lobby data. Verified the game’s font, button hit test and panel close action. |
| Installer | Steam folder detection, fresh installation, direct upgrade from the released 0.1.0 DLL, repeated installation, removal, unsupported build, loader conflict, unknown DLL and preservation of another plug-in passed on disposable installations. |

The runs used controlled actions and local delivery. They do not measure Steam latency or packet loss. A four-account internet session, all input modes and late-game automation remain unverified.

## Steam checklist

1. Use four distinct accounts and matching mod versions. Add each guest as a Steam friend of the host. Back up the host save.
2. Launch from Steam. Join the host via invitation, the F6 list and a copied lobby ID. Join the fourth player after a purchase. Verify Steam blocks a fifth member.
3. Check all player colours and independent movement. Compare the host HUD to the largest guest ping in F6. Confirm the label disappears when the last guest leaves.
4. Work on opposite sides, then on one seat at once. Check rewards and partial coverage. Buy the same upgrade simultaneously and verify one debit.
5. Place and pick up rails, carts and robots from each client. Compare stock, fuel and earnings. Try concurrent edits to the same group.
6. Resync one guest. Disconnect another and rejoin while the others continue. Verify layout, doors, keys, modules and balance.
7. Test a host disconnect on a disposable save. Verify personal saves after leaving and shared progress when the host reopens the stadium. Include game build, mod version, player count and role in reports.
