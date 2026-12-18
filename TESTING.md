# Verification for 0.1.0

## What was exercised

The integration run used two Windows game processes on one machine with separate save paths and a test transport that passed the binary messages between processes. The release uses Steam Networking Messages. The test driver and test balances are absent from the shipped DLL.

| Check | Observed result |
| --- | --- |
| Join an existing stadium | Both instances loaded a layout with 20,876 seats. |
| Independent player rendering | Both instances spawned a partner and displayed the name tag. |
| Restore a seat on each side | Both databases reported both seats complete. |
| Partial coverage after resync | Both sides reported 0.4313726 and 0.2862745 on two test seats. |
| Purchase a tool | Both inventories owned the match and lighter. Different tools remained equipped. |
| Upgrade on both sides | Both trees converged. The same 400-cent request sent twice advanced one level and charged 400 cents. |
| Construction and fuel | A station, one rail and two robots appeared in both games. A guest fuel transfer of 0.1 L reached the host. |
| Reload from host | The layout, balances, three upgrade levels, tools and partial seats matched. |
| Guest leaves | Guest's original balance of 777 cents, empty upgrade tree and local saving returned. |
| Steam | A real friends-only lobby was created and closed. A Steam Networking Messages self-message was delivered and released. |
| Setup | Steam library detection, clean install, reinstall, uninstall, mismatched game build, loader conflict and preservation of another plug-in were tested on disposable installations. |

The tests called game methods directly in places. They do not prove every shop screen, input mode or late-game automation path. The Steam loopback did not involve a second user.

## Two-account checklist

1. Use distinct Steam accounts that are friends. Check game version and mod version on both PCs. Keep a separate copy of the host save.
2. Launch from Steam. Start a lobby on the host's stadium. Try joining by invitation, Steam friend list and lobby ID in separate sessions.
3. Confirm both players move independently. Work on opposite sides, then on one seat at once. Check restoration, rewards and partial coverage.
4. Buy a tool as the guest. Buy an upgrade as the host. Try buying the same level simultaneously. Confirm both level counters and the single debit.
5. Place and pick up a rail, a cart and a robot from each side. Check remaining stock and earnings. Refill a machine. Try simultaneous edits to the same group.
6. Reload the stadium from the guest menu. Check layout, doors, keys, modules and balance. Stop the host abruptly on a disposable save and verify that the guest returns to the local game.
7. Reopen the host's save, reconnect and verify persistence. Record any differences and include the game build, mod version and player role in a report.
