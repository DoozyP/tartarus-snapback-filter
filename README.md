# Tartarus Snapback Filter

**A Windows app for the Razer Tartarus V2 Pro in League of Legends.** If your champion turns around when you release the thumbstick, this app filters the brief bounce across center while keeping 360° analog movement.

[Download the Windows x64 preview](https://github.com/DoozyP/tartarus-snapback-filter/releases/tag/v0.2.0-preview.1) · [Two-page setup guide](docs/setup-guide.pdf) · [Build from source](#build-from-source)

**New in v0.2.0-preview.1** — The filter can reconnect its virtual controller when a new match loads. If your champion stops responding between games, try [Match refresh](#match-refresh) before unplugging the keypad. This change has passed simulations and still needs in-game confirmation.

![After a full-left release the physical stick briefly hits 87% right while the filtered stick settles at center.](docs/release-trace.png)

On the original test keypad, the stick was steady at rest but bounced far enough to defeat a normal dead zone. In a 50-second Windows capture the Player 1 prototype passed the intended movement and suppressed **15 of 15 detected rebounds**. The player also reported working movement in Practice Tool. That's one device and one setup. The public package uses the same filter with a NuGet-supplied ViGEm client and has not had a separate in-game test.

## Before you start

- Use Windows x64 with the [Microsoft .NET 8 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) and one Tartarus **V2 Pro** (USB `1532:02EB`). The original V2 and Tartarus Pro are different devices.
- In Synapse, select **True Analog → Left Stick**. The test setup used **Rotated**. Choose the [orientation](https://www.razer.com/blog/new-razer-tartarus-v2-pro-thumbstick-options-guided-by-your-feedback) that fits your hand.
- The graph can preview the filter without changing the controller setup. To send the output to League, you need [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases/tag/v1.22.0) for a virtual Xbox pad and [HidHide](https://github.com/nefarius/HidHide/releases/tag/v1.5.230.0) for per-app device visibility. **ViGEmBus is retired.** Review the upstream releases before installing drivers. The app installs neither driver. Follow any restart prompts.
- The app expects League at `C:\Riot Games\League of Legends\Game\League of Legends.exe`. For another location, edit `Route.Game` in [Route.cs](src/Route.cs) and rebuild.
- Close the HidHide Configuration Client. This version expects an unused HidHide configuration and refuses to replace other rules. Keep any existing profiles intact.

## Start a session

1. Close any older version between matches. Extract the release ZIP, open **Tartarus Filter - Player 1.exe** and click **Start for League** before entering a game.
2. If you see **Free up player 1**, unplug the Tartarus and temporarily disconnect other controllers. Once you see **Player 1 reserved**, plug the Tartarus back into the same port.
3. Wait for **Active for League**. Keep the app open or minimized.
4. Enable **Directional Movement** in League and try **Practice Tool** first. Push left, release, then repeat to the right. Check that your champion stops and that intentional changes of direction still work.
5. Leave the filter active between matches. After the last game, click **Stop for League** or close the app normally. This removes its temporary HidHide rule and disconnects the virtual pad.

### Match refresh

Start the filter before the first match. The initial Player 1 setup may still require one cable reconnect. With **Refresh Player 1 once when a new match loads** checked, the filter watches for a new League game process ID. About ten seconds later, it briefly reconnects its own virtual Xbox controller. Physical USB devices and HidHide rules stay in place. The refresh waits for 250 ms of idle controls and skips if they remain busy for six seconds. Uncheck the box for manual use only.

Look for **Player 1 refreshed at** to confirm Windows saw the new virtual pad. If the champion still won't move, release the controls and click **Refresh pad** once after loading. Check movement and snapback in a second Practice Tool match with the filter still running. A Windows reconnect alone cannot confirm game input.

The connection order matters. In the initial test, the virtual controller connected second and the champion didn't move. The Player 1 build connects the virtual controller first. Other Windows tools may still list the physical pad first.

## If something goes wrong

| Symptom | What to check |
| --- | --- |
| No movement | Check the game path, **Directional Movement**, and **Active for League**. Release the controls and click **Refresh pad** once after loading. If needed, repeat setup between games. |
| Still turning back | Flick the stick and click **Freeze graph**. Orange shows the physical signal. Green should settle at zero. **Resume graph** restarts the display. |
| Existing HidHide rules | The app won't merge other configurations. Do not clear unrelated rules to force setup. |
| App closed unexpectedly | Reopen it, complete the same setup, then click **Stop for League**. If the rule remains, inspect the League entry in HidHide. Disabling device hiding affects all HidHide rules. [HidHide controls and recovery](https://docs.nefarius.at/projects/HidHide/CLI-Usage/) |

## How it works

[SnapFilter](src/Filter.cs) watches for a fast return toward center. Within 14 ms of reaching at least 54% travel, a fall below 22% or a negative dot product with the previous strong direction triggers suppression. The output stays centered for up to 75 ms while the stick oscillates.

- A settled stick within 4% of center for 12 ms clears suppression early.
- A sustained new direction can pass after 17 ms. A dip below 14% or a reversal of the candidate direction resets that timer.
- A push from rest passes immediately. A deliberate instant reversal may take **about 17 ms longer**, and a very short reverse tap during a rebound can be lost.

The app reads XInput and forwards the other controls through the virtual pad. HidHide's inverse mode restricts access to the physical controller for the League game executable only. Other programs may see both pads. The app does not read game memory or interact with Vanguard. This is an independent experimental utility with no endorsement or compatibility guarantee from Riot or Razer.

## Build from source

Use the .NET 8 SDK or a compatible newer SDK on Windows x64. Restore uses [Nefarius.ViGEm.Client 1.21.256](https://www.nuget.org/packages/Nefarius.ViGEm.Client/1.21.256). No DS4Windows installation is needed.

```powershell
dotnet run --project tests/Tests.csproj -c Release
dotnet publish src/TartarusFilter.csproj -c Release -o artifacts/publish
```

The tests use synthetic input and a simulated HidHide command runner. They cover 150 releases across six directions, five polling intervals and five sample offsets, plus held reversals, turns, recovery and conflicting rules. Match tests check scheduling, duplicate requests, idle time, expiry and cancellation. No drivers or keypad are required for these tests.

The ZIP contains the unsigned framework-dependent executable, the setup guide and [third-party notices](THIRD-PARTY-NOTICES.txt). Compare the ZIP's SHA-256 with the value on the release page before running it.
