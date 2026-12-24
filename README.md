# Bellheart Arena 1.2.4e

[Releases](https://github.com/HsJohnY/BellheartArena/releases) · [Report an issue](https://github.com/HsJohnY/BellheartArena/issues)

Revisit a fight from the Bellhart bench in *Hollow Knight: Silksong*. Practice with your current crest, try different bindings, or earn a gilded mark by winning with all four at once.

**The mod interface is translated into English.** Once unlocked, the list shows all 54 encounters, including rematches, duos, sparring partners and seven encounters from the Sea of Sorrow update. Expect late-game spoilers.

![The arena showing a gilded four-binding victory against Moss Mother](docs/images/arena.png)

## Install

Tested on Windows with the Steam build **1.1.33339** and **BepInEx 5.4.23.2 x64**. Other builds and platforms are untested. Back up your saves and any existing arena records first.

1. Close the game. If needed, extract [BepInEx_win_x64_5.4.23.2.zip](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.2) next to the game executable, run the game once, then exit.
2. Open `BellheartArena-1.2.4.zip` and merge its `BepInEx` folder into the game directory.
3. Check that the plugin is at `BepInEx/plugins/BellheartArena/BellheartArena.dll`. Keep a single copy of the DLL.

To update or uninstall, exit the game and replace or remove that DLL. The unlock and arena records will remain.

## Start a rematch

1. After restoring Bellhart, visit the Wishwall to the left of the bench. Choose the bell icon labelled **Pact of Echoes** and donate **one Rosary**. This saves the payment and unlocks the arena once per save, across all crests.
2. Stand by the bench or sit down and press **F8** or **L3 + R3**. Close inventory and pause screens first. If you just sat down, the menu opens once the bench finishes saving.
3. Select an opponent. Leave all four bindings off for a normal attempt or toggle any combination. Choose **Start Trial** to begin.
4. After victory or defeat, the game fades back to the bench and reopens the same selection. Press **Enter** to retry. **F8** during a fight ends the attempt early. In the menu, press **Esc** to return to town.

| Action | Keyboard and mouse | Controller (Xbox layout) |
| --- | --- | --- |
| Open the menu or end an attempt | F8 | L3 + R3 |
| Choose a fight | Up / Down or click | D-pad or left stick up / down |
| Turn the page | Left / Right or scroll | D-pad or left stick left / right |
| Toggle bindings | 1 / 2 / 3 / 4 or click | LB / LT / RT / RB |
| Clear bindings | 0 | Y |
| Start | Enter | A |
| Toggle the in-fight panel | H | X |
| Close the menu | Esc or F8 | B |

## Bindings and marks

| Key | Binding | Effect during the trial |
| --- | --- | --- |
| 1 | Health | Caps base health at five masks. |
| 2 | Tools | Disables blue and yellow tools, including extra slots. Red tools and Silk Skills stay equipped. |
| 3 | Silk | Caps Silk at nine, normally enough for one Bind. |
| 4 | Needle | Uses the starting Needle with five base damage. Crest and move multipliers still apply. |

Win without bindings to light the central bell. A win with bindings lights the corresponding symbols. You can collect the four symbols over multiple runs. Only a victory with all four active in one fight gilds the mark.

The arena skips the opening enemy waves in supported fights. Mid-fight summons and phase changes remain. Some fights still require approaching the boss, striking a gong or interacting with an altar. See the [encounter list and validation notes](VALIDATION.md) for specific starting conditions and test coverage.

## Saves and compatibility

The mod uses temporary player and scene data during a trial. It blocks normal saving, achievements and permanent death during the attempt and restores your previous state on return. Loot and story changes stay in the trial. Other mods can still modify gameplay or save files.

Arena progress is stored in `BepInEx/config/BellheartArena.progress.json` by save slot, crest and encounter. Reusing a slot can show the previous character's marks. Moving this file resets arena records for **all** slots. Close the game before managing it.

The panel in the top-right corner during a fight shows HP, Silk, bindings and hits. To turn it on or off for all saves, choose **Fight Panel** in the arena menu or press **H** / **X**. The choice is saved as `ShowFightPanel` in `BepInEx/config/local.silksong.bellheartarena.cfg`.

## Building and credits

Use Windows PowerShell 5.1 or PowerShell 7 (PowerShell 7 is needed only for the test scripts in `tests/`) and the .NET SDK (tested with 9.0.101) on Windows with the game and BepInEx 5 installed. Run `.\build.ps1` (or `.\build.ps1 -Install` / `.\build.ps1 -Package`) from the source directory. The script reads the Steam install location from the registry. Pass `-Game 'path to the game folder'` to override it.

HsJohnY designed and playtested the mod. OpenAI Codex generated most of the implementation, the UI drawing code and the text from that direction. The preview is an in-game screenshot.

The mod code, documentation and original UI ornaments are available under the [MIT License](LICENSE). This is an unofficial fan project. The game and game content visible in screenshots belong to their respective owners. The archive includes no game files, mod loader or player saves.

## Credits

- **[HsJohnY](https://github.com/HsJohnY)** — Creator of the original [BellheartArena](https://github.com/HsJohnY/BellheartArena) mod (gameplay design, playtesting, and direction).
- **bruh777x** — English translation fork (translated UI, boss roster, Wishwall text, build/test scripts, documentation, and English font/layout adjustments).
