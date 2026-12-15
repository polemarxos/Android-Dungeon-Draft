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
        public const int PackSize = 4;
    }

    public enum CardType { Monster, Treasure, Support, Trap, Curse, Boss }

    public enum Personality { Greedy, Cautious, Reckless }

    public enum Slot { Weapon, Armor, Trinket }

    public enum Rarity { Common, Rare, Epic, Legendary }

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

    public class GearDef
    {
        public string id, name, text;
        public Slot slot;
        public Rarity rarity;
        public int atk, def, hp, spd;
        public int price;
        public int unlock;
    }

    public class HeroDef
    {
        public string id, name, text;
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

    public static class Db
    {
        public static readonly Dictionary<string, CardDef> Cards = new Dictionary<string, CardDef>();
        public static readonly Dictionary<string, GearDef> Gear = new Dictionary<string, GearDef>();
        public static readonly List<CardDef> CardList = new List<CardDef>();
        public static readonly List<GearDef> GearList = new List<GearDef>();
        public static readonly List<HeroDef> Heroes = new List<HeroDef>();
        public static readonly List<PerkDef> Perks = new List<PerkDef>();
        public static readonly List<MetaUnlock> Unlocks = new List<MetaUnlock>();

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

        static void G(string id, string name, Slot slot, Rarity r, int atk, int def, int hp, int spd, string text, int price, int unlock = 0)
        {
            var g = new GearDef { id = id, name = name, slot = slot, rarity = r, atk = atk, def = def, hp = hp, spd = spd, text = text, price = price, unlock = unlock };
            Gear[id] = g;
            GearList.Add(g);
        }

        static Db()
        {
            // ---------- Monster rooms ----------
            C("rat_nest", "Rat Nest", CardType.Monster, 1, "3 rats attack together. Weak alone, nasty in a pack.",
                new MonsterDef { name = "Rat", hp = 3, atk = 1, def = 0, spd = 4, count = 3, xp = 2, gold = 3, skin = Pal.H("7A6A60"), art = 0 });
            C("goblin_den", "Goblin Den", CardType.Monster, 2, "A goblin with a rusty blade.",
                new MonsterDef { name = "Goblin", hp = 8, atk = 3, def = 0, spd = 3, xp = 4, gold = 6, skin = Pal.H("5E9E3A"), art = 1 });
            C("skeleton_crypt", "Skeleton Crypt", CardType.Monster, 2, "Undead. Bones rattle out of an old coffin.",
                new MonsterDef { name = "Skeleton", hp = 10, atk = 3, def = 1, spd = 2, undead = true, xp = 5, gold = 5, skin = Pal.H("E4DFCF"), art = 2 });
            C("spider_lair", "Spider Lair", CardType.Monster, 2, "Its bite poisons: 1 damage in each of the next 3 rooms.",
                new MonsterDef { name = "Spider", hp = 7, atk = 2, def = 0, spd = 5, poison = true, xp = 4, gold = 4, skin = Pal.H("2B2430"), art = 3 });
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
            C("blacksmith", "Blacksmith", CardType.Support, 0, "+1 ATK on your weapon for the rest of the run.", weight: 7);
            C("merchant", "Merchant Stall", CardType.Support, 0, "A trader: the hero spends gold on a potion (+8 HP for 6 gold).", unlock: 15, weight: 6);

            // ---------- Traps ----------
            C("spike_hall", "Spike Hall", CardType.Trap, 1, "4 damage to the hero. Monsters in neighbouring rooms take 6.");
            C("collapsing_bridge", "Collapsing Bridge", CardType.Trap, 1, "50%: 6 damage. Otherwise +1 SPD for the floor.");
            C("gas_vent", "Gas Vent", CardType.Trap, 1, "Poisons the hero. Monsters next to it start at half HP.");
            C("pit", "Pit", CardType.Trap, 1, "3 damage, and the next room is skipped (no fight, no loot).");

            // ---------- Curses (forced into the deck) ----------
            C("haunted_corridor", "Haunted Corridor", CardType.Curse, 2, "Curse. -2 DEF for this floor. Must be placed.", weight: 0);
            C("cursed_idol", "Cursed Idol", CardType.Curse, 2, "Curse. Pay 10 gold, or lose 5 HP if you can't. Must be placed.", weight: 0);
            C("darkness", "Darkness", CardType.Curse, 2, "Curse. The hero picks forks at random this floor. Must be placed.", weight: 0);

            // ---------- Bosses (placed at the exit automatically) ----------
            C("boss_warden", "Bone Warden", CardType.Boss, 0, "Boss. Undead. Raises a skeleton every 3 rounds.",
                new MonsterDef { name = "Bone Warden", hp = 34, atk = 5, def = 2, spd = 2, undead = true, summonEvery = 3, xp = 20, gold = 40, dropsGear = true, skin = Pal.H("D9D2BC"), art = 8 }, weight: 0);
            C("boss_lich", "Lich King", CardType.Boss, 0, "Boss. Undead. Drains 2 HP a round and ignores half your DEF.",
                new MonsterDef { name = "Lich King", hp = 62, atk = 8, def = 2, spd = 3, undead = true, drain = 2, pierce = 0.5f, xp = 40, gold = 80, skin = Pal.H("6E5AA8"), art = 9 }, weight: 0);

            // ---------- Gear ----------
            G("rusty_sword", "Rusty Sword", Slot.Weapon, Rarity.Common, 2, 0, 0, 0, "A plain blade.", 12);
            G("twin_daggers", "Twin Daggers", Slot.Weapon, Rarity.Common, 2, 0, 0, 2, "Quick strikes.", 18);
            G("holy_mace", "Holy Mace", Slot.Weapon, Rarity.Rare, 3, 0, 0, 0, "Double damage to undead.", 30);
            G("greataxe", "Greataxe", Slot.Weapon, Rarity.Rare, 6, 0, 0, -2, "Huge hits, slow swings.", 32);
            G("leather_vest", "Leather Vest", Slot.Armor, Rarity.Common, 0, 1, 5, 0, "Light and quiet.", 14);
            G("chainmail", "Chainmail", Slot.Armor, Rarity.Rare, 0, 3, 0, -1, "Heavy rings of steel.", 30);
            G("silk_cloak", "Spider-silk Cloak", Slot.Armor, Rarity.Rare, 0, 1, 3, 0, "Immune to poison.", 26);
            G("lockpick", "Lockpick", Slot.Trinket, Rarity.Common, 0, 0, 0, 0, "Vault and Relic traps don't trigger.", 16);
            G("lucky_coin", "Lucky Coin", Slot.Trinket, Rarity.Common, 0, 0, 0, 0, "+25% gold.", 16);
            G("bloodstone", "Bloodstone", Slot.Trinket, Rarity.Rare, 0, 0, 0, 0, "Heal 2 after every won fight.", 28);
            G("feather_boots", "Feather Boots", Slot.Trinket, Rarity.Rare, 0, 0, 0, 1, "Pits and Collapsing Bridges never hurt.", 26);
            G("lantern", "Lantern", Slot.Trinket, Rarity.Rare, 0, 0, 0, 0, "Cancels Darkness. The hero sees through Mimics.", 24);
            G("greedy_ring", "Greedy Ring", Slot.Trinket, Rarity.Epic, 0, 0, -10, 0, "+50% gold.", 36);
            G("vampire_fang", "Vampire Fang", Slot.Trinket, Rarity.Legendary, 0, 0, 0, 0, "Heal 25% of the damage you deal.", 60, unlock: 25);
            G("warden_crown", "Crown of the Warden", Slot.Armor, Rarity.Legendary, 0, 4, 0, 0, "A skeleton ally fights beside you (2 damage a round).", 60, unlock: 25);

            // ---------- Heroes ----------
            Heroes.Add(new HeroDef
            {
                id = "rogue", name = "Greedy Rogue", pers = Personality.Greedy, hp = 20, atk = 3, def = 0, spd = 3,
                text = "Goes for treasure and gold at every fork, even into danger.",
                gear = new[] { "twin_daggers", "", "lockpick" },
                deck = new[] { "rat_nest", "goblin_den", "goblin_den", "skeleton_crypt", "coin_cache", "vault", "campfire", "campfire", "spike_hall", "shrine" },
                cloak = Pal.H("2E3B4E"), skin = Pal.H("E0B48C"), art = 0,
            });
            Heroes.Add(new HeroDef
            {
                id = "cleric", name = "Cautious Cleric", pers = Personality.Cautious, hp = 26, atk = 2, def = 2, spd = 2, unlock = 40,
                text = "Goes for healing and shrines, and stays away from monsters when it can.",
                gear = new[] { "holy_mace", "leather_vest", "" },
                deck = new[] { "skeleton_crypt", "skeleton_crypt", "goblin_den", "rat_nest", "campfire", "shrine", "shrine", "library", "coin_cache", "spike_hall" },
                cloak = Pal.H("E8E2D0"), skin = Pal.H("C99A72"), art = 1,
            });
            Heroes.Add(new HeroDef
            {
                id = "barbarian", name = "Reckless Barbarian", pers = Personality.Reckless, hp = 30, atk = 5, def = 0, spd = 1, unlock = 60,
                text = "Always takes the hardest fight on offer.",
                gear = new[] { "greataxe", "", "" },
                deck = new[] { "goblin_den", "goblin_den", "orc_barracks", "rat_nest", "spider_lair", "campfire", "campfire", "coin_cache", "blacksmith", "pit" },
                cloak = Pal.H("8A3A22"), skin = Pal.H("D9A27A"), art = 2,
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
            Unlocks.Add(new MetaUnlock { id = "hero:cleric", name = "Cautious Cleric", text = "New hero: 26 HP, DEF 2, Holy Mace.", cost = 40 });
            Unlocks.Add(new MetaUnlock { id = "hero:barbarian", name = "Reckless Barbarian", text = "New hero: 30 HP, ATK 5, Greataxe.", cost = 60 });
            Unlocks.Add(new MetaUnlock { id = "card:wraith_gate", name = "Wraith Gate", text = "New monster room in the card rewards.", cost = 10 });
            Unlocks.Add(new MetaUnlock { id = "card:relic_altar", name = "Relic Altar", text = "New treasure room: rare-or-better gear.", cost = 10 });
            Unlocks.Add(new MetaUnlock { id = "card:gem_vein", name = "Gem Vein", text = "New treasure room: gold for each monster next to it.", cost = 10 });
            Unlocks.Add(new MetaUnlock { id = "card:mimic_hall", name = "Mimic Hall", text = "New monster room that always drops gear.", cost = 15 });
            Unlocks.Add(new MetaUnlock { id = "card:fountain", name = "Fountain", text = "New support room: one full heal.", cost = 15 });
            Unlocks.Add(new MetaUnlock { id = "card:merchant", name = "Merchant Stall", text = "New support room: the hero buys potions.", cost = 15 });
            Unlocks.Add(new MetaUnlock { id = "gear:vampire_fang", name = "Vampire Fang", text = "Legendary trinket in the loot.", cost = 25 });
            Unlocks.Add(new MetaUnlock { id = "gear:warden_crown", name = "Crown of the Warden", text = "Legendary armour in the loot.", cost = 25 });
            Unlocks.Add(new MetaUnlock { id = "perk:gold", name = "Nest Egg", text = "Start every run with +15 gold.", cost = 8 });
            Unlocks.Add(new MetaUnlock { id = "perk:hp", name = "Hardy", text = "Every hero starts with +5 Max HP.", cost = 12 });
            Unlocks.Add(new MetaUnlock { id = "perk:hand", name = "Big Hand", text = "Draw 7 cards a floor instead of 6.", cost = 20 });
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

        public static string StatLine(GearDef g)
        {
            var parts = new List<string>();
            if (g.atk != 0) parts.Add((g.atk > 0 ? "+" : "") + g.atk + " ATK");
            if (g.def != 0) parts.Add((g.def > 0 ? "+" : "") + g.def + " DEF");
            if (g.hp != 0) parts.Add((g.hp > 0 ? "+" : "") + g.hp + " Max HP");
            if (g.spd != 0) parts.Add((g.spd > 0 ? "+" : "") + g.spd + " SPD");
            return string.Join("  ", parts);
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
