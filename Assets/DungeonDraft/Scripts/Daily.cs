using System.Collections.Generic;
using UnityEngine;

namespace DungeonDraft
{
    /// <summary>
    /// The Daily Dungeon: 5 short, brutal floors, the same for everyone that day.
    /// The 5 floors are deep points of one act (chosen by the day): act floors 3, 4, 5 (mini boss), 8 and 10 (big boss),
    /// with tougher monsters, a level-5 start with 3 rare items and two daily modifiers.
    /// </summary>
    [System.Serializable] public class DailyProof { public List<string> boards = new List<string>(); public List<string> runs = new List<string>(); }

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

        // ---------------------------------------------------------------- score check
        /// <summary>A placed board as text: "x,y,card;x,y,card;…" in placing order.</summary>
        public static string BoardCode(Board b)
        {
            var parts = new List<string>();
            foreach (var p in b.order) parts.Add(p.x + "," + p.y + "," + b.At(p));
            return string.Join(";", parts);
        }

        static Board BoardFrom(string code, string boss, out bool ok)
        {
            ok = true;
            var b = new Board { boss = boss };
            if (string.IsNullOrEmpty(code)) { ok = false; return b; }
            foreach (var part in code.Split(';'))
            {
                var f = part.Split(',');
                if (f.Length != 3 || !int.TryParse(f[0], out int x) || !int.TryParse(f[1], out int y) || !Db.Cards.ContainsKey(f[2])) { ok = false; return b; }
                var c = new Vector2Int(x, y);
                if (!b.CanPlace(c)) { ok = false; return b; }
                b.Place(c, f[2]);
            }
            return b;
        }

        static RunState Copy(RunState r) { var c = JsonUtility.FromJson<RunState>(JsonUtility.ToJson(r)); c.Fix(); return c; }

        /// <summary>
        /// Replays a submitted Daily: the start must be the day's exact setup, every floor is simulated again
        /// from the hero as they were before it, and nothing may change between floors that the game couldn't give.
        /// </summary>
        public static bool Verify(DailyScore s, DailyProof p, out string why)
        {
            why = null;
            if (s == null || p == null || p.runs == null || p.boards == null) { why = "no record"; return false; }
            int walked = s.won ? Floors : s.floor;
            if (walked < 1 || walked > Floors || p.runs.Count != walked || p.boards.Count != walked) { why = "floors don't add up"; return false; }
            var hero = HeroFor(s.day);
            if (s.hero != hero.id) { why = "wrong hero"; return false; }
            var fresh = RunState.New(hero, new Meta(), s.day, "daily");
            RunState post = null;
            for (int i = 0; i < walked; i++)
            {
                RunState r;
                try { r = JsonUtility.FromJson<RunState>(p.runs[i]); r.Fix(); } catch { why = "bad record"; return false; }
                if (r.mode != "daily" || r.daily != s.day || r.hero != hero.id || r.floor != Depth(s.day, i + 1)) { why = "floor " + (i + 1) + " doesn't match the day"; return false; }
                if (i == 0)
                {
                    if (r.level != fresh.level || r.baseMaxHp != fresh.baseMaxHp || r.baseAtk != fresh.baseAtk || r.baseDef != fresh.baseDef || r.baseSpd != fresh.baseSpd) { why = "start differs"; return false; }
                    for (int k = 0; k < fresh.eq.Count && k < r.eq.Count; k++) if (fresh.eq[k].b != r.eq[k].b || fresh.eq[k].r != r.eq[k].r || fresh.eq[k].lv != r.eq[k].lv) { why = "start gear differs"; return false; }
                }
                else
                {
                    // between floors only perks, camp buys and gear swaps happen
                    if (r.level != post.level) { why = "level jump"; return false; }
                    if (r.baseAtk > post.baseAtk + 2 * Mathf.Max(0, post.pendingPerks) || r.baseMaxHp > post.baseMaxHp + 8 * Mathf.Max(0, post.pendingPerks) || r.baseDef > post.baseDef + Mathf.Max(0, post.pendingPerks)) { why = "stats jump"; return false; }
                    int ds = r.souls - post.souls;        // new combos found give +10 each
                    if (r.gold > post.gold || ds < 0 || ds % 10 != 0 || ds > 70) { why = "gold or souls changed"; return false; }
                }
                int maxLv = r.floor + Extra + 6;
                foreach (var it in r.eq) if (!it.Empty && (it.lv > maxLv || it.up > 5)) { why = "gear too strong"; return false; }
                foreach (var it in r.bag) if (!it.Empty && (it.lv > maxLv || it.up > 5)) { why = "gear too strong"; return false; }
                var board = BoardFrom(p.boards[i], r.BossId, out bool ok);
                if (!ok || !board.ReachesExit() || board.Count > 9) { why = "bad floor " + (i + 1); return false; }
                // the cards must come from the deck
                var deck = new List<string>(r.deck);
                foreach (var c in board.order) if (!deck.Remove(board.At(c))) { why = "card not in deck"; return false; }
                var run = Copy(r);
                var sim = new Sim(run, board, new Meta());
                sim.Run(board.PlanRoute(run, run.Rng(9)));
                bool last = i == walked - 1;
                if (!last && (sim.result.died || sim.result.victory)) { why = "floor " + (i + 1) + " plays out differently"; return false; }
                if (last && s.won && !sim.result.victory) { why = "no win on replay"; return false; }
                if (last && !s.won && !sim.result.died) { why = "no death on replay"; return false; }
                post = run;
            }
            if (post.souls != s.souls) { why = "souls differ"; return false; }
            return true;
        }

        /// <summary>The next depth after the current daily floor; past the last it returns a depth beyond MaxFloor.</summary>
        public static int Next(RunState r)
        {
            int i = Index(r);
            return i >= Floors ? r.floor + 1 : Depth(r.daily, i + 1);
        }
    }
}
