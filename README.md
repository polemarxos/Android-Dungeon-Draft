# Dungeon Draft

*Build the dungeon. Hope your hero survives it.*

An Android roguelike deckbuilder in Unity 6. You don't control the hero: each floor you lay room cards on a small grid to build the path, then the hero walks through it on their own, fighting, looting and healing. Gear, room combos and a pushy danger meter decide how far they get.

Full design: [DESIGN.md](DESIGN.md).

## Status
0.1.0 (beta): the full first version: Greedy Rogue (plus 2 unlockable heroes), the Crypt, 10 floors, 2 bosses, 26 room cards, 15 gear items, camp, perks and Soul unlocks.

## Build the APK on GitHub (no Unity install needed)
1. Repository secrets (Settings → Secrets and variables → Actions):
   - `UNITY_LICENSE`, `UNITY_EMAIL`, `UNITY_PASSWORD`: your Unity Personal licence and login
   - `ANDROID_KEYSTORE_BASE64`, `ANDROID_KEYSTORE_PASS`: the permanent signing key. Without them the build uses a temporary debug key.
2. Push to `main`, or open **Actions → Build Android APK → Run workflow**.
3. Each build is published as a GitHub Release (`DungeonDraft.apk`) and updates `hub/feed.json` for Agora.

Everything is procedural (meshes, textures, sound made in code); the only asset is the app icon (`python3 tools/make_icon.py`).
