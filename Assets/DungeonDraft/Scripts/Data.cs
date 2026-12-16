using System.Collections.Generic;
using UnityEngine;

namespace DungeonDraft
{
    public static class GameInfo
    {
        public const string Name = "Dungeon Draft";
        public const string Tagline = "Build the dungeon. Hope your hero survives it.";
        public const int Floors = 10;
        public const int GridW = 3, GridH = 5;
        public static readonly Vector2Int Entrance = new Vector2Int(1, 0);
        public static readonly Vector2Int Exit = new Vector2Int(1, 4);
        public const int HandSize = 6;
        public const int PackSize = 4;      // base backpack; the Sanctum adds slots
        public const int MaxAscension = 10;
    }

    public enum CardType { Monster, Treasure, Support, Trap, Curse, Boss }

    public enum Personality { Greedy, Cautious, Reckless, Righteous, Curious }


    public class MonsterDef
    {
        public string name;
        public int hp, atk, def, spd;
        public int count = 1;
        public bool undead, poison, mimic;
        public int regen;          // heals per round
        public float pierce;       // fraction of hero DEF ignored (1 = all)
        public int drain;          // HP drained from the hero each round (heals the monster)
        public int summonEvery;    // raises a skeleton every N rounds
        public int xp, gold;
        public bool dropsGear;
        public Color skin;
        public int art;            // which figure Art builds
    }

    public class CardDef
    {
        public string id, name, text;
        public CardType type;
        public int cost;           // danger it adds to the floor
        public MonsterDef mon;
        public int unlock;         // Souls to unlock (0 = available from the start)
        public int weight = 10;    // draft weight
        public bool boss;

        public bool IsMonster => mon != null;
        public bool IsUndead => mon != null && mon.undead;
    }

    public class HeroDef
    {
        public string id, name, text;
        public string passive, passiveText;   // class passive (see Sim)
        public Personality pers;
        public int hp, atk, def, spd;
        public string[] gear;
        public string[] deck;
        public int unlock;
        public Color cloak, skin;
        public int art;
    }

    public class PerkDef
    {
        public string id, name, text;
        public int maxPicks = 1;
    }

    public class MetaUnlock
    {
        public string id, name, text;
        public int cost;
    }

    /// <summary>A permanent, levelled Souls upgrade. Each level costs 'growth' times the last.</summary>
    public class SanctumDef
    {
        public string id, name, text;
        public int maxLevel, baseCost;
        public float growth = 1.35f;
        public int Cost(int level) => Mathf.RoundToInt(baseCost * Mathf.Pow(growth, level) / 5f) * 5;
        public int TotalCost() { int t = 0; for (int i = 0; i < maxLevel; i++) t += Cost(i); return t; }
    }

    public enum CosKind { Tiles, Frame, Hero }

    /// <summary>Looks only: dungeon tile styles, card frames and hero colours.</summary>
    public class CosmeticDef
    {
        public string id, name;
        public CosKind kind;
        public string hero;     // for hero colours
        public int cost;        // 0 = default, always owned
        public Color a, b;      // swatch / main colours
    }

    public static class Db
    {
        public static readonly Dictionary<string, CardDef> Cards = new Dictionary<string, CardDef>();
        public static readonly List<CardDef> CardList = new List<CardDef>();
        public static readonly List<HeroDef> Heroes = new List<HeroDef>();
        public static readonly List<PerkDef> Perks = new List<PerkDef>();
        public static readonly List<MetaUnlock> Unlocks = new List<MetaUnlock>();
        public static readonly List<SanctumDef> Sanctum = new List<SanctumDef>();
        public static readonly List<CosmeticDef> Cosmetics = new List<CosmeticDef>();

        /// <summary>What each Ascension level adds (cumulative).</summary>
        public static readonly string[] AscensionText =
        {
            "",
            "Monsters have +10% HP",
            "You start with a Haunted Corridor curse",
            "Resting at camp costs double",
            "Monsters have +1 ATK",
            "Bosses have +25% HP",
            "Only 2 card choices after each floor",
            "The trader charges 25% more",
            "You start with a Cursed Idol too",
            "Monsters have +15% more HP",
            "Bosses +1 ATK, danger target +2",
        };

