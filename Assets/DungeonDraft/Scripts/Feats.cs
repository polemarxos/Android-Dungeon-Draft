using System.Collections.Generic;
using System.Linq;

namespace DungeonDraft
{
    /// <summary>One achievement: a goal, a reward in souls and a test against the save and the run just played.</summary>
    public class FeatDef
    {
        public string id, name, text;
        public int souls;
        public System.Func<Meta, RunState, bool> done;
    }

    /// <summary>Achievements ("Feats"): checked after every floor and at the end of a run.</summary>
    public static class Feats
    {
        static FeatDef F(string id, string name, string text, int souls, System.Func<Meta, RunState, bool> done)
            => new FeatDef { id = id, name = name, text = text, souls = souls, done = done };

        static bool Floor(RunState r, int f) => r != null && r.mode != "daily" && r.floor >= f;
        static bool Won(Meta m, string hero) => m.winsAs.Contains(hero);

        public static readonly List<FeatDef> All = new List<FeatDef>
        {
            F("first_blood", "First Blood", "Kill 25 monsters", 10, (m, r) => m.kills >= 25),
            F("slayer", "Slayer", "Kill 500 monsters", 40, (m, r) => m.kills >= 500),
            F("exterminator", "Exterminator", "Kill 2,500 monsters", 120, (m, r) => m.kills >= 2500),
            F("elite_hunter", "Elite Hunter", "Kill 10 elite monsters", 25, (m, r) => m.elites >= 10),
            F("elite_bane", "Bane of Champions", "Kill 100 elite monsters", 90, (m, r) => m.elites >= 100),
            F("warden", "Wardenbreaker", "Defeat the Bone Warden", 15, (m, r) => m.bossesBeaten.Contains("warden")),
            F("lich", "Lich Slayer", "Defeat the Lich King", 25, (m, r) => m.bossesBeaten.Contains("lich")),
            F("sewers", "Into the Sewers", "Reach Act II", 20, (m, r) => m.maxFloor >= 11),
            F("mushking", "Spore Cutter", "Defeat the Mushroom King", 30, (m, r) => m.bossesBeaten.Contains("mushking")),
            F("demon", "Demon Bane", "Defeat the Sewer Demon", 40, (m, r) => m.bossesBeaten.Contains("demon")),
            F("ice", "Into the Ice", "Reach Act III", 35, (m, r) => m.maxFloor >= 21),
            F("yeti", "King of the Cold", "Defeat the Yeti King", 45, (m, r) => m.bossesBeaten.Contains("yeti")),
            F("dragon", "Dragonslayer", "Defeat the Elder Dragon", 80, (m, r) => m.bossesBeaten.Contains("dragon")),
            F("win_rogue", "Light Fingers", "Win with the Rogue", 30, (m, r) => Won(m, "rogue")),
            F("win_cleric", "Faith Rewarded", "Win with the Cleric", 30, (m, r) => Won(m, "cleric")),
            F("win_barbarian", "Unstoppable", "Win with the Barbarian", 30, (m, r) => Won(m, "barbarian")),
            F("win_paladin", "Oath Fulfilled", "Win with the Paladin", 30, (m, r) => Won(m, "paladin")),
            F("win_wizard", "Archmage", "Win with the Wizard", 30, (m, r) => Won(m, "wizard")),
            F("all_heroes", "Legend of the Deep", "Win with every hero", 200, (m, r) => Db.Heroes.All(h => Won(m, h.id))),
            F("asc5", "Ascendant", "Win on Ascension 5", 80, (m, r) => m.ascWon >= 5),
            F("asc10", "Beyond Mortal", "Win on Ascension 10", 250, (m, r) => m.ascWon >= 10),
            F("legend1", "Legendary", "Find a legendary item", 15, (m, r) => m.legendaries >= 1),
            F("legend10", "Hoarder of Legends", "Find 10 legendary items", 60, (m, r) => m.legendaries >= 10),
            F("full_set", "Matching Outfit", "Wear a full 4-piece set", 40, (m, r) => r != null && r.SetCount(Items.SetFor(r.hero)) >= 4),
            F("upgrade5", "Master Smith", "Upgrade an item to +5", 25, (m, r) => r != null && r.eq.Any(it => it != null && !it.Empty && it.up >= 5)),
            F("rich", "Dragon's Hoard", "Carry 300 gold at once", 20, (m, r) => r != null && r.gold >= 300),
            F("events", "Curious Mind", "Resolve 25 event rooms", 25, (m, r) => m.events >= 25),
            F("abyss15", "Abyss Diver", "Reach floor 15 in the Endless Abyss", 40, (m, r) => r != null && r.mode == "endless" && r.floor >= 15),
            F("abyss40", "Abyss Walker", "Reach floor 40 in the Endless Abyss", 120, (m, r) => r != null && r.mode == "endless" && r.floor >= 40),
            F("daily1", "Daily Delver", "Finish a Daily Dungeon", 10, (m, r) => m.dailyLog.Count >= 1),
            F("daily7", "Regular", "Play 7 Daily Dungeons", 50, (m, r) => m.dailyLog.Count >= 7),
        };

        /// <summary>Grants every feat now earned; returns the new ones (souls already added).</summary>
        public static List<FeatDef> Check(Meta m, RunState r)
        {
            var got = new List<FeatDef>();
            foreach (var f in All)
            {
                if (m.feats.Contains(f.id)) continue;
                bool ok;
                try { ok = f.done(m, r); } catch { ok = false; }
                if (!ok) continue;
                m.feats.Add(f.id);
                m.souls += f.souls;
                m.totalSouls += f.souls;
                got.Add(f);
            }
            return got;
        }

        /// <summary>Adds one floor's results to the lifetime records.</summary>
        public static void Record(Meta m, RunState r, FloorResult res, int killsBefore)
        {
            if (res == null || r == null) return;
            m.kills += System.Math.Max(0, r.kills - killsBefore);
            m.elites += res.elitesKilled;
            m.events += res.events;
            m.legendaries += res.legendaries;
            foreach (var b in res.bosses) if (!m.bossesBeaten.Contains(b)) m.bossesBeaten.Add(b);
            if (r.mode == "normal") m.maxFloor = System.Math.Max(m.maxFloor, r.floor + (res.died ? 0 : 1));
        }

        // ---------------------------------------------------------------- daily dungeon
        public static int Today => int.Parse(System.DateTime.Now.ToString("yyyyMMdd"));
        public static HeroDef DailyHero(int day) => Db.Heroes[(int)(System.DateTime.ParseExact(day.ToString(), "yyyyMMdd", null).Ticks / System.TimeSpan.TicksPerDay % Db.Heroes.Count)];
        public static string DailyEntry(Meta m, int day) => m.dailyLog.FirstOrDefault(s => s.StartsWith(day + " "));
    }
}
