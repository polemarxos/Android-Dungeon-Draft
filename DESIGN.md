# Dungeon Draft: design

*Build the dungeon. Hope your hero survives it.*

Android, portrait, one hand. Unity 6, built on GitHub with GameCI (same pipeline as Endless Highway Dodge and Lighthouse Keeper). Repo: `polemarxos/Android-Dungeon-Draft`.

## The idea

You don't control the hero. Each floor, you lay room cards on a small grid to build the path from the entrance to the exit. Then the hero walks through on their own, fighting, looting and healing as they pass each room. Every room is a trade: monsters hurt but pay XP and gold, treasure is often guarded, and support rooms are safe but give nothing.

## Run structure

- **Floors 1 to 10** per dungeon theme. A boss waits at the exit of floors 5 and 10.
- **Floor loop:**
  1. Draw a hand of 6 room cards from the run deck.
  2. Place them on the grid.
  3. Press **Go** and watch the hero walk.
  4. Reward: choose 1 of 3 new cards, plus any loot.
  5. Camp.
- **Camp (between floors):** spend gold on healing, buy a card, remove a card, buy or sell gear, or swap gear.
- **Death** ends the run. You keep the **Souls** you earned and spend them on unlocks.

## The grid

- **Size:** 3 columns × 5 rows, portrait. The entrance is fixed at the bottom middle and the exit at the top middle.
- **Placing rooms:** a room has to touch a room that is already placed (up, down, left or right). The path has to link the entrance to the exit before **Go** turns on, which takes at least 3 rooms.
- **Extra rooms:** cards beyond the minimum make side branches and loops.
- **Unused cards** go back into the deck. **Curse cards** in your hand have to be placed.
- **Forks:** at each fork the hero picks a direction by their personality (see Heroes). You see an arrow preview of the route before you press Go, so the AI is predictable and you can plan around it.
- **Dead ends:** the hero explores a dead end and comes back if their personality wants what's in it, such as treasure for the Greedy Rogue.

## Hero stats

| Stat | Meaning |
|---|---|
| HP / Max HP | 0 = run over |
| ATK | damage per hit |
| DEF | removes damage from each hit (a hit always does at least 1) |
| SPD | who strikes first; a higher SPD than the monster's gives an extra strike every 3 rounds |
| Gold | run money, spent at camp |
| XP / Level | each level: +3 Max HP, +1 ATK and a perk choice (1 of 2) |

**Combat** runs on its own, in rounds: the hero hits, then the monster hits, until one of them drops. It plays as a quick animation of about 1 to 2 seconds per room, and a Fast button speeds it up.

## Room cards

Every card has a **cost**: the danger it adds to the floor. Each floor has a **danger target**. Going over it pays bonus gold and Souls (push your luck). Staying under it is safe but earns less.

### Monster rooms (MVP: Crypt theme)

| Card | Monster | HP/ATK/DEF | Reward |
|---|---|---|---|
| Slime Nest | 3 slimes (fight each) | 3/1/0 | 2 XP, 3 gold |
| Goblin Den | Goblin | 8/3/0 | 4 XP, 6 gold |
| Skeleton Crypt | Skeleton (undead) | 10/3/1 | 5 XP, 5 gold |
| Venom Lair | Venom Toad, poisons (1 damage per room for 3 rooms) | 7/2/0 | 4 XP, 4 gold |
| Ghoul Pit | Ghoul (undead), heals itself 2 per round | 14/4/1 | 7 XP, 8 gold |
| Orc Barracks | Orc | 18/5/2 | 9 XP, 12 gold |
| Mimic Hall | Looks like a Vault until the hero enters | 15/6/1 | 6 XP, gear drop |
| Wraith Gate | Wraith (undead), ignores DEF | 12/4/0 | 8 XP, 10 gold |

### Treasure rooms

| Card | Effect |
|---|---|
| Coin Cache | +8 gold |
| Vault | +20 gold; guarded by a trap (3 damage) |
| Armory | 1 random gear item (common or rare) |
| Relic Altar | 1 rare-or-better gear item; costs 5 Max HP to take |
| Gem Vein | +3 gold for every monster room next to it |

### Support rooms

| Card | Effect |
|---|---|
| Campfire | heal 30% of Max HP |
| Shrine | +2 ATK for this floor |
| Library | draw 2 extra cards next floor; scrolls drop in adjacent undead rooms |
| Fountain | full heal, but only once per run (the card is used up) |
| Blacksmith | +1 to the equipped weapon's ATK (permanent for the run) |
| Merchant Stall | open a mini shop during the walk |

