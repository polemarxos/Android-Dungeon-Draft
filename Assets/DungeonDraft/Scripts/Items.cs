using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDraft
{
    /// <summary>What kind of item a base is (decides which equipment slot it can go in).</summary>
    public enum ItemSlot { Head, Chest, Gloves, Boots, Ring, Dagger, TwoHand, Book, Relic }

    /// <summary>The hero's 8 equipment slots.</summary>
    public enum EqSlot { Head, Chest, Gloves, Boots, Ring1, Ring2, Main, Off }

    public enum Rarity { Common, Magic, Rare, Epic, Legendary, Set }

    /// <summary>All the numbers an item (or the hero) can carry. Percent stats are whole percents.</summary>
    [Serializable]
    public class Stats
    {
        public int atk, def, hp, spd, crit, dodge, life, thorns, gold, undead, pres, tres, heal;

        public static readonly string[] Keys = { "atk", "def", "hp", "spd", "crit", "dodge", "life", "thorns", "gold", "undead", "pres", "tres", "heal" };

        public int Get(string k)
        {
            switch (k)
            {
                case "atk": return atk; case "def": return def; case "hp": return hp; case "spd": return spd;
                case "crit": return crit; case "dodge": return dodge; case "life": return life; case "thorns": return thorns;
                case "gold": return gold; case "undead": return undead; case "pres": return pres; case "tres": return tres; case "heal": return heal;
            }
            return 0;
        }

        public void Add(string k, int v)
        {
            switch (k)
            {
                case "atk": atk += v; break; case "def": def += v; break; case "hp": hp += v; break; case "spd": spd += v; break;
                case "crit": crit += v; break; case "dodge": dodge += v; break; case "life": life += v; break; case "thorns": thorns += v; break;
                case "gold": gold += v; break; case "undead": undead += v; break; case "pres": pres += v; break; case "tres": tres += v; break; case "heal": heal += v; break;
            }
        }

        public void Add(Stats o) { foreach (var k in Keys) Add(k, o.Get(k)); }

        /// <summary>How a stat reads on an item card: "+3 ATK", "+8% crit".</summary>
        public static string Label(string k, int v)
        {
            string s = v >= 0 ? "+" + v : v.ToString();
            switch (k)
            {
                case "atk": return s + " ATK";
                case "def": return s + " DEF";
                case "hp": return s + " Max HP";
                case "spd": return s + " SPD";
                case "crit": return s + "% crit";
                case "dodge": return s + "% dodge";
                case "life": return s + "% lifesteal";
                case "thorns": return s + " thorns";
                case "gold": return s + "% gold";
                case "undead": return s + "% vs undead";
                case "pres": return s + "% poison resist";
                case "tres": return s + "% trap resist";
                case "heal": return s + "% healing";
            }
            return s + " " + k;
        }

        public static string Short(string k)
        {
            switch (k)
            {
                case "atk": return "ATK"; case "def": return "DEF"; case "hp": return "HP"; case "spd": return "SPD";
                case "crit": return "Crit"; case "dodge": return "Dodge"; case "life": return "Leech"; case "thorns": return "Thorns";
                case "gold": return "Gold"; case "undead": return "Undead"; case "pres": return "Poison res"; case "tres": return "Trap res"; case "heal": return "Healing";
            }
            return k;
        }

        public static bool Percent(string k) => k == "crit" || k == "dodge" || k == "life" || k == "gold" || k == "undead" || k == "pres" || k == "tres" || k == "heal";
    }

    public class ItemBase
    {
        public string id, name, text;
        public ItemSlot slot;
        public string icon;          // icon painter kind
        public string color;         // icon tint (hex)
        public int atk, def, hp, spd;
        public string[] fixedAx;     // always-on extras, e.g. "crit:5"
        public string fx;            // special rule (see RunState.HasFx)
        public string set;           // set id
        public int minFloor = 1;
        public bool legendary;
        public string unlock;        // meta unlock id needed before it drops
    }

    public class SetDef
    {
        public string id, name;
        public string two, four;     // bonus texts
        public string[] pieces;
    }

    /// <summary>One item the hero owns: a base plus rarity, item level, upgrades and rolled extras ("key:value").</summary>
    [Serializable]
    public class Item
    {
        public string b = "";
        public int r, lv = 1, up;
        public List<string> ax = new List<string>();

        public bool Empty => string.IsNullOrEmpty(b) || !Items.Bases.ContainsKey(b);
        public ItemBase B => Items.Base(b);
        public Rarity R => (Rarity)r;
        public static Item None => new Item();
        public Item Copy() => new Item { b = b, r = r, lv = lv, up = up, ax = new List<string>(ax) };
    }

    public static class Items
    {
        public static readonly Dictionary<string, ItemBase> Bases = new Dictionary<string, ItemBase>();
        public static readonly List<ItemBase> List = new List<ItemBase>();
        public static readonly Dictionary<string, SetDef> Sets = new Dictionary<string, SetDef>();

        public static ItemBase Base(string id) => id != null && Bases.TryGetValue(id, out var b) ? b : null;

        static ItemBase B(string id, string name, ItemSlot slot, string icon, string color, int atk, int def, int hp, int spd, int minFloor = 1, string text = null, string fx = null, params string[] fixedAx)
        {
            var b = new ItemBase { id = id, name = name, slot = slot, icon = icon, color = color, atk = atk, def = def, hp = hp, spd = spd, minFloor = minFloor, text = text, fx = fx, fixedAx = fixedAx.Length > 0 ? fixedAx : null };
            Bases[id] = b;
            List.Add(b);
            return b;
        }

        static void L(ItemBase b, string unlock = null) { b.legendary = true; b.unlock = unlock; }

        public static void Init()
        {
            if (List.Count > 0) return;
            const ItemSlot H = ItemSlot.Head, C = ItemSlot.Chest, G = ItemSlot.Gloves, F = ItemSlot.Boots, R = ItemSlot.Ring,
                D = ItemSlot.Dagger, T = ItemSlot.TwoHand, K = ItemSlot.Book, Q = ItemSlot.Relic;

            // ---------- head ----------
            B("leather_cap", "Leather Cap", H, "cap", "8A5A34", 0, 1, 2, 0);
            B("feathered_hat", "Feathered Hat", H, "hat", "4E6A3A", 0, 0, 2, 1);
            B("lantern_hood", "Lantern Hood", H, "hood", "C8902E", 0, 1, 0, 0, 1, "Cancels Darkness. You see through Mimics.", "lantern");
            B("shadow_hood", "Shadow Hood", H, "hood", "3A3550", 0, 1, 0, 1, 2);
            B("silver_circlet", "Silver Circlet", H, "circlet", "C8CCD8", 0, 0, 4, 0, 2);
            B("iron_helm", "Iron Helm", H, "helm", "9AA0A8", 0, 2, 0, 0, 3);
            B("horned_helm", "Horned Helm", H, "horned", "8A8070", 1, 2, 0, -1, 4);
            B("bone_mask", "Bone Mask", H, "mask", "E0D6BC", 1, 1, 0, 0, 5);
            B("great_helm", "Great Helm", H, "helm", "B8BEC8", 0, 3, 3, -1, 6);
            B("warlord_crown", "Warlord's Crown", H, "crown", "D8A838", 1, 2, 3, 0, 8);

            // ---------- chest ----------
            B("leather_vest", "Leather Vest", C, "vest", "8A5A34", 0, 1, 5, 0);
            B("padded_tunic", "Padded Tunic", C, "tunic", "A89070", 0, 0, 8, 0);
            B("monk_robe", "Monk Robe", C, "robe", "C8A060", 0, 0, 6, 1, 2);
            B("toadhide_cloak", "Toadhide Cloak", C, "cloak", "5A8A3A", 0, 1, 3, 0, 2, "Immune to poison.", "antivenom");
            B("chainmail", "Chainmail", C, "mail", "9AA0A8", 0, 3, 0, -1, 2);
            B("shadow_garb", "Shadow Garb", C, "tunic", "3A3550", 0, 1, 3, 2, 3);
            B("scale_armor", "Scale Armor", C, "mail", "6A8A7A", 0, 3, 4, -1, 4);
            B("battle_robe", "Battle Robe", C, "robe", "8A3A3A", 0, 1, 10, 0, 4);
            B("plate_armor", "Plate Armor", C, "plate", "C0C6D0", 0, 5, 0, -2, 6);
            B("dragonscale", "Dragonscale Mail", C, "mail", "B04A2A", 0, 4, 8, -1, 8);

            // ---------- gloves ----------
            B("leather_gloves", "Leather Gloves", G, "gloves", "8A5A34", 0, 1, 0, 0);
            B("lockpick_gloves", "Lockpick Gloves", G, "gloves", "5A4A3A", 0, 0, 0, 1, 1, "Vault and Relic traps don't trigger.", "lockpick");
            B("silk_gloves", "Silk Gloves", G, "gloves", "C8C0E0", 0, 0, 0, 1, 2);
            B("brawler_wraps", "Brawler Wraps", G, "wraps", "C8B090", 1, 0, 0, 0, 2);
            B("healer_mitts", "Healer's Mitts", G, "gloves", "E8E0D0", 0, 0, 4, 0, 2, null, null, "heal:10");
            B("thief_gloves", "Thief's Gloves", G, "gloves", "3A3550", 0, 0, 0, 1, 3, null, null, "gold:15");
            B("iron_gauntlets", "Iron Gauntlets", G, "gauntlets", "9AA0A8", 0, 2, 0, 0, 3);
            B("spiked_gauntlets", "Spiked Gauntlets", G, "gauntlets", "6A6A70", 1, 1, 0, 0, 3, null, null, "thorns:1");
            B("assassin_gloves", "Assassin's Gloves", G, "gloves", "2A2A34", 1, 0, 0, 1, 5, null, null, "crit:5");
            B("warlord_grips", "Warlord's Grips", G, "gauntlets", "D8A838", 2, 1, 0, 0, 7);

            // ---------- boots ----------
            B("worn_boots", "Worn Boots", F, "boots", "8A5A34", 0, 0, 0, 1);
            B("mud_boots", "Mud Boots", F, "boots", "6A5030", 0, 1, 3, 0);
            B("feather_boots", "Feather Boots", F, "boots", "E8E0D0", 0, 0, 0, 1, 2, "Pits and Collapsing Bridges never hurt.", "feather");
            B("travel_boots", "Travel Boots", F, "boots", "7A6A4A", 0, 0, 4, 1, 2);
            B("iron_greaves", "Iron Greaves", F, "greaves", "9AA0A8", 0, 2, 0, 0, 3);
            B("quiet_steps", "Quiet Steps", F, "boots", "3A3550", 0, 1, 0, 1, 3, null, null, "dodge:4");
            B("swift_boots", "Swift Boots", F, "boots", "4A8AC8", 0, 0, 0, 2, 4);
            B("bone_greaves", "Bone Greaves", F, "greaves", "E0D6BC", 0, 2, 3, 0, 5);
            B("spurred_boots", "Spurred Boots", F, "boots", "8A3A3A", 1, 0, 0, 1, 6);
            B("windwalkers", "Windwalkers", F, "boots", "9FD8E8", 0, 0, 0, 3, 8);

            // ---------- rings ----------
            B("copper_ring", "Copper Ring", R, "ring", "C87A40", 1, 0, 0, 0);
            B("iron_band", "Iron Band", R, "ring", "9AA0A8", 0, 1, 0, 0);
            B("jade_ring", "Jade Ring", R, "ring", "4AB880", 0, 0, 5, 0);
            B("quick_ring", "Quicksilver Ring", R, "ring", "C8CCD8", 0, 0, 0, 1, 2);
            B("lucky_ring", "Lucky Ring", R, "coin_ring", "E8C040", 0, 0, 0, 0, 1, null, null, "gold:25");
            B("bloodstone", "Bloodstone", R, "ring", "B02030", 0, 0, 0, 0, 3, "Heal 2 after every won fight.", "bloodstone");
            B("greedy_ring", "Greedy Ring", R, "coin_ring", "D8A838", 0, 0, -10, 0, 4, null, null, "gold:50");
            B("ruby_ring", "Ruby Ring", R, "ring", "D83A4A", 2, 0, 0, 0, 5);
            B("sapphire_ring", "Sapphire Ring", R, "ring", "3A6AD8", 0, 2, 0, 0, 5);
            B("emerald_ring", "Emerald Ring", R, "ring", "3AB86A", 0, 0, 10, 0, 5);
            B("onyx_ring", "Onyx Ring", R, "ring", "2A2A34", 1, 0, 0, 1, 7);
            B("signet", "Royal Signet", R, "ring", "D8A838", 1, 1, 3, 0, 8);

            // ---------- daggers (Rogue) ----------
            B("rusty_dagger", "Rusty Dagger", D, "dagger", "B08060", 1, 0, 0, 1);
            B("shiv", "Shiv", D, "dagger", "9AA0A8", 1, 0, 0, 1, 1, null, null, "crit:5");
            B("dirk", "Dirk", D, "dagger", "B8BEC8", 2, 0, 0, 0, 2);
            B("stiletto", "Stiletto", D, "dagger", "D0D4DC", 1, 0, 0, 2, 2);
            B("kris", "Kris", D, "kris", "C8B070", 2, 0, 0, 1, 3);
            B("parrying_dagger", "Parrying Dagger", D, "dagger", "8A9AB0", 1, 1, 0, 0, 3);
            B("gilded_dagger", "Gilded Dagger", D, "dagger", "E8C040", 2, 0, 0, 0, 3, null, null, "gold:15");
            B("serpent_fang", "Serpent Fang", D, "kris", "5A8A3A", 2, 0, 0, 1, 4);
            B("bone_knife", "Bone Knife", D, "dagger", "E0D6BC", 2, 0, 0, 0, 4, null, null, "undead:20");
            B("kukri", "Kukri", D, "kris", "A0A6B0", 3, 0, 0, 0, 5);
            B("quickblade", "Quickblade", D, "dagger", "4A8AC8", 1, 0, 0, 3, 5);
            B("moon_blade", "Moon Blade", D, "kris", "B0C8F0", 3, 0, 0, 1, 6);
            B("assassin_blade", "Assassin's Blade", D, "dagger", "2A2A34", 3, 0, 0, 0, 7, null, null, "crit:8");
            B("shadow_edge", "Shadow Edge", D, "kris", "6A4AB0", 3, 0, 0, 2, 8);
            B("dragon_tooth", "Dragon Tooth", D, "dagger", "E8E0D0", 4, 0, 0, 1, 9);

            // ---------- two-handed (Barbarian) ----------
            B("lumber_axe", "Lumber Axe", T, "axe2", "8A6A4A", 4, 0, 0, -2);
            B("greataxe", "Greataxe", T, "axe2", "A0A6B0", 5, 0, 0, -2);
            B("spiked_club", "Spiked Club", T, "club", "7A5A3A", 4, 0, 0, -1);
            B("greatsword", "Greatsword", T, "sword2", "B8BEC8", 5, 0, 0, -1, 2);
            B("warpick", "War Pick", T, "maul", "8A8A90", 5, 0, 0, -2, 2);
            B("war_maul", "War Maul", T, "maul", "6A6A70", 6, 0, 0, -3, 3);
            B("halberd", "Halberd", T, "axe2", "9AA0A8", 5, 1, 0, -1, 3);
            B("bone_crusher", "Bone Crusher", T, "maul", "E0D6BC", 5, 0, 0, -2, 4, null, null, "undead:25");
            B("executioner", "Executioner's Axe", T, "axe2", "5A2A2A", 6, 0, 0, -2, 5, null, null, "crit:5");
            B("berserker_axe", "Berserker Axe", T, "axe2", "B04A2A", 5, 0, 0, -1, 5, null, null, "life:5");
            B("claymore", "Claymore", T, "sword2", "C8CCD8", 6, 0, 0, -1, 6);
            B("titan_hammer", "Titan Hammer", T, "maul", "9AA0A8", 7, 0, 0, -3, 7);
            B("flamberge", "Flamberge", T, "sword2", "D8703A", 7, 0, 0, -1, 8);
            B("dragon_cleaver", "Dragon Cleaver", T, "axe2", "B02030", 7, 0, 0, -2, 9);
            B("doom_axe", "Doom Axe", T, "axe2", "3A2A4A", 8, 0, 0, -3, 10);

            // ---------- holy books (Cleric main hand) ----------
            B("worn_psalter", "Worn Psalter", K, "book", "8A5A34", 2, 0, 0, 0, 1, null, null, "undead:25");
            B("prayer_book", "Prayer Book", K, "book", "6A3A2A", 2, 0, 3, 0);
            B("missal", "Missal", K, "book", "3A4A8A", 2, 1, 4, 0, 2);
            B("holy_codex", "Holy Codex", K, "book", "E8E0D0", 3, 0, 0, 0, 3, "Double damage to undead.", "holy");
            B("litany", "Litany of Mending", K, "book", "4AB880", 3, 0, 0, 0, 3, null, null, "heal:20");
            B("hymnal", "Hymnal", K, "book", "C8902E", 3, 0, 3, 0, 3);
            B("book_of_saints", "Book of Saints", K, "book", "D8C890", 3, 1, 0, 0, 4);
            B("sermon", "Sermon of Swiftness", K, "book", "4A8AC8", 3, 0, 0, 1, 4);
            B("tome_of_light", "Tome of Light", K, "book", "F0E0A0", 4, 0, 0, 0, 5);
            B("chronicle", "Chronicle of Martyrs", K, "book", "8A3A3A", 4, 0, 5, 0, 6);
            B("grimoire_dawn", "Grimoire of Dawn", K, "book", "E8A040", 5, 0, 0, 0, 7);
            B("wrath_scripture", "Scripture of Wrath", K, "book", "B02030", 6, 0, 0, 0, 9);

            // ---------- relics (Cleric off hand) ----------
            B("wooden_icon", "Wooden Icon", Q, "icon", "8A6A4A", 0, 0, 3, 0);
            B("holy_symbol", "Holy Symbol", Q, "symbol", "D8C890", 0, 1, 2, 0);
            B("censer", "Censer", Q, "censer", "9A8A6A", 1, 0, 2, 0, 2);
            B("prayer_beads", "Prayer Beads", Q, "beads", "8A3A3A", 0, 0, 3, 1, 2);
            B("reliquary", "Reliquary", Q, "reliquary", "D8A838", 0, 2, 0, 0, 3);
            B("chalice", "Blessed Chalice", Q, "chalice", "E8C040", 0, 0, 6, 0, 3, null, null, "heal:15");
            B("saints_bone", "Saint's Bone", Q, "bone", "E0D6BC", 1, 0, 0, 0, 4, null, null, "undead:20");
            B("sun_disc", "Sun Disc", Q, "symbol", "F0C040", 2, 0, 0, 0, 5);
            B("angel_feather", "Angel Feather", Q, "feather", "F0F0FF", 0, 0, 0, 1, 5, null, null, "dodge:5");
            B("crystal_orb", "Crystal Orb", Q, "orb", "8FD8FF", 1, 1, 4, 0, 6);
            B("ark_fragment", "Ark Fragment", Q, "reliquary", "C8A060", 0, 2, 6, 0, 7);
            B("halo_shard", "Halo Shard", Q, "symbol", "FFF0A0", 2, 1, 0, 0, 8);

            // ---------- legendaries ----------
            L(B("vampire_fang", "Vampire Fang", R, "fang", "E8E0D0", 0, 0, 0, 0, 1, "Heal 25% of the damage you deal.", null, "life:25"), "gear:vampire_fang");
            L(B("warden_crown", "Crown of the Warden", H, "crown", "E0D6BC", 0, 4, 0, 0, 1, "A skeleton ally fights beside you (2 damage a round).", "ally"), "gear:warden_crown");
            L(B("vipers_kiss", "Viper's Kiss", D, "kris", "6ACF3A", 3, 0, 0, 2, 3, "Poisoned edge: +2 damage on every hit.", "venom"));
            L(B("earthsplitter", "Earthsplitter", T, "maul", "B08A4A", 7, 0, 0, -2, 3, "Your first hit in each fight does triple damage.", "firstblow"));
            L(B("tome_of_dawn", "Tome of Dawn", K, "book", "FFD870", 4, 0, 0, 0, 3, "Heal 4 at the start of every fight.", "dawn"));
            L(B("phoenix_feather", "Phoenix Feather", Q, "feather", "FF7A2A", 0, 0, 6, 0, 3, "Once per run, rise again with 30% HP.", "phoenix"));
            L(B("sevenleague", "Seven-League Boots", F, "boots", "9F7AE8", 0, 0, 0, 3, 3, null, null, "dodge:12"));
            L(B("rage_gauntlets", "Gauntlets of Rage", G, "gauntlets", "D83A2A", 2, 0, 0, 0, 3, "+1 ATK for every round a fight lasts.", "rage"));
            L(B("dragonheart", "Dragonheart Plate", C, "plate", "B02030", 0, 4, 12, -1, 3, null, null, "tres:50"));

            // ---------- sets ----------
            Set("warden", "Bone Warden", "+3 DEF", "A skeleton ally fights beside you",
                B("warden_helm", "Warden's Helm", H, "horned", "E0D6BC", 0, 2, 3, 0, 4),
                B("warden_plate", "Warden's Plate", C, "plate", "E0D6BC", 0, 3, 5, -1, 4),
                B("warden_grips", "Warden's Grips", G, "gauntlets", "E0D6BC", 1, 1, 0, 0, 4),
                B("warden_greaves", "Warden's Greaves", F, "greaves", "E0D6BC", 0, 1, 0, 1, 4));
            Set("lich", "Lich Lord", "+10% lifesteal", "Drain 2 HP from every foe each round",
                B("lich_hood", "Lich Hood", H, "hood", "7A4AC8", 1, 0, 3, 0, 4),
                B("lich_shroud", "Shroud of the Lich", C, "robe", "7A4AC8", 0, 2, 6, 0, 4),
                B("soul_ring", "Soul Ring", R, "ring", "9F7AE8", 1, 0, 0, 0, 4, null, null, "life:5"),
                B("grave_walkers", "Grave Walkers", F, "boots", "7A4AC8", 0, 0, 0, 1, 4, null, null, "dodge:5"));
        }

        static void Set(string id, string name, string two, string four, params ItemBase[] pieces)
        {
            var ids = new string[pieces.Length];
            for (int i = 0; i < pieces.Length; i++) { pieces[i].set = id; ids[i] = pieces[i].id; }
            Sets[id] = new SetDef { id = id, name = name, two = two, four = four, pieces = ids };
        }

        // ---------------------------------------------------------------- who can use what
        /// <summary>The class an item belongs to, or null if any hero can wear it.</summary>
        public static string ClassOf(ItemSlot s)
        {
            switch (s)
            {
                case ItemSlot.Dagger: return "rogue";
                case ItemSlot.TwoHand: return "barbarian";
                case ItemSlot.Book: case ItemSlot.Relic: return "cleric";
            }
            return null;
        }

        public static bool CanUse(ItemBase b, string hero) { var c = ClassOf(b.slot); return c == null || c == hero; }

        /// <summary>Equipment slots this item can go in, for this hero.</summary>
        public static EqSlot[] SlotsFor(ItemBase b)
        {
            switch (b.slot)
            {
                case ItemSlot.Head: return new[] { EqSlot.Head };
                case ItemSlot.Chest: return new[] { EqSlot.Chest };
                case ItemSlot.Gloves: return new[] { EqSlot.Gloves };
                case ItemSlot.Boots: return new[] { EqSlot.Boots };
                case ItemSlot.Ring: return new[] { EqSlot.Ring1, EqSlot.Ring2 };
                case ItemSlot.Dagger: return new[] { EqSlot.Main, EqSlot.Off };
                case ItemSlot.TwoHand: case ItemSlot.Book: return new[] { EqSlot.Main };
                case ItemSlot.Relic: return new[] { EqSlot.Off };
            }
            return new EqSlot[0];
        }

        /// <summary>What goes in each hand for this hero (null = slot not used).</summary>
        public static string HandLabel(string hero, EqSlot s)
        {
            if (s == EqSlot.Main) return hero == "barbarian" ? "Two-hander" : hero == "cleric" ? "Holy book" : "Dagger";
            if (s == EqSlot.Off) return hero == "barbarian" ? null : hero == "cleric" ? "Relic" : "Dagger";
            return null;
        }

        public static string SlotName(EqSlot s)
        {
            switch (s) { case EqSlot.Ring1: case EqSlot.Ring2: return "Ring"; case EqSlot.Main: return "Main hand"; case EqSlot.Off: return "Off hand"; }
            return s.ToString();
        }

        // ---------------------------------------------------------------- numbers
        public static float LevelMul(int lv) => 1f + 0.1f * (Mathf.Max(1, lv) - 1);
        static readonly float[] RarMul = { 1f, 1.1f, 1.25f, 1.4f, 1.6f, 1.35f };
        static readonly int[] Extras = { 0, 1, 2, 3, 2, 1 };   // random extras per rarity (legendaries and sets also have their own rules)
        public const int MaxUpgrade = 5;

        static int Scale(int v, float k)
        {
            if (v == 0) return 0;
            int s = Mathf.RoundToInt(v * k);
            return v > 0 ? Mathf.Max(1, s) : Mathf.Min(-1, Mathf.RoundToInt(v * Mathf.Sqrt(k)));
        }

        /// <summary>Everything the item adds to the hero.</summary>
        public static Stats StatsOf(Item it)
        {
            var s = new Stats();
            var b = it?.B;
            if (b == null) return s;
            float k = LevelMul(it.lv) * RarMul[Mathf.Clamp(it.r, 0, 5)];
            s.atk = Scale(b.atk, k); s.def = Scale(b.def, k); s.hp = Scale(b.hp, k); s.spd = b.spd;   // speed never scales
            if (b.fixedAx != null) foreach (var a in b.fixedAx) Apply(s, a);
            foreach (var a in it.ax) Apply(s, a);
            // blacksmith upgrades: +1 to the item's main stat per level
            if (it.up > 0)
            {
                switch (b.slot)
                {
                    case ItemSlot.Dagger: case ItemSlot.TwoHand: case ItemSlot.Book: case ItemSlot.Gloves: s.atk += it.up; break;
                    case ItemSlot.Head: case ItemSlot.Chest: case ItemSlot.Boots: s.def += it.up; break;
                    default: s.hp += it.up * 3; break;
                }
            }
            return s;
        }

        static void Apply(Stats s, string ax)
        {
            int c = ax.IndexOf(':');
            if (c <= 0) return;
            if (int.TryParse(ax.Substring(c + 1), out int v)) s.Add(ax.Substring(0, c), v);
        }

        static readonly Dictionary<ItemSlot, string[]> AffixPool = new Dictionary<ItemSlot, string[]>
        {
            { ItemSlot.Head, new[] { "def", "hp", "spd", "crit", "dodge", "gold", "pres", "tres", "heal" } },
            { ItemSlot.Chest, new[] { "def", "hp", "hp", "dodge", "thorns", "pres", "tres", "heal" } },
            { ItemSlot.Gloves, new[] { "atk", "atk", "def", "crit", "life", "thorns", "gold" } },
            { ItemSlot.Boots, new[] { "spd", "def", "hp", "dodge", "dodge", "tres", "gold" } },
            { ItemSlot.Ring, new[] { "atk", "def", "hp", "spd", "crit", "life", "gold", "undead", "pres" } },
            { ItemSlot.Dagger, new[] { "atk", "spd", "crit", "crit", "life", "undead", "gold" } },
            { ItemSlot.TwoHand, new[] { "atk", "atk", "crit", "life", "thorns", "undead" } },
            { ItemSlot.Book, new[] { "atk", "undead", "undead", "heal", "crit", "hp" } },
            { ItemSlot.Relic, new[] { "hp", "def", "heal", "heal", "dodge", "thorns", "pres", "tres" } },
        };

        public static int AffixValue(string k, int lv, System.Random rng)
        {
            float v;
            switch (k)
            {
                case "atk": v = 1 + lv / 4f; break;
                case "def": v = 1 + lv / 5f; break;
                case "hp": v = 3 + lv; break;
                case "spd": v = 1 + lv / 7f; break;
                case "crit": v = 3 + lv / 2f; break;
                case "dodge": v = 2 + lv / 3f; break;
                case "life": v = 3 + lv / 3f; break;
                case "thorns": v = 1 + lv / 3f; break;
                case "gold": v = 8 + 2 * lv; break;
                case "undead": v = 10 + 3 * lv; break;
                default: v = 15 + 3 * lv; break;   // pres, tres
            }
            if (k == "heal") v = 10 + 2 * lv;
            float roll = 0.8f + (float)rng.NextDouble() * 0.4f;
            return Mathf.Max(1, Mathf.FloorToInt(v * roll));
        }

        /// <summary>Picks a fresh extra for this item (not one it already has).</summary>
        public static string RollAffix(Item it, System.Random rng, string avoid = null)
        {
            var pool = AffixPool[it.B.slot];
            for (int t = 0; t < 12; t++)
            {
                var k = pool[rng.Next(pool.Length)];
                if (k == avoid) continue;
                bool has = false;
                foreach (var a in it.ax) if (a.StartsWith(k + ":")) has = true;
                if (!has) return k + ":" + AffixValue(k, it.lv, rng);
            }
            return "hp:" + AffixValue("hp", it.lv, rng);
        }

        static int ItemLevel(RunState run, System.Random rng) => Mathf.Clamp(run.floor + run.asc / 2 + rng.Next(0, 2), 1, 20);

        static Rarity RollRarity(System.Random rng, int minR, int maxR, int floor)
        {
            int r = minR;
            float up = 0.3f + floor * 0.02f;
            while (r < maxR && rng.NextDouble() < up) r++;
            return (Rarity)r;
        }

        /// <summary>A random item the current hero can use. minR/maxR: 0 common .. 4 legendary.</summary>
        public static Item Roll(RunState run, Meta meta, System.Random rng, int minR, int maxR, ItemSlot? only = null)
        {
            var rar = RollRarity(rng, minR, maxR, run.floor);
            int lv = ItemLevel(run, rng);
            var pool = new List<ItemBase>();
            if (rar == Rarity.Legendary)
            {
                foreach (var b in List)
                    if (b.legendary && CanUse(b, run.hero) && (b.unlock == null || meta == null || meta.Has(b.unlock)) && (only == null || b.slot == only)) pool.Add(b);
                if (pool.Count == 0) rar = Rarity.Epic;
            }
            if (pool.Count == 0)
                foreach (var b in List)
                    if (!b.legendary && b.set == null && CanUse(b, run.hero) && b.minFloor <= run.floor + 1 && (only == null || b.slot == only)) pool.Add(b);
            if (pool.Count == 0) foreach (var b in List) if (!b.legendary && b.set == null && CanUse(b, run.hero)) pool.Add(b);
            // newer bases (closer to this floor) turn up more often than starter junk
            ItemBase pick = pool[rng.Next(pool.Count)];
            if (pool.Count > 3 && rng.NextDouble() < 0.5)
            {
                var deep = pool.FindAll(b => b.minFloor >= run.floor - 3);
                if (deep.Count > 0) pick = deep[rng.Next(deep.Count)];
            }
            return Make(pick, rar, lv, rng);
        }

        public static Item Make(ItemBase b, Rarity rar, int lv, System.Random rng)
        {
            if (b.legendary) rar = Rarity.Legendary;
            if (b.set != null) rar = Rarity.Set;
            var it = new Item { b = b.id, r = (int)rar, lv = lv };
            int n = Extras[(int)rar];
            for (int i = 0; i < n; i++) it.ax.Add(RollAffix(it, rng));
            return it;
        }

        /// <summary>A piece of the given set the hero doesn't have yet (or any piece).</summary>
        public static Item RollSet(RunState run, string setId, System.Random rng)
        {
            var set = Sets[setId];
            var missing = new List<string>();
            foreach (var p in set.pieces) if (!run.Owns(p)) missing.Add(p);
            var from = missing.Count > 0 ? missing : new List<string>(set.pieces);
            var b = Base(from[rng.Next(from.Count)]);
            return Make(b, Rarity.Set, ItemLevel(run, rng), rng);
        }

        // ---------------------------------------------------------------- names, colours, prices
        static readonly Dictionary<string, string> Suffix = new Dictionary<string, string>
        {
            { "atk", "of Fury" }, { "def", "of the Turtle" }, { "hp", "of the Bear" }, { "spd", "of the Fox" }, { "crit", "of Precision" },
            { "dodge", "of Shadows" }, { "life", "of the Leech" }, { "thorns", "of Thorns" }, { "gold", "of Greed" }, { "undead", "of Sanctity" },
            { "pres", "of the Antidote" }, { "tres", "of Caution" }, { "heal", "of Mending" },
        };

        public static string Name(Item it)
        {
            var b = it?.B;
            if (b == null) return "";
            string n = b.name;
            if ((it.R == Rarity.Magic || it.R == Rarity.Rare || it.R == Rarity.Epic) && it.ax.Count > 0)
            {
                var k = it.ax[0].Substring(0, it.ax[0].IndexOf(':'));
                if (Suffix.TryGetValue(k, out var sfx)) n += " " + sfx;
            }
            if (it.up > 0) n += " +" + it.up;
            return n;
        }

        public static string RarityName(Rarity r) => r == Rarity.Set ? "Set" : r.ToString();

        public static Color RarityColor(Rarity r)
        {
            switch (r)
            {
                case Rarity.Magic: return Pal.H("5FD07A");
                case Rarity.Rare: return Pal.H("5A9CF0");
                case Rarity.Epic: return Pal.H("B070F0");
                case Rarity.Legendary: return Pal.H("F0A830");
                case Rarity.Set: return Pal.H("3FE0C8");
            }
            return Pal.H("B8B0A8");
        }

        static readonly int[] RarPrice = { 10, 16, 26, 40, 70, 50 };
        public static int Price(Item it) => Mathf.RoundToInt(RarPrice[Mathf.Clamp(it.r, 0, 5)] * (1f + 0.12f * (it.lv - 1)));

        static readonly int[] RarShards = { 1, 2, 4, 7, 12, 8 };
        public static int Shards(Item it) => RarShards[Mathf.Clamp(it.r, 0, 5)] + it.up;

        public static int UpgradeCost(Item it) => Mathf.RoundToInt((10 + 6 * it.up) * (1f + 0.25f * Mathf.Min(it.r, 4)) * (1f + 0.05f * it.lv));
        public static int RerollCost(Item it) => 3 + Mathf.Min(it.r, 4) * 2;

        /// <summary>The lines of an item card: stats, extras, special rule, set bonus.</summary>
        public static List<string> Lines(Item it)
        {
            var lines = new List<string>();
            var s = StatsOf(it);
            foreach (var k in Stats.Keys) { int v = s.Get(k); if (v != 0) lines.Add(Stats.Label(k, v)); }
            var b = it.B;
            if (b?.text != null) lines.Add(b.text);
            return lines;
        }
    }
}