        public static SanctumDef San(string id) { foreach (var x in Sanctum) if (x.id == id) return x; return null; }
        public static CosmeticDef Cos(string id) { foreach (var x in Cosmetics) if (x.id == id) return x; return null; }

        public static Color TypeColor(CardType t)
        {
            switch (t)
            {
                case CardType.Monster: return Pal.H("C0392B");
                case CardType.Treasure: return Pal.H("E8B64A");
                case CardType.Support: return Pal.H("3FA66B");
                case CardType.Trap: return Pal.H("8E8E9A");
                case CardType.Curse: return Pal.H("8E44AD");
                default: return Pal.H("FF5A1F");
            }
        }

        public static string TypeName(CardType t)
        {
            switch (t)
            {
                case CardType.Monster: return "Monster";
                case CardType.Treasure: return "Treasure";
                case CardType.Support: return "Support";
                case CardType.Trap: return "Trap";
                case CardType.Curse: return "Curse";
                default: return "Boss";
            }
        }

        public static Color RarityColor(Rarity r)
        {
            switch (r)
            {
                case Rarity.Common: return Pal.H("B8B8C0");
                case Rarity.Rare: return Pal.H("4DA3FF");
                case Rarity.Epic: return Pal.H("B565F0");
                default: return Pal.H("FFC23A");
            }
        }

        static void C(string id, string name, CardType type, int cost, string text, MonsterDef mon = null, int unlock = 0, int weight = 10)
        {
            var c = new CardDef { id = id, name = name, type = type, cost = cost, text = text, mon = mon, unlock = unlock, weight = weight, boss = type == CardType.Boss };
            Cards[id] = c;
            CardList.Add(c);
        }