### Trap rooms (cheap, combo fuel)

| Card | Effect |
|---|---|
| Spike Hall | 4 damage to the hero; 6 damage to adjacent monsters |
| Collapsing Bridge | 50% chance of 6 damage; on a pass, +1 SPD for the floor |
| Gas Vent | poisons the hero, and monsters in adjacent rooms start the fight at half HP |
| Pit | the hero takes 3 damage and skips the next room |

### Curses (added by the game as you go deeper; must be placed)

| Card | Effect |
|---|---|
| Haunted Corridor | -2 DEF for the floor |
| Cursed Idol | -10 gold or -5 HP, the hero's choice |
| Darkness | the hero's fork choice becomes random |

### Boss rooms (auto-placed at the exit)

| Floor | Boss |
|---|---|
| 5 | **Bone Warden**: 34 HP, ATK 5, DEF 2; raises a 5-HP skeleton every 3 rounds |
| 10 | **Lich King**: 62 HP, ATK 8, DEF 2; drains 2 HP per round, ignores 50% of DEF |

### Adjacency combos (the heart of the game)

| Pair | Combo |
|---|---|
| Library + undead room | the undead room drops a spell scroll (one-time 10 damage) |
| Campfire before a boss | full heal instead of 30% |
| Spike Hall / Gas Vent + monster rooms | traps hurt the monsters too |
| Gem Vein + monster rooms | +3 gold for each adjacent monster room |
| Shrine + Armory | the Armory item is upgraded one rarity |
| Two of the same monster room adjacent | **Nest**: both fights merge into one bigger fight (+50% rewards) |

Combos are shown as glowing links between tiles while you place cards.

## Gear

**Yes, the hero gets gear.** It's the second layer of decisions next to the cards. The cards decide the path, and the gear decides how the hero handles it.

### Slots

- **Weapon:** ATK and often SPD
- **Armor:** DEF and Max HP
- **Trinket:** a special effect

### Where gear comes from

- Armory, Relic Altar and Mimic rooms, plus boss chests (rare or better guaranteed)
- Camp shop: 2 random items each floor
- Each hero's own starting gear

### Rarity

| Rarity | Colour | Effect |
|---|---|---|
| Common | grey | plain stats |
| Rare | blue | stats + 1 small affix |
| Epic | purple | stats + 1 strong affix |
| Legendary | gold | unique effect; unlocked through meta progression |

### Equipping

Found gear goes into a 4-slot **backpack**. You equip, swap or sell it at camp, so the hero never makes a bad choice for you mid-walk.

### Gear that changes how you build

Many affixes interact with room cards:

| Item | Slot | Effect |
|---|---|---|
| Rusty Sword | Weapon | ATK +2 |
| Holy Mace | Weapon | ATK +3, double damage to undead |
| Twin Daggers | Weapon | ATK +2, SPD +2 |
| Greataxe | Weapon | ATK +6, SPD -2 |
| Leather Vest | Armor | DEF +1, Max HP +5 |
| Chainmail | Armor | DEF +3, SPD -1 |
| Spider-silk Cloak | Armor | DEF +1, immune to poison |
| Lockpick | Trinket | Vault and Relic traps don't trigger |
| Lucky Coin | Trinket | +25% gold |
| Bloodstone | Trinket | heal 2 after every won fight |
| Feather Boots | Trinket | Pits and Collapsing Bridges never hurt |
| Lantern | Trinket | cancels Darkness; shows Mimics |
| Greedy Ring | Trinket | +50% gold, -10 Max HP |
| Vampire Fang (Legendary) | Trinket | heal 25% of damage dealt |
| Crown of the Warden (Legendary, boss drop) | Armor | DEF +4; raises a skeleton ally at the start of each fight |

### Gear and personality

A hero with the Lockpick happily walks into Vaults. With Feather Boots you can lay trap rooms freely and still farm their combo with monsters.

## Heroes

| Hero | Personality at forks | Start |
|---|---|---|
| **Greedy Rogue** (MVP) | goes for treasure and gold, even into danger | 20 HP, ATK 3, DEF 0, SPD 3; Twin Daggers, Lockpick |
| Cautious Cleric | goes for healing and Shrines; avoids monsters if it can | 26 HP, ATK 2, DEF 2; Holy Mace |
| Reckless Barbarian | always takes the hardest fight | 30 HP, ATK 5, DEF 0, SPD 1; Greataxe |
| Curious Mage | goes for unexplored rooms and Libraries; scrolls do double damage | 16 HP, ATK 4, DEF 0 |

