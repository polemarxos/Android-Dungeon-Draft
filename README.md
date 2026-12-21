# Dungeon Draft

*Build the dungeon. Hope your hero survives it.*

An Android roguelike deckbuilder made in Unity 6, played in portrait with one hand. You don't control the hero. Each floor you drag room cards onto a small grid to build the path from the entrance to the exit, then the hero walks it on their own: fighting, looting, healing and taking detours to the rooms they love. Room combos, gear and a push-your-luck danger meter decide how far they get.

Current version: **0.8.0**. It's in the Agora game store. The full design is in [DESIGN.md](DESIGN.md), and every version's changes are in [changelog.json](changelog.json).

## What's in the game

- **Runs:** 30 floors in three acts: the Crypt, the Sewers and the Ice Caves. Each act has its own monsters, two bosses with a second phase, elite monsters, event rooms, music and footstep sounds. Reaching Act II opens the Endless Abyss.
- **Building:** drag a card onto a glowing spot to place it. Drop a card on a room you already placed to swap them, or drag a placed room back into your hand. Hold a card to see it big, and tap a placed room for its details. A ghost of the hero walks the route before you press Go.
- **Heroes:** Rogue, Barbarian, Cleric, Paladin and Wizard. Each has a passive skill and a personality that decides which rooms they detour for.
- **Gear:** about 590 items across nine slots, in five rarities, with class sets and legendaries. Salvage items for shards, and spend shards at the Blacksmith. Each upgrade raises every stat on the item by 15%.
- **Between runs:** Souls buy new heroes, Sanctum upgrades and cosmetics. There are 31 feats, a combo book and Ascension levels.
- **Daily Dungeon:** 5 hard floors that are the same for everyone, with an online leaderboard. Every phone replays and checks each score before showing it.
- **Play together:** co-op for 2–4 players on a shared board, taking turns to place rooms, with all the heroes walking as one party. There's also a 1 vs 1 **Duel**, where you build your rival's floor. Both have voice chat (push to talk or open mic), and players can rejoin after leaving the app.
- **Cloud save:** create an account (username and password) to save your progress online and play it on another phone. You get a recovery key in case you forget the password.
- **Auto update:** when a new version is out, the game offers it on the title screen, downloads it and opens Android's installer. Until you update, Play together and the Daily leaderboard stay locked. Solo play still works, and offline nothing is locked.
- **Sound:** recorded effects with several versions of each sound, stereo placement, a light dungeon echo, and music for each act. Music and Effects have their own volume sliders.

## How it works

- **Engine:** Unity 6000.0.73f1 with the built-in render pipeline. The game is in `Assets/DungeonDraft/Scripts`, and the interface uses Unity's immediate-mode GUI.
- **Simulation:** a deterministic walk and fight simulation (`Sim.cs`) produces a list of events that the game plays back. The same code runs co-op, the Duel and the Daily score checks.
- **Online:** everything online goes through the board-games MQTT broker on the Agora server (`boardgamesagk.duckdns.org`, TCP 1884), under the topic root `bg/dungeondraft/v1/`. This covers co-op rooms, open games, voice, Daily scores, accounts (`acct/<id>`) and cloud saves (`save/<id>`). The server needs no changes for this game.
- **Accounts:** handled entirely on the phone (`CloudCrypto.cs`).
  - Each account holds a random data key, locked once with the password and once with the recovery key (PBKDF2-SHA256).
  - Saves are encrypted with that key (AES-256 + HMAC-SHA256). The password never leaves the phone.
  - The broker accepts anonymous writes, so a save can't be read without the password, but it could be overwritten.
- **Updates:** `Updater.cs` reads `hub/feed.json` (the same file Agora reads). The APK is downloaded with Android's DownloadManager and handed to the package installer. The build adds the `REQUEST_INSTALL_PACKAGES` permission (`Editor/InstallPermission.cs`).

## Build and release (on GitHub, no Unity install needed)

1. **Repository secrets** (Settings → Secrets and variables → Actions):
   - `UNITY_LICENSE`, `UNITY_EMAIL`, `UNITY_PASSWORD`: the Unity Personal licence and login.
   - `ANDROID_KEYSTORE_BASE64` and `ANDROID_KEYSTORE_PASS`: the permanent signing key. Every release must use the same key, or updates won't install over the old version.
2. **Test builds:** work happens on the `rpg-gear` branch. Each push there builds a test APK and publishes it as a GitHub pre-release named `test-rpg-gear-buildN`. Agora isn't touched.
3. **Releases:** merge into `main` and push.
   - The build makes the GitHub Release `vX.Y.Z-buildN` with `DungeonDraft.apk`, and updates `hub/feed.json`. The versionCode is the build number. Installed games then offer the update.
   - Then update this game's entry in the Agora repo (`polemarxos/BoardGames-Android`, `apps.json`: versionCode, versionName, changelog), following that repo's `CLAUDE.md`. Version updates are never posted as Agora news.
4. **Version and notes:** `version.txt` holds the version name. Add each version's changes to `changelog.json`.

## Checks

- **Screenshot tour** (`screenshots.yml`): a Linux build plays itself through about 150 screens, checks the game's own rules as it goes, and uploads the screenshots and an error log. A clean tour on `main` refreshes the store screenshots in `hub/screens/`.
- **Online tests** (`coop-test.yml`, the `tools/cooptest` program, run against the real broker):
  - a 3-player co-op run, with swaps and take-backs;
  - a Duel;
  - a player leaving the app for 30 s and rejoining;
  - the Daily score check: honest runs pass, faked ones are caught;
  - the account and cloud save round trip.

## Credits

- 3D models: [KayKit](https://kaylousberg.itch.io/) dungeon and character packs and [Quaternius](https://quaternius.com/) Ultimate Monsters, both CC0.
- Sound effects: Kenney's Interface Sounds, Impact Sounds and RPG Audio, all CC0. `tools/audio/pick.py` trims and levels them.
- Music: made for this game in code (`tools/audio/music.py`).
- Fonts: Cinzel and Alegreya Sans, under the SIL Open Font License.
- The icon, glowing props, effects and the remaining sounds are made in code. The icon comes from `python3 tools/make_icon.py`.