        static Db()
        {
            Items.Init();
            // ---------- Monster rooms ----------
            C("rat_nest", "Slime Nest", CardType.Monster, 1, "3 slimes attack together. Weak alone, nasty in a pack.",
                new MonsterDef { name = "Slime", hp = 3, atk = 1, def = 0, spd = 4, count = 3, xp = 2, gold = 3, skin = Pal.H("7A6A60"), art = 0 });
            C("goblin_den", "Goblin Den", CardType.Monster, 2, "A goblin with a rusty blade.",
                new MonsterDef { name = "Goblin", hp = 8, atk = 3, def = 0, spd = 3, xp = 4, gold = 6, skin = Pal.H("5E9E3A"), art = 1 });
            C("skeleton_crypt", "Skeleton Crypt", CardType.Monster, 2, "Undead. Bones rattle out of an old coffin.",
                new MonsterDef { name = "Skeleton", hp = 10, atk = 3, def = 1, spd = 2, undead = true, xp = 5, gold = 5, skin = Pal.H("E4DFCF"), art = 2 });
            C("spider_lair", "Venom Lair", CardType.Monster, 2, "Its bite poisons: 1 damage in each of the next 3 rooms.",
                new MonsterDef { name = "Venom Toad", hp = 7, atk = 2, def = 0, spd = 5, poison = true, xp = 4, gold = 4, skin = Pal.H("2B2430"), art = 3 });
            C("ghoul_pit", "Ghoul Pit", CardType.Monster, 3, "Undead. Heals 2 HP every round.",
                new MonsterDef { name = "Ghoul", hp = 14, atk = 4, def = 1, spd = 2, undead = true, regen = 2, xp = 7, gold = 8, skin = Pal.H("7F9C83"), art = 4 });
            C("orc_barracks", "Orc Barracks", CardType.Monster, 4, "A huge orc. Hits hard, pays well.",
                new MonsterDef { name = "Orc", hp = 18, atk = 5, def = 2, spd = 1, xp = 9, gold = 12, skin = Pal.H("4F7A2E"), art = 5 });
            C("mimic_hall", "Mimic Hall", CardType.Monster, 3, "Looks like a Vault until the hero walks in. Always drops gear.",
                new MonsterDef { name = "Mimic", hp = 15, atk = 6, def = 1, spd = 3, mimic = true, dropsGear = true, xp = 6, gold = 4, skin = Pal.H("8B5A2B"), art = 6 }, unlock: 15, weight: 6);
            C("wraith_gate", "Wraith Gate", CardType.Monster, 3, "Undead. Its touch ignores the hero's DEF.",
                new MonsterDef { name = "Wraith", hp = 12, atk = 4, def = 0, spd = 4, undead = true, pierce = 1f, xp = 8, gold = 10, skin = Pal.H("5B6B9A"), art = 7 }, unlock: 10, weight: 7);

            // ---------- Treasure ----------
            C("coin_cache", "Coin Cache", CardType.Treasure, 0, "+8 gold.");
            C("vault", "Vault", CardType.Treasure, 1, "+20 gold, but a trap inside does 3 damage.");
            C("armory", "Armory", CardType.Treasure, 1, "A random weapon, armour or trinket (common or rare).", weight: 8);
            C("relic_altar", "Relic Altar", CardType.Treasure, 1, "Rare-or-better gear. Taking it costs 5 Max HP.", unlock: 10, weight: 5);
            C("gem_vein", "Gem Vein", CardType.Treasure, 0, "+3 gold for every monster room next to it.", unlock: 10, weight: 7);

            // ---------- Support ----------
            C("campfire", "Campfire", CardType.Support, 0, "Heal 30% of Max HP. Next to the exit on a boss floor: full heal.");
            C("shrine", "Shrine", CardType.Support, 0, "+2 ATK for this floor. Upgrades the gear of a neighbouring Armory.");
            C("library", "Library", CardType.Support, 0, "Draw 2 extra cards next floor. Neighbouring undead rooms drop a spell scroll (10 damage).", weight: 8);
            C("fountain", "Fountain", CardType.Support, 0, "Full heal. Used up afterwards: it leaves your deck.", unlock: 15, weight: 4);
            C("blacksmith", "Blacksmith", CardType.Support, 0, "Upgrades your weapon by +1 for the rest of the run.", weight: 7);
            C("merchant", "Merchant Stall", CardType.Support, 0, "A trader: the hero spends gold on a potion (+8 HP for 6 gold).", unlock: 15, weight: 6);

            // ---------- Traps ----------
            C("spike_hall", "Spike Hall", CardType.Trap, 1, "4 damage to the hero. Monsters in neighbouring rooms take 6.");
            C("collapsing_bridge", "Collapsing Bridge", CardType.Trap, 1, "50%: 6 damage. Otherwise +1 SPD for the floor.");
            C("gas_vent", "Gas Vent", CardType.Trap, 1, "Poisons the hero. Monsters next to it start at half HP.");
            C("pit", "Pit", CardType.Trap, 1, "3 damage, and the next room is skipped (no fight, no loot).");

            // ---------- Curses (forced into the deck) ----------
            C("haunted_corridor", "Haunted Corridor", CardType.Curse, 2, "Curse. -1 DEF for the whole floor wherever it is; walking through it doubles that.", weight: 0);
            C("cursed_idol", "Cursed Idol", CardType.Curse, 2, "Curse. Takes 5 gold (or 3 HP) wherever it is; walking past it takes it again.", weight: 0);
            C("darkness", "Darkness", CardType.Curse, 2, "Curse. The hero picks forks at random this floor; walking through it also costs 2 SPD.", weight: 0);

            // ---------- Bosses (placed at the exit automatically) ----------
            C("boss_warden", "Bone Warden", CardType.Boss, 0, "Boss. Undead. Raises a skeleton every 3 rounds.",
                new MonsterDef { name = "Bone Warden", hp = 34, atk = 5, def = 2, spd = 2, undead = true, summonEvery = 3, xp = 20, gold = 40, dropsGear = true, skin = Pal.H("D9D2BC"), art = 8 }, weight: 0);
            C("boss_lich", "Lich King", CardType.Boss, 0, "Boss. Undead. Drains 2 HP a round and ignores half your DEF.",
                new MonsterDef { name = "Lich King", hp = 62, atk = 8, def = 2, spd = 3, undead = true, drain = 2, pierce = 0.5f, xp = 40, gold = 80, skin = Pal.H("6E5AA8"), art = 9 }, weight: 0);

            // ---------- Heroes ----------
            Heroes.Add(new HeroDef
            {
                id = "rogue", name = "Greedy Rogue", pers = Personality.Greedy, hp = 20, atk = 3, def = 0, spd = 3,
                text = "Goes for treasure and gold at every fork, even into danger.",
                passive = "Backstab", passiveText = "The first hit of every fight is a critical hit.",
                gear = new[] { "", "", "lockpick_gloves", "", "", "", "rusty_dagger", "rusty_dagger" },
                deck = new[] { "rat_nest", "goblin_den", "goblin_den", "skeleton_crypt", "coin_cache", "vault", "campfire", "campfire", "spike_hall", "shrine" },
                cloak = Pal.H("2E3B4E"), skin = Pal.H("E0B48C"), art = 0,
            });
            Heroes.Add(new HeroDef
            {
                id = "cleric", name = "Cautious Cleric", pers = Personality.Cautious, hp = 26, atk = 3, def = 2, spd = 2, unlock = 300,
                text = "Goes for healing and shrines, and stays away from monsters when it can.",
                passive = "Blessing", passiveText = "Heals 15% of max HP after every won fight.",
                gear = new[] { "", "leather_vest", "", "", "", "", "worn_psalter", "wooden_icon" },
                deck = new[] { "skeleton_crypt", "skeleton_crypt", "goblin_den", "rat_nest", "campfire", "shrine", "shrine", "library", "coin_cache", "spike_hall" },
                cloak = Pal.H("E8E2D0"), skin = Pal.H("C99A72"), art = 1,
            });
            Heroes.Add(new HeroDef
            {
                id = "barbarian", name = "Reckless Barbarian", pers = Personality.Reckless, hp = 28, atk = 4, def = 0, spd = 1, unlock = 500,
                text = "Always takes the hardest fight on offer.",
                passive = "Bloodrage", passiveText = "+50% ATK while below half HP.",
                gear = new[] { "", "", "", "", "", "", "greataxe", "" },
                deck = new[] { "goblin_den", "goblin_den", "orc_barracks", "rat_nest", "spider_lair", "campfire", "campfire", "coin_cache", "blacksmith", "pit" },
                cloak = Pal.H("8A3A22"), skin = Pal.H("D9A27A"), art = 2,
            });
            Heroes.Add(new HeroDef
            {
                id = "paladin", name = "Righteous Paladin", pers = Personality.Righteous, hp = 24, atk = 3, def = 1, spd = 1, unlock = 400,
                text = "Hunts the undead and the strongest foes, and steps around traps.",
                passive = "Bulwark", passiveText = "With a shield, blocks the first enemy hit of every fight.",
                deck = new[] { "skeleton_crypt", "skeleton_crypt", "goblin_den", "orc_barracks", "campfire", "campfire", "shrine", "armory", "coin_cache", "spike_hall" },
                cloak = Pal.H("3A5AA8"), skin = Pal.H("D9A27A"), art = 1,
            });
            Heroes.Add(new HeroDef
            {
                id = "wizard", name = "Curious Wizard", pers = Personality.Curious, hp = 18, atk = 3, def = 0, spd = 2, unlock = 600,
                text = "Explores every room it can reach and can't resist a library.",
                passive = "Mana Shield", passiveText = "Starts every fight behind a shield worth 15% of max HP.",
                deck = new[] { "library", "library", "rat_nest", "goblin_den", "skeleton_crypt", "campfire", "campfire", "gas_vent", "coin_cache", "shrine" },
                cloak = Pal.H("4A3AC8"), skin = Pal.H("E0B48C"), art = 1,
            });

            // ---------- Level-up perks ----------
            Perks.Add(new PerkDef { id = "tough", name = "Tough", text = "+6 Max HP", maxPicks = 9 });
            Perks.Add(new PerkDef { id = "strong", name = "Strong", text = "+1 ATK", maxPicks = 9 });
            Perks.Add(new PerkDef { id = "guard", name = "Guard", text = "+1 DEF", maxPicks = 9 });
            Perks.Add(new PerkDef { id = "swift", name = "Swift", text = "+1 SPD", maxPicks = 9 });
            Perks.Add(new PerkDef { id = "greedy", name = "Gold Sense", text = "+20% gold", maxPicks = 2 });
            Perks.Add(new PerkDef { id = "medic", name = "Field Medic", text = "Campfires heal 50% instead of 30%" });
            Perks.Add(new PerkDef { id = "nimble", name = "Nimble", text = "Traps do half damage" });
            Perks.Add(new PerkDef { id = "slayer", name = "Undead Slayer", text = "+2 damage to undead" });
            Perks.Add(new PerkDef { id = "second_wind", name = "Second Wind", text = "Heal 4 after every won fight" });

            // ---------- Meta unlocks (Souls) ----------
            InitMeta();
            Unlocks.Add(new MetaUnlock { id = "hero:cleric", name = "Cautious Cleric", text = "New hero: holy book and relic, robes. Blessing heals after fights.", cost = 300 });
            Unlocks.Add(new MetaUnlock { id = "hero:paladin", name = "Righteous Paladin", text = "New hero: sword or mace with a shield, heavy armour. Bulwark blocks the first hit.", cost = 400 });
            Unlocks.Add(new MetaUnlock { id = "hero:barbarian", name = "Reckless Barbarian", text = "New hero: a two-hander or a weapon in each hand, light armour. Bloodrage below half HP.", cost = 500 });
            Unlocks.Add(new MetaUnlock { id = "hero:wizard", name = "Curious Wizard", text = "New hero: staff, or book and relic, robes. Starts every fight behind a Mana Shield.", cost = 600 });
            Unlocks.Add(new MetaUnlock { id = "card:wraith_gate", name = "Wraith Gate", text = "New monster room in the card rewards.", cost = 100 });
            Unlocks.Add(new MetaUnlock { id = "card:relic_altar", name = "Relic Altar", text = "New treasure room: rare-or-better gear.", cost = 120 });
            Unlocks.Add(new MetaUnlock { id = "card:gem_vein", name = "Gem Vein", text = "New treasure room: gold for each monster next to it.", cost = 80 });
            Unlocks.Add(new MetaUnlock { id = "card:mimic_hall", name = "Mimic Hall", text = "New monster room that always drops gear.", cost = 150 });
            Unlocks.Add(new MetaUnlock { id = "card:fountain", name = "Fountain", text = "New support room: one full heal.", cost = 150 });
            Unlocks.Add(new MetaUnlock { id = "card:merchant", name = "Merchant Stall", text = "New support room: the hero buys potions.", cost = 120 });
            Unlocks.Add(new MetaUnlock { id = "gear:vampire_fang", name = "Vampire Fang", text = "Legendary ring in the loot: 25% lifesteal.", cost = 300 });
            Unlocks.Add(new MetaUnlock { id = "gear:warden_crown", name = "Crown of the Warden", text = "Legendary helm in the loot: a skeleton ally.", cost = 300 });
        }