Each hero has a different starting deck of 10 cards.

## Meta progression (Souls)

- **Earning Souls:** per floor cleared, per boss, and as a bonus for going over the danger target.
- **Unlocks:** new heroes, new room cards in the draft pool, new gear in the loot pool (including Legendaries), new dungeon themes (Crypt, Sewers, Ice Caves, Volcano), and small permanent perks (start with +5 gold, a 7th card in the opening hand, and so on).
- **Ascension levels** after the first clear: harder danger targets and more curses.

## Look and feel

- **Portrait:** grid in the middle, hand of cards fanned at the bottom, hero stats and gear at the top.
- **The dungeon:** a small 3D diorama under a tilted top-down camera. Every room is a lit stone tile with its own props (coffins, campfire, chests). The hero is a small figure that walks from room to room.
- **Built the same way as your other games:** procedural meshes, textures, icons and sound in code, and no asset store packs.
- **Feel:** dark-fantasy colours, torch light, short punchy fight animations, damage numbers and screen shake on big hits.
- **Sound:** card flips, footsteps, sword hits, coins, a low ambient drone per theme.

## MVP (v0.1)

- **Content:** 1 hero (Greedy Rogue), the Crypt theme, 10 floors with 2 bosses, about 28 room cards, about 15 gear items, camp shop, card rewards, levels and perks.
- **Systems:** route preview, combo links, Souls with a first set of unlocks (2 more heroes), and save/continue for a run in progress.
- **Pipeline:** an APK built by GitHub Actions on every push to `main`, published as a GitHub Release with `hub/feed.json` for Agora.

## Later

- More heroes and themes, plus Ascension levels.
- A daily seeded dungeon with an online leaderboard on the Agora server.
- A card codex and achievements.

## Status and decisions (15 Dec 2026)

- **Repo:** polemarxos/Android-Dungeon-Draft. Unity 6000.0.73f1, GameCI build on every push, release key in the repo secrets.
- **Agora:** listed as beta (`DungeonDraft` in apps.json, category mobile), with a "New game" news item.
- **Chosen:** 3D diorama look, full MVP scope, listed in Agora now as beta.
- **Built in 0.1.0:** everything in the MVP section above.
  - The Mage is not in yet.
  - Cleric unlocks for 40 Souls, Barbarian for 60.
- **Monster scaling per floor:**
  - HP: +16% per floor.
  - ATK: +1 every 2 floors (packs such as rats: +1 every 3 floors).
  - DEF: +1 every 4 floors.
- **Balance check:** a bot playing 400 runs with random card picks, starting Rogue with no unlocks, wins about 20%. Deaths are spread across floors, with peaks at the two bosses.
- **Screenshot tour:** a second workflow builds a Linux version that plays itself through every screen and uploads screenshots and an error log as an artifact. It's used to check graphics and layout without a phone.

## Roadmap decisions (15 Dec 2026)

- **Souls economy (0.2.0):**
  - Sanctum: 10 levelled upgrades.
  - Cosmetics: tile styles, card frames, hero colours.
  - Ascension 1–10, each level adds a modifier and +10% souls.
  - Target is 100+ runs to own everything: about 14,200 souls in total (unlocks 2,120, Sanctum 6,970, cosmetics 5,100).
  - The old perk unlocks were migrated to Sanctum levels.
- **Combo learning (0.3.0):**
  - Live hints when a card is selected.
  - Each card's info lists its combos.
  - Combo book with ??? entries, +10 souls per new combo found.
  - Guided first floor for the Rogue.
- **Out of beta** in Agora from 0.3.0.
- **Next, in this order:**
  1. More acts (30-floor runs: Crypt, Sewers, Ice Caves) and Endless Abyss with an Agora leaderboard.
  2. Event rooms and elite monsters, + card upgrades at the Blacksmith, the Mage hero, achievements.
  3. Online play on the user's Oracle Cloud server: Party run for 2–4 players (shared-hand draft onto a shared grid, heroes walk together) and Duel builders (versus). Uses a deterministic simulation, so only moves are sent.
- **Store screenshots:** hub/screens/1–5.jpg, refreshed by every clean screenshot tour. Agora's entry points there.
