using System.Collections.Generic;
using UnityEngine;

namespace DungeonDraft
{
    /// <summary>
    /// The Daily Dungeon: 5 short, brutal floors, the same for everyone that day.
    /// The 5 floors are deep points of one act (chosen by the day): act floors 3, 4, 5 (mini boss), 8 and 10 (big boss),
    /// with tougher monsters, a level-5 start with 3 rare items and two daily modifiers.
    /// </summary>
    public static class Daily
    {
        public const int Floors = 5;
        static readonly int[] ActFloors = { 3, 4, 5, 8, 10 };
        /// <summary>Monsters scale as if this many floors deeper.</summary>
        public static int Extra = 1;
        public static int GearCount = 6;
        public static float BossHp = 0.5f, BossAtk = 0.85f;
        public static float LevelK = 0.9f;
        public static int StartLevel(int depth) => Mathf.Max(5, 3 + Mathf.RoundToInt(depth * LevelK));

        public class Mod { public string id, name, text; }
        public static readonly List<Mod> Mods = new List<Mod>
        {
            new Mod { id = "thick", name = "Thick Skin", text = "Monsters have +2 DEF" },
            new Mod { id = "blood", name = "Bloodthirsty", text = "Monsters hit 25% harder" },
            new Mod { id = "giants", name = "Giants", text = "Monsters have 40% more HP" },
            new Mod { id = "poor", name = "Lean Times", text = "Half gold" },
            new Mod { id = "norest", name = "No Rest", text = "You can't rest at camp" },
            new Mod { id = "elites", name = "Champions", text = "Many more elite monsters" },
            new Mod { id = "glass", name = "Glass Cannon", text = "Your hero: +50% ATK, -30% max HP" },
            new Mod { id = "cursed", name = "Cursed Start", text = "Two curses join your deck" },
        };

        static int DayIndex(int day)
        {
            try { return (int)(System.DateTime.ParseExact(day.ToString(), "yyyyMMdd", null).Ticks / System.TimeSpan.TicksPerDay); }
            catch { return day; }
        }

        public static int ActFor(int day) => DayIndex(day) % 3 + 1;
        public static HeroDef HeroFor(int day) => Db.Heroes[DayIndex(day) / 3 % Db.Heroes.Count];

        public static List<Mod> ModsFor(int day)
        {
            var rng = new System.Random(day * 31 + 7);
            int a = rng.Next(Mods.Count), b = rng.Next(Mods.Count - 1);
            if (b >= a) b++;
            return new List<Mod> { Mods[a], Mods[b] };
        }

        /// <summary>The run floor (depth) of daily floor i (1..5).</summary>
        public static int Depth(int day, int i) => (ActFor(day) - 1) * GameInfo.FloorsPerAct + ActFloors[Mathf.Clamp(i - 1, 0, Floors - 1)];

        /// <summary>1..5 from the run's depth.</summary>
        public static int Index(RunState r)
        {
            for (int i = 1; i <= Floors; i++) if (Depth(r.daily, i) >= r.floor) return i;
            return Floors;
        }

        public static bool Has(RunState r, string mod) => r != null && r.mode == "daily" && r.mods != null && r.mods.Contains(mod);

        /// <summary>Sets up a fresh daily run (called by RunState.New after the base hero is made).</summary>
        public static void Setup(RunState r, int day)
        {
            r.daily = day;
            r.mods = new List<string>();
            foreach (var m in ModsFor(day)) r.mods.Add(m.id);
            r.floor = Depth(day, 1);
            if (r.Act > 1) r.EnterAct(r.Act);
            // a seasoned start: level 5, some gold, 3 rare items for this depth
            // a seasoned start that matches the depth: about the level a hero would have reached there
            int lv = StartLevel(r.floor);
            r.level = lv;
            r.baseMaxHp += 3 * (lv - 1);
            r.baseAtk += lv - 1;
            r.gold = 30;
            r.pendingPerks = Mathf.Min(4, 1 + lv / 4);
            if (Has(r, "glass")) { r.baseAtk = Mathf.RoundToInt(r.baseAtk * 1.5f); r.baseMaxHp = Mathf.RoundToInt(r.baseMaxHp * 0.7f); }
            if (Has(r, "cursed")) { r.deck.Add("haunted_corridor"); r.deck.Add("cursed_idol"); }
            var rng = new System.Random(day * 13 + 5);
            var blank = new Meta();
            for (int k = 0; k < GearCount; k++)
            {
                var it = Items.Roll(r, blank, rng, (int)Rarity.Rare, (int)Rarity.Rare);
                if (it == null || it.Empty || !r.CanWear(it)) continue;
                r.bag.Add(it);
                var slot = r.BestSlot(it);
                if (r.CanEquip(it, slot)) r.Equip(r.bag.Count - 1, slot);
            }
            r.hp = r.MaxHp;
        }

        /// <summary>The next depth after the current daily floor; past the last it returns a depth beyond MaxFloor.</summary>
        public static int Next(RunState r)
        {
            int i = Index(r);
            return i >= Floors ? r.floor + 1 : Depth(r.daily, i + 1);
        }
    }
}
