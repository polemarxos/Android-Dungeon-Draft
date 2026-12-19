using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDraft
{
    /// <summary>What kind of item a base is (decides which equipment slot it can go in).</summary>
    public enum ItemSlot { Head, Chest, Gloves, Boots, Ring, Dagger, TwoHand, Book, Relic, Necklace, OneHand, Shield, Staff }

    /// <summary>The hero's 9 equipment slots (Neck was added last so older indices stay put).</summary>
    public enum EqSlot { Head, Chest, Gloves, Boots, Ring1, Ring2, Main, Off, Neck }

    /// <summary>Armour weight: who can wear a head/chest/gloves/boots piece. None = anyone (rings, necklaces, some legendaries).</summary>
    public enum Weight { None, Light, Heavy, Robe }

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
        public Weight weight;        // armour weight (head, chest, gloves, boots)
        public int tier;             // 0.. within its family (for starting gear and sorting)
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

        // ---------------------------------------------------------------- the catalogue (built from tier tables)
        static readonly string[] LightMat = { "Ragged", "Leather", "Studded", "Hardened", "Boiled", "Ranger's", "Scout's", "Wolfhide", "Shadow", "Duskstalker", "Drakeskin", "Wyvernhide", "Phantom", "Eclipse", "Abyssal" };
        static readonly string[] HeavyMat = { "Rusty", "Iron", "Bronze", "Steel", "Chain", "Banded", "Knight's", "Vanguard", "Crusader's", "Gilded", "Mithril", "Runeforged", "Dragonbone", "Celestial", "Godforged" };
        static readonly string[] RobeMat = { "Linen", "Woolen", "Acolyte's", "Novice's", "Silk", "Scholar's", "Sage's", "Mystic", "Arcane", "Astral", "Starweave", "Seraph's", "Voidsilk", "Archon's", "Eternal" };
        static readonly string[] MetalMat = { "Rusty", "Iron", "Bronze", "Steel", "Fine", "Tempered", "Masterwork", "Silver", "Runed", "Obsidian", "Mithril", "Dragonbone", "Starmetal", "Celestial", "Godslayer" };
        static readonly string[] WoodMat = { "Worn", "Oak", "Ashwood", "Bound", "Gilded", "Scholar's", "Runic", "Ivory", "Moonlit", "Sunforged", "Astral", "Ancient", "Seraphic", "Voidtouched", "Eternal" };

        static readonly string[] LightCol = { "7A6A50", "8A5A34", "7A5030", "6A4A2A", "9A6A3A", "4E6A3A", "5A6A4A", "8A8070", "3A3550", "2E2A40", "8A3A2A", "4A6A5A", "6A6A9A", "2A2A34", "4A2A6A" };
        static readonly string[] HeavyCol = { "8A6A50", "9AA0A8", "B08A4A", "B8BEC8", "A0A6B0", "8A9AB0", "C0C6D0", "7A8AA0", "D8D0B8", "D8A838", "C8E0F0", "6A9AD8", "E0D6BC", "F0E8B0", "FFD870" };
        static readonly string[] RobeCol = { "C8B898", "A89070", "8A3A3A", "6A4A8A", "C8C0E0", "3A4A8A", "4A7A5A", "6A3A8A", "3A6AC8", "2A4AA0", "8A6AE0", "F0E0B0", "3A2A4A", "B03A8A", "F0F0FF" };
        static readonly string[] MetalCol = { "B08060", "9AA0A8", "B08A4A", "B8BEC8", "C8CCD8", "A0A6B0", "D0D4DC", "E0E4EC", "8FB8E8", "3A3550", "C8E0F0", "E0D6BC", "9F7AE8", "FFF0A0", "D83A2A" };
        static readonly string[] WoodCol = { "8A5A34", "9A7A4A", "B09060", "6A3A2A", "D8A838", "3A4A8A", "4A7A5A", "E8E0D0", "8FB8E8", "F0A040", "6A6AE0", "A08A6A", "FFF0C0", "5A2A7A", "F0F0FF" };

        static int MinFloor(int t) => 1 + t * 3 / 2;          // tier 14 from floor 22 (30-floor run)
        static float TierMul(int t) => 1f + 0.13f * t;
        static int Tv(int v, int t) => v == 0 ? 0 : v > 0 ? Mathf.Max(1, Mathf.RoundToInt(v * TierMul(t))) : v;

        /// <summary>A fixed extra that grows with the tier.</summary>
        static string Fx(string k, int t)
        {
            int v;
            switch (k)
            {
                case "crit": case "dodge": v = 2 + t / 2; break;
                case "life": v = 2 + t / 3; break;
                case "thorns": v = 1 + t / 3; break;
                case "atk": case "def": case "spd": v = 1 + t / 6; break;
                case "hp": v = 3 + t; break;
                default: v = 8 + 3 * t; break;   // tres, heal, pres, undead, gold
            }
            return k + ":" + v;
        }

        static ItemBase T(string id, string name, ItemSlot slot, Weight w, int t, string icon, string color, int atk, int def, int hp, int spd, params string[] ax)
        {
            var b = B(id, name, slot, icon, color, Tv(atk, t), Tv(def, t), Tv(hp, t), spd + (spd > 0 && t >= 9 ? 1 : 0), MinFloor(t), null, null, ax);
            b.weight = w; b.tier = t;
            return b;
        }

        public static void Init()
        {
            if (List.Count > 0) return;
            const ItemSlot H = ItemSlot.Head, C = ItemSlot.Chest, G = ItemSlot.Gloves, F = ItemSlot.Boots, R = ItemSlot.Ring, N = ItemSlot.Necklace,
                D = ItemSlot.Dagger, O = ItemSlot.OneHand, S = ItemSlot.Shield, T2 = ItemSlot.TwoHand, ST = ItemSlot.Staff, K = ItemSlot.Book, Q = ItemSlot.Relic;

            for (int t = 0; t < 15; t++)
            {
                bool odd = t % 2 == 1, sig = t % 3 == 2;
                // ---------- light armour (Rogue, Barbarian) ----------
                string lm = LightMat[t], lc = LightCol[t];
                T("light_head_" + t, lm + (odd ? " Hood" : " Cap"), H, Weight.Light, t, odd ? "hood" : "cap", lc, 0, 1, 2, 0, sig ? new[] { Fx("crit", t) } : new string[0]);
                T("light_chest_" + t, lm + (odd ? " Vest" : " Jerkin"), C, Weight.Light, t, odd ? "vest" : "tunic", lc, 0, 1, 5, 0, sig ? new[] { Fx("dodge", t) } : new string[0]);
                T("light_gloves_" + t, lm + " Gloves", G, Weight.Light, t, "gloves", lc, odd ? 1 : 0, odd ? 0 : 1, 0, 0, sig ? new[] { Fx("crit", t) } : new string[0]);
                T("light_boots_" + t, lm + " Boots", F, Weight.Light, t, "boots", lc, 0, 0, odd ? 2 : 0, 1, sig ? new[] { Fx("dodge", t) } : new string[0]);
                // ---------- heavy armour (Paladin) ----------
                string hm = HeavyMat[t], hc = HeavyCol[t];
                T("heavy_head_" + t, hm + (odd ? " Great Helm" : " Helm"), H, Weight.Heavy, t, odd ? "horned" : "helm", hc, 0, 2, 2, 0, sig ? new[] { Fx("thorns", t) } : new string[0]);
                T("heavy_chest_" + t, hm + (t >= 6 ? " Plate" : " Mail"), C, Weight.Heavy, t, t >= 6 ? "plate" : "mail", hc, 0, 3, 4, -1, sig ? new[] { Fx("tres", t) } : new string[0]);
                T("heavy_gloves_" + t, hm + " Gauntlets", G, Weight.Heavy, t, "gauntlets", hc, odd ? 1 : 0, 2, 0, 0, sig ? new[] { Fx("thorns", t) } : new string[0]);
                T("heavy_boots_" + t, hm + " Greaves", F, Weight.Heavy, t, "greaves", hc, 0, 2, odd ? 2 : 0, 0, sig ? new[] { Fx("tres", t) } : new string[0]);
                // ---------- robes (Cleric, Wizard) ----------
                string rm = RobeMat[t], rc = RobeCol[t];
                T("robe_head_" + t, rm + (odd ? " Circlet" : " Hat"), H, Weight.Robe, t, odd ? "circlet" : "hat", rc, 0, 0, 4, 0, sig ? new[] { Fx("heal", t) } : new string[0]);
                T("robe_chest_" + t, rm + " Robe", C, Weight.Robe, t, "robe", rc, 0, 1, 8, 0, sig ? new[] { Fx("pres", t) } : new string[0]);
                T("robe_gloves_" + t, rm + " Wraps", G, Weight.Robe, t, "wraps", rc, odd ? 1 : 0, 0, 2, 0, new[] { Fx("heal", t) });
                T("robe_boots_" + t, rm + " Sandals", F, Weight.Robe, t, "boots", rc, 0, 0, 3, 1, sig ? new[] { Fx("dodge", t) } : new string[0]);

                // ---------- weapons ----------
                string mm = MetalMat[t], mc = MetalCol[t], wm = WoodMat[t], wc = WoodCol[t];
                T("dagger_" + t, mm + " Dagger", D, Weight.None, t, "dagger", mc, 1, 0, 0, 1);
                T("kris_" + t, mm + " Kris", D, Weight.None, t, "kris", mc, 2, 0, 0, 0, sig ? new[] { Fx("crit", t) } : new string[0]);
                T("sword_" + t, mm + " Sword", O, Weight.None, t, "sword1", mc, 2, 0, 0, 0);
                T("broadsword_" + t, mm + " Broadsword", O, Weight.None, t, "sword1", mc, 3, 0, 0, -1, sig ? new[] { Fx("crit", t) } : new string[0]);
                T("mace_" + t, mm + " Mace", O, Weight.None, t, "mace", mc, 2, 0, 0, 0, Fx("undead", t));
                T("morningstar_" + t, mm + " Morning Star", O, Weight.None, t, "mace", mc, 3, 0, 0, -1, sig ? new[] { Fx("thorns", t) } : new string[0]);
                T("hatchet_" + t, mm + " Hatchet", O, Weight.None, t, "axe1", mc, 2, 0, 0, 0, sig ? new[] { Fx("life", t) } : new string[0]);
                T("waraxe_" + t, mm + " War Axe", O, Weight.None, t, "axe1", mc, 3, 0, 0, -1);
                T("buckler_" + t, mm + " Buckler", S, Weight.None, t, "buckler", mc, 0, 1, 0, 0, Fx("dodge", t));
                T("kite_" + t, mm + " Kite Shield", S, Weight.None, t, "kite", mc, 0, 2, 3, 0, sig ? new[] { Fx("thorns", t) } : new string[0]);
                T("greatsword_" + t, mm + " Greatsword", T2, Weight.None, t, "sword2", mc, 5, 0, 0, -1);
                T("greataxe_" + t, mm + " Greataxe", T2, Weight.None, t, "axe2", mc, 5, 0, 0, -2, Fx("crit", t));
                T("maul_" + t, mm + " Maul", T2, Weight.None, t, "maul", mc, 6, 0, 0, -2, sig ? new[] { Fx("undead", t) } : new string[0]);
                T("staff_" + t, wm + " Staff", ST, Weight.None, t, "staff", wc, 3, 0, 3, 0);
                T("rod_" + t, wm + " Rod", ST, Weight.None, t, "rod", wc, 4, 0, 0, 0, sig ? new[] { Fx("crit", t) } : new string[0]);
                T("tome_" + t, wm + " Tome", K, Weight.None, t, "book", wc, 2, 0, 2, 0, Fx("undead", t));
                T("grimoire_" + t, wm + " Grimoire", K, Weight.None, t, "book", wc, 3, 0, 0, 0, sig ? new[] { Fx("crit", t) } : new string[0]);
                T("icon_" + t, wm + " Icon", Q, Weight.None, t, "icon", wc, 0, 0, 3, 0, Fx("heal", t));
                T("talisman_" + t, wm + " Talisman", Q, Weight.None, t, "symbol", wc, 0, 1, 1, 0, sig ? new[] { Fx("dodge", t) } : new string[0]);
            }

            // ---------- rings: metal tier x gem ----------
            string[] metals = { "Copper", "Silver", "Gold", "Platinum" };
            int[] metalTier = { 0, 4, 8, 12 };
            string[] metalCol = { "C87A40", "C8CCD8", "D8B048", "E0E8F0" };
            (string gem, string col, string stat)[] gems =
            {
                ("Ruby", "D83A4A", "atk"), ("Sapphire", "3A6AD8", "def"), ("Emerald", "3AB86A", "hp"), ("Topaz", "E8B040", "spd"), ("Amethyst", "9A4AD8", "undead"),
                ("Onyx", "2A2A34", "crit"), ("Opal", "C8E8F0", "dodge"), ("Diamond", "F0F8FF", "def"), ("Pearl", "F0E8E0", "heal"), ("Jade", "4AB880", "gold"),
            };
            for (int m = 0; m < 4; m++)
                foreach (var g in gems)
                {
                    int t = metalTier[m];
                    string id = metals[m].ToLowerInvariant() + "_" + g.gem.ToLowerInvariant() + "_ring";
                    if (g.stat == "atk" || g.stat == "def" || g.stat == "hp")
                        T(id, metals[m] + " " + g.gem + " Ring", R, Weight.None, t, "ring", g.col, g.stat == "atk" ? 1 : 0, g.stat == "def" ? 1 : 0, g.stat == "hp" ? 5 : 0, 0, g.gem == "Diamond" ? new[] { Fx("atk", t) } : new string[0]);
                    else T(id, metals[m] + " " + g.gem + " Ring", R, Weight.None, t, "ring", g.col, 0, 0, 0, g.stat == "spd" ? 1 : 0, g.stat == "spd" ? new string[0] : new[] { Fx(g.stat, t) });
                }

            // ---------- necklaces: metal tier x charm ----------
            string[] nMetals = { "Copper", "Silver", "Golden" };
            int[] nTier = { 0, 5, 10 };
            (string charm, string col, string a, string b)[] charms =
            {
                ("Wolf Fang", "E8E0D0", "atk", null), ("Owl Feather", "B8A890", "dodge", null), ("Sun", "F0C040", "undead", null), ("Moon", "C8D8F0", "heal", null),
                ("Star", "FFF0A0", "crit", null), ("Skull", "E0D6BC", "life", null), ("Heart", "D83A4A", "hp", null), ("Eye", "4AB8E8", "gold", null),
                ("Serpent", "5A8A3A", "pres", null), ("Lion", "D8A838", "def", "hp"),
            };
            for (int m = 0; m < 3; m++)
                foreach (var c in charms)
                {
                    int t = nTier[m];
                    string id = "neck_" + nMetals[m].ToLowerInvariant() + "_" + c.charm.ToLowerInvariant().Replace(' ', '_');
                    var ax = new List<string> { Fx(c.a, t) };
                    if (c.b != null) ax.Add(Fx(c.b, t));
                    T(id, nMetals[m] + " " + c.charm + " Pendant", N, Weight.None, t, "pendant", c.col, 0, 0, 0, 0, ax.ToArray());
                }

            // ---------- special items (useful rules, not legendary) ----------
            Sp(B("lockpick_gloves", "Lockpick Gloves", G, "gloves", "5A4A3A", 0, 0, 0, 1, 1, "Vault and Relic traps don't trigger.", "lockpick"), Weight.Light);
            B("lantern_pendant", "Lantern Pendant", N, "pendant", "FFD86A", 0, 0, 2, 0, 1, "Cancels Darkness. You see through Mimics.", "lantern");
            B("feather_charm", "Feather Charm", N, "feather", "F0F0FF", 0, 0, 0, 1, 2, "Pits and Collapsing Bridges never hurt.", "feather");
            B("toadstone_ring", "Toadstone Ring", R, "ring", "5A8A3A", 0, 0, 3, 0, 2, "Immune to poison.", "antivenom");
            B("bloodstone", "Bloodstone", R, "ring", "B02030", 0, 0, 0, 0, 3, "Heal 2 after every won fight.", "bloodstone");
            B("lucky_ring", "Lucky Ring", R, "coin_ring", "E8C040", 0, 0, 0, 0, 1, null, null, "gold:25");
            B("greedy_ring", "Greedy Ring", R, "coin_ring", "D8A838", 0, 0, -10, 0, 4, null, null, "gold:50");
            B("holy_codex", "Holy Codex", K, "book", "E8E0D0", 3, 0, 0, 0, 3, "Double damage to undead.", "holy");

            // ---------- legendaries ----------
            L(B("vampire_fang", "Vampire Fang", R, "fang", "E8E0D0", 0, 0, 0, 0, 1, "Heal 25% of the damage you deal.", null, "life:25"), "gear:vampire_fang");
            L(B("warden_crown", "Crown of the Warden", H, "crown", "E0D6BC", 0, 4, 0, 0, 1, "A skeleton ally fights beside you (2 damage a round).", "ally"), "gear:warden_crown");
            L(B("vipers_kiss", "Viper's Kiss", D, "kris", "6ACF3A", 3, 0, 0, 2, 3, "Poisoned edge: +2 damage on every hit.", "venom"));
            L(B("twinfang", "Twinfang", D, "dagger", "C8E0F0", 3, 0, 0, 2, 3, null, null, "crit:15"));
            L(B("earthsplitter", "Earthsplitter", T2, "maul", "B08A4A", 7, 0, 0, -2, 3, "Your first hit in each fight does triple damage.", "firstblow"));
            L(B("bloodthirster", "Bloodthirster", T2, "axe2", "B02030", 7, 0, 0, -1, 3, null, null, "life:20"));
            L(B("oathkeeper", "Oathkeeper", O, "sword1", "F0E8B0", 4, 1, 0, 0, 3, "Heal 3 every time you slay a foe.", "killheal"));
            L(B("skullsplitter", "Skullsplitter", O, "axe1", "8A3A2A", 5, 0, 0, 0, 3, "Your first hit in each fight does triple damage.", "firstblow"));
            L(B("dawnhammer", "Dawnhammer", O, "mace", "FFD870", 4, 0, 0, 0, 3, "Double damage to undead.", "holy"));
            L(B("aegis_dawn", "Aegis of Dawn", S, "kite", "FFE8A0", 0, 4, 6, 0, 3, null, null, "thorns:5", "dodge:6"));
            L(B("staff_storms", "Staff of Storms", ST, "staff", "6AB8FF", 6, 0, 0, 0, 3, "Every hit also strikes the next foe for half damage.", "chain"));
            L(B("tome_of_dawn", "Tome of Dawn", K, "book", "FFD870", 4, 0, 0, 0, 3, "Heal 4 at the start of every fight.", "dawn"));
            L(B("void_grimoire", "Grimoire of the Void", K, "book", "5A2A7A", 4, 0, 0, 0, 3, null, null, "crit:15", "life:10"));
            L(B("phoenix_feather", "Phoenix Feather", Q, "feather", "FF7A2A", 0, 0, 6, 0, 3, "Once per run, rise again with 30% HP.", "phoenix"));
            L(B("archmage_focus", "Archmage's Focus", Q, "orb", "8FD8FF", 0, 0, 4, 0, 3, "Your Mana Shield is twice as strong.", "bigshield"));
            L(B("sevenleague", "Seven-League Boots", F, "boots", "9F7AE8", 0, 0, 0, 3, 3, null, null, "dodge:12"));
            L(B("rage_gauntlets", "Gauntlets of Rage", G, "gauntlets", "D83A2A", 2, 0, 0, 0, 3, "+1 ATK for every round a fight lasts.", "rage"));
            Sp(L2(B("dragonheart", "Dragonheart Plate", C, "plate", "B02030", 0, 4, 12, -1, 3, null, null, "tres:50")), Weight.Heavy);
            Sp(L2(B("crown_thorns", "Crown of Thorns", H, "helm", "6A8A4A", 0, 3, 0, 0, 3, null, null, "thorns:6")), Weight.Heavy);
            Sp(L2(B("shadowcloak", "Shadowcloak", C, "cloak", "2A2A34", 0, 1, 4, 1, 3, null, null, "dodge:15")), Weight.Light);
            Sp(L2(B("robe_stars", "Robe of Stars", C, "robe", "3A4AC8", 0, 1, 15, 0, 3, null, null, "heal:30")), Weight.Robe);
            L(B("heart_mountain", "Heart of the Mountain", N, "pendant", "8A6A4A", 0, 0, 20, 0, 3));
            L(B("eye_truth", "Eye of Truth", N, "pendant", "4AE8E8", 0, 0, 0, 0, 3, "Cancels Darkness. You see through Mimics.", "lantern", "crit:10"));
            L(B("ring_ages", "Ring of Ages", R, "ring", "FFF0A0", 2, 2, 10, 1, 3));

            // ---------- class sets (dropped by the Bone Warden and deep relic altars) ----------
            ClassSet("nightstalker", "Nightstalker", Weight.Light, "2A2A40", "+10% crit", "+15% dodge", "hood", "vest", "gloves", "boots");
            ClassSet("bloodfury", "Bloodfury", Weight.Light, "8A2A2A", "+10% lifesteal", "Bloodrage is always on", "cap", "tunic", "wraps", "boots");
            ClassSet("templar", "Templar", Weight.Heavy, "F0E8D0", "+3 DEF", "The shield blocks the first two hits", "helm", "plate", "gauntlets", "greaves");
            ClassSet("saint", "Saint's Vestments", Weight.Robe, "F8F0D8", "+20% healing", "Blessing heals 25%", "circlet", "robe", "wraps", "boots");
            ClassSet("archmage", "Archmage's Regalia", Weight.Robe, "4A3AC8", "Mana Shield +50%", "Every 3rd round, an arcane blast hits every foe", "hat", "robe", "wraps", "boots");
        }

        static ItemBase Sp(ItemBase b, Weight w) { b.weight = w; return b; }
        static ItemBase L2(ItemBase b) { b.legendary = true; return b; }

        static void ClassSet(string id, string name, Weight w, string col, string two, string four, string ih, string ic, string ig, string ib)
        {
            var pieces = new[]
            {
                Sp(B(id + "_head", name + " Helm", ItemSlot.Head, ih, col, 0, 2, 4, 0, 4), w),
                Sp(B(id + "_chest", name + " Chest", ItemSlot.Chest, ic, col, 0, 3, 8, 0, 4), w),
                Sp(B(id + "_gloves", name + " Gloves", ItemSlot.Gloves, ig, col, 1, 1, 0, 0, 4), w),
                Sp(B(id + "_boots", name + " Boots", ItemSlot.Boots, ib, col, 0, 1, 3, 1, 4), w),
            };
            if (w == Weight.Robe) { pieces[0].name = name.Split(' ')[0] + " Hood"; pieces[1].name = name.Split(' ')[0] + " Robe"; pieces[2].name = name.Split(' ')[0] + " Wraps"; pieces[3].name = name.Split(' ')[0] + " Slippers"; }
            else if (w == Weight.Light) { pieces[1].name = name + " Jerkin"; pieces[0].name = name + " Hood"; }
            else { pieces[1].name = name + " Plate"; pieces[2].name = name + " Gauntlets"; pieces[3].name = name + " Greaves"; }
            Set(id, name, two, four, pieces);
        }

        /// <summary>The set a hero hunts for.</summary>
        public static string SetFor(string hero)
        {
            switch (hero)
            {
                case "barbarian": return "bloodfury";
                case "paladin": return "templar";
                case "cleric": return "saint";
                case "wizard": return "archmage";
            }
            return "nightstalker";
        }

        /// <summary>The armour weight a hero can wear.</summary>
        public static Weight WeightFor(string hero)
        {
            switch (hero)
            {
                case "paladin": return Weight.Heavy;
                case "cleric": case "wizard": return Weight.Robe;
            }
            return Weight.Light;
        }

        /// <summary>Starting gear by class: the tier-0 pieces.</summary>
        public static string[] StartGear(string hero)
        {
            var g = new string[9];
            switch (hero)
            {
                case "rogue": g[(int)EqSlot.Gloves] = "lockpick_gloves"; g[(int)EqSlot.Main] = "dagger_0"; g[(int)EqSlot.Off] = "dagger_0"; break;
                case "barbarian": g[(int)EqSlot.Main] = "greataxe_0"; g[(int)EqSlot.Chest] = "light_chest_0"; break;
                case "paladin": g[(int)EqSlot.Main] = "sword_0"; g[(int)EqSlot.Off] = "buckler_0"; g[(int)EqSlot.Chest] = "heavy_chest_0"; break;
                case "cleric": g[(int)EqSlot.Main] = "tome_0"; g[(int)EqSlot.Off] = "icon_0"; g[(int)EqSlot.Chest] = "robe_chest_0"; break;
                case "wizard": g[(int)EqSlot.Main] = "staff_0"; g[(int)EqSlot.Chest] = "robe_chest_0"; g[(int)EqSlot.Head] = "robe_head_0"; break;
            }
            return g;
        }

        static void Set(string id, string name, string two, string four, params ItemBase[] pieces)
        {
            var ids = new string[pieces.Length];
            for (int i = 0; i < pieces.Length; i++) { pieces[i].set = id; ids[i] = pieces[i].id; }
            Sets[id] = new SetDef { id = id, name = name, two = two, four = four, pieces = ids };
        }

        // ---------------------------------------------------------------- who can use what
        /// <summary>Can this hero use this item at all? (weapon type by class, armour by weight)</summary>
        public static bool CanUse(ItemBase b, string hero)
        {
            switch (b.slot)
            {
                case ItemSlot.Head: case ItemSlot.Chest: case ItemSlot.Gloves: case ItemSlot.Boots:
                    return b.weight == Weight.None || b.weight == WeightFor(hero);
                case ItemSlot.Ring: case ItemSlot.Necklace: return true;
                case ItemSlot.Dagger: return hero == "rogue";
                case ItemSlot.TwoHand: return hero == "barbarian";
                case ItemSlot.OneHand: return hero == "barbarian" || hero == "paladin";
                case ItemSlot.Shield: return hero == "paladin";
                case ItemSlot.Staff: return hero == "wizard";
                case ItemSlot.Book: case ItemSlot.Relic: return hero == "cleric" || hero == "wizard";
            }
            return false;
        }

        public static bool TwoHanded(ItemBase b) => b != null && (b.slot == ItemSlot.TwoHand || b.slot == ItemSlot.Staff);

        /// <summary>Equipment slots this item can go in, for this hero.</summary>
        public static EqSlot[] SlotsFor(ItemBase b, string hero = null)
        {
            switch (b.slot)
            {
                case ItemSlot.Head: return new[] { EqSlot.Head };
                case ItemSlot.Chest: return new[] { EqSlot.Chest };
                case ItemSlot.Gloves: return new[] { EqSlot.Gloves };
                case ItemSlot.Boots: return new[] { EqSlot.Boots };
                case ItemSlot.Necklace: return new[] { EqSlot.Neck };
                case ItemSlot.Ring: return new[] { EqSlot.Ring1, EqSlot.Ring2 };
                case ItemSlot.Dagger: return new[] { EqSlot.Main, EqSlot.Off };
                case ItemSlot.OneHand: return hero == "barbarian" ? new[] { EqSlot.Main, EqSlot.Off } : new[] { EqSlot.Main };
                case ItemSlot.TwoHand: case ItemSlot.Staff: case ItemSlot.Book: return new[] { EqSlot.Main };
                case ItemSlot.Relic: case ItemSlot.Shield: return new[] { EqSlot.Off };
            }
            return new EqSlot[0];
        }

        public static string SlotName(EqSlot s)
        {
            switch (s) { case EqSlot.Ring1: case EqSlot.Ring2: return "Ring"; case EqSlot.Main: return "Main hand"; case EqSlot.Off: return "Off hand"; case EqSlot.Neck: return "Necklace"; }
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
            // blacksmith upgrades: every good stat on the item grows 15% per level, at least +1 per level
            // (speed only by the 15%, since a single point of SPD is worth a lot)
            if (it.up > 0)
                foreach (var key in Stats.Keys)
                {
                    int v = s.Get(key);
                    if (v <= 0) continue;
                    int grow = Mathf.RoundToInt(v * UpgradeStep * it.up);
                    if (key != "spd") grow = Mathf.Max(grow, it.up);
                    s.Add(key, grow);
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
            { ItemSlot.Necklace, new[] { "atk", "def", "hp", "crit", "dodge", "life", "gold", "undead", "heal" } },
            { ItemSlot.OneHand, new[] { "atk", "atk", "crit", "life", "undead", "thorns" } },
            { ItemSlot.Shield, new[] { "def", "hp", "hp", "dodge", "thorns", "tres", "pres" } },
            { ItemSlot.Staff, new[] { "atk", "atk", "crit", "heal", "hp", "undead" } },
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

        static int ItemLevel(RunState run, System.Random rng) => Mathf.Clamp(run.floor + run.asc / 2 + rng.Next(0, 2), 1, 30);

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
        public static Item RollSet(RunState run, System.Random rng) => RollSet(run, SetFor(run.hero), rng);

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

        public static string KindName(ItemBase b)
        {
            switch (b.slot)
            {
                case ItemSlot.TwoHand: return "two-handed weapon";
                case ItemSlot.OneHand: return "one-handed weapon";
                case ItemSlot.Staff: return "two-handed staff";
                case ItemSlot.Head: case ItemSlot.Chest: case ItemSlot.Gloves: case ItemSlot.Boots:
                    return (b.weight == Weight.None ? "" : b.weight == Weight.Robe ? "robe " : b.weight.ToString().ToLowerInvariant() + " ") + b.slot.ToString().ToLowerInvariant();
            }
            return b.slot.ToString().ToLowerInvariant();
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

        public const float UpgradeStep = 0.15f;
        /// <summary>Shards for the next upgrade: 2, 4, 6, 8, 10 (×1.5 for epic, legendary and set items).</summary>
        public static int UpgradeCost(Item it) => Mathf.RoundToInt(2 * (it.up + 1) * (it.r >= 3 ? 1.5f : 1f));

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