        static void S(string id, string name, string text, int max, int baseCost, float growth = 1.35f)
            => Sanctum.Add(new SanctumDef { id = id, name = name, text = text, maxLevel = max, baseCost = baseCost, growth = growth });

        static void K(string id, string name, CosKind kind, int cost, string a, string b, string hero = null)
            => Cosmetics.Add(new CosmeticDef { id = id, name = name, kind = kind, cost = cost, a = Pal.H(a), b = Pal.H(b), hero = hero });

        static void InitMeta()
        {
            S("vitality", "Vitality", "+2 Max HP for every hero", 10, 25);
            S("purse", "Purse", "+8 starting gold", 5, 30);
            S("rest", "Campfire Lore", "Resting at camp costs 2 gold less", 3, 40, 1.5f);
            S("trader", "Trader's Favour", "+1 item at the camp trader", 2, 150, 1.6f);
            S("reroll", "Second Look", "Reroll the card reward once per run", 3, 100, 1.4f);
            S("pack", "Bigger Backpack", "+1 backpack slot", 2, 200, 1.7f);
            S("hand", "Big Hand", "Draw 1 more card every floor", 1, 400);
            S("wisdom", "Wisdom", "Choose from 3 perks on level-up instead of 2", 1, 350);
            S("revive", "Second Chance", "Once per run, rise again at 30% HP when you would die", 1, 1200);
            S("harvest", "Soul Harvest", "+5% souls from every run", 5, 150, 1.45f);

            K("tiles_crypt", "Crypt Stone", CosKind.Tiles, 0, "4B4553", "6A6375");
            K("tiles_marble", "White Marble", CosKind.Tiles, 250, "9A97A0", "C9C6CE");
            K("tiles_moss", "Overgrown", CosKind.Tiles, 300, "4A5446", "3F6A2E");
            K("tiles_sand", "Sandstone", CosKind.Tiles, 350, "8A6E4E", "B0916A");
            K("tiles_obsidian", "Obsidian", CosKind.Tiles, 450, "2A2430", "7A3ADF");
            K("tiles_bone", "Ossuary", CosKind.Tiles, 600, "D8CFBC", "8F8574");

            K("frame_plain", "Plain", CosKind.Frame, 0, "6A5A7A", "2E2838");
            K("frame_gilded", "Gilded", CosKind.Frame, 200, "F2C14E", "8A6A1E");
            K("frame_bone", "Bone", CosKind.Frame, 250, "E8E0CC", "8F8574");
            K("frame_arcane", "Arcane", CosKind.Frame, 350, "4FE0FF", "1A4A6A");
            K("frame_infernal", "Infernal", CosKind.Frame, 450, "FF5A1F", "6A1A0A");
            K("frame_royal", "Royal", CosKind.Frame, 700, "9A5AF0", "F2C14E");

            K("rogue_default", "Midnight", CosKind.Hero, 0, "2E3B4E", "E0B48C", "rogue");
            K("rogue_crimson", "Crimson", CosKind.Hero, 80, "8A2430", "E0B48C", "rogue");
            K("rogue_forest", "Forest", CosKind.Hero, 120, "2E5A32", "E0B48C", "rogue");
            K("rogue_shadow", "Shadow", CosKind.Hero, 200, "15121C", "C8A080", "rogue");
            K("cleric_default", "Linen", CosKind.Hero, 0, "E8E2D0", "C99A72", "cleric");
            K("cleric_azure", "Azure", CosKind.Hero, 80, "3A6AB0", "C99A72", "cleric");
            K("cleric_gold", "Sunlit", CosKind.Hero, 120, "D8A83A", "C99A72", "cleric");
            K("cleric_violet", "Violet", CosKind.Hero, 200, "6A3A9A", "C99A72", "cleric");
            K("barbarian_default", "Rust", CosKind.Hero, 0, "8A3A22", "D9A27A", "barbarian");
            K("barbarian_frost", "Frost", CosKind.Hero, 80, "4A7A9A", "D9A27A", "barbarian");
            K("barbarian_ash", "Ash", CosKind.Hero, 120, "4A4A4A", "B98A6A", "barbarian");
            K("barbarian_blood", "Blood", CosKind.Hero, 200, "6A0A10", "D9A27A", "barbarian");
            K("paladin_default", "Azure", CosKind.Hero, 0, "3A5AA8", "D9A27A", "paladin");
            K("paladin_crimson", "Crusader", CosKind.Hero, 80, "A82A2A", "D9A27A", "paladin");
            K("paladin_white", "Dawn", CosKind.Hero, 120, "F0E8D0", "D9A27A", "paladin");
            K("paladin_black", "Oathbreaker", CosKind.Hero, 200, "1A1820", "C8A080", "paladin");
            K("wizard_default", "Indigo", CosKind.Hero, 0, "4A3AC8", "E0B48C", "wizard");
            K("wizard_ember", "Ember", CosKind.Hero, 80, "C84A1A", "E0B48C", "wizard");
            K("wizard_frost", "Frost", CosKind.Hero, 120, "6AB8E8", "E0B48C", "wizard");
            K("wizard_void", "Void", CosKind.Hero, 200, "1A1028", "C8A080", "wizard");
        }

        public static HeroDef Hero(string id)
        {
            foreach (var h in Heroes) if (h.id == id) return h;
            return Heroes[0];
        }

        public static PerkDef Perk(string id)
        {
            foreach (var p in Perks) if (p.id == id) return p;
            return null;
        }

    }

    public static class Pal
    {
        public static Color H(string hex, float a = 1f)
        {
            // plain hex parser (no engine call, so the logic also runs in tests outside Unity)
            int v = System.Convert.ToInt32(hex.Substring(0, 6), 16);
            return new Color(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f, a);
        }
        /// <summary>Colour with alpha below 1, which the Lit shader turns into glow.</summary>
        public static Color Glow(string hex, float strength) => H(hex, 1f - Mathf.Clamp01(strength));
        public static Color Mul(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, c.a);
    }
}
