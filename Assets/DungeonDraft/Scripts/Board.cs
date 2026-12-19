using System.Collections.Generic;
using UnityEngine;

namespace DungeonDraft
{
    public enum ComboKind { Scroll, Bonfire, Spikes, Gas, Gems, Blessed, Nest }

    public struct Combo
    {
        public Vector2Int a, b;
        public ComboKind kind;
        public static string Short(ComboKind k)
        {
            switch (k)
            {
                case ComboKind.Scroll: return "Scroll";
                case ComboKind.Bonfire: return "Bonfire";
                case ComboKind.Spikes: return "Spiked";
                case ComboKind.Gas: return "Gassed";
                case ComboKind.Gems: return "Gem gold";
                case ComboKind.Blessed: return "Blessed";
                default: return "Nest";
            }
        }

        public static string Title(ComboKind k)
        {
            switch (k)
            {
                case ComboKind.Scroll: return "Spell Scroll";
                case ComboKind.Bonfire: return "Bonfire";
                case ComboKind.Spikes: return "Spiked Monsters";
                case ComboKind.Gas: return "Gassed Monsters";
                case ComboKind.Gems: return "Gem Gold";
                case ComboKind.Blessed: return "Blessed Gear";
                default: return "Nest";
            }
        }

        public static string Explain(ComboKind k)
        {
            switch (k)
            {
                case ComboKind.Scroll: return "Library next to an undead room: the hero finds a spell scroll there and opens the fight with 10 damage.";
                case ComboKind.Bonfire: return "Campfire next to the exit on a boss floor: a full heal right before the boss.";
                case ComboKind.Spikes: return "Spike Hall next to a monster room: the monsters there start the fight with 6 damage.";
                case ComboKind.Gas: return "Gas Vent next to a monster room: the monsters there start at half HP.";
                case ComboKind.Gems: return "Gem Vein next to monster rooms: +3 gold for each one.";
                case ComboKind.Blessed: return "Shrine next to an Armory: the Armory's gear is one rarity better.";
                default: return "Two of the same monster room side by side: one bigger fight with 50% more XP and gold.";
            }
        }

        /// <summary>Two example cards that make this combo (for the combo book).</summary>
        public static string[] Example(ComboKind k)
        {
            switch (k)
            {
                case ComboKind.Scroll: return new[] { "library", "skeleton_crypt" };
                case ComboKind.Bonfire: return new[] { "campfire", "boss_warden" };
                case ComboKind.Spikes: return new[] { "spike_hall", "goblin_den" };
                case ComboKind.Gas: return new[] { "gas_vent", "orc_barracks" };
                case ComboKind.Gems: return new[] { "gem_vein", "rat_nest" };
                case ComboKind.Blessed: return new[] { "shrine", "armory" };
                default: return new[] { "goblin_den", "goblin_den" };
            }
        }

        public string Label
        {
            get
            {
                switch (kind)
                {
                    case ComboKind.Scroll: return "Spell scroll";
                    case ComboKind.Bonfire: return "Full heal before the boss";
                    case ComboKind.Spikes: return "Spikes hurt monsters";
                    case ComboKind.Gas: return "Gas weakens monsters";
                    case ComboKind.Gems: return "Gem gold";
                    case ComboKind.Blessed: return "Blessed gear";
                    default: return "Nest: bigger fight, +50% loot";
                }
            }
        }
    }

    /// <summary>The 3x5 grid of one floor: which room card sits where, placement rules, combos and the hero's route.</summary>
    public class Board
    {
        public readonly string[,] cells = new string[GameInfo.GridW, GameInfo.GridH];
        public readonly List<Vector2Int> order = new List<Vector2Int>(); // placement order (for undo)
        public List<Vector2Int> Cells() => new List<Vector2Int>(order);
        public string boss;

        static readonly Vector2Int[] Dirs = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

        public static bool Inside(Vector2Int p) => p.x >= 0 && p.y >= 0 && p.x < GameInfo.GridW && p.y < GameInfo.GridH;
        public static bool IsEnd(Vector2Int p) => p == GameInfo.Entrance || p == GameInfo.Exit;

        public Board Clone()
        {
            var b = new Board { boss = boss };
            System.Array.Copy(cells, b.cells, cells.Length);
            b.order.AddRange(order);
            return b;
        }

        /// <summary>The combos a card can take part in, for its info strip.</summary>
        public static string ComboHelp(CardDef c)
        {
            if (c == null) return null;
            var parts = new List<string>();
            switch (c.id)
            {
                case "library": parts.Add("next to undead: spell scroll"); break;
                case "spike_hall": parts.Add("next to monsters: they take 6 damage"); break;
                case "gas_vent": parts.Add("next to monsters: they start at half HP"); break;
                case "gem_vein": parts.Add("+3 gold per monster room next to it"); break;
                case "shrine": parts.Add("next to an Armory: better gear"); break;
                case "armory": parts.Add("next to a Shrine: better gear"); break;
                case "campfire": parts.Add("next to the exit on a boss floor: full heal"); break;
            }
            if (c.type == CardType.Monster)
            {
                parts.Add("two side by side: Nest");
                if (c.IsUndead) parts.Add("next to a Library: scroll");
                parts.Add("weakened by Spike Hall or Gas Vent");
            }
            return parts.Count == 0 ? null : "Combos: " + string.Join(";  ", parts);
        }

        public string At(Vector2Int p) => Inside(p) ? cells[p.x, p.y] : null;
        public CardDef Card(Vector2Int p) { var id = At(p); return id != null && Db.Cards.TryGetValue(id, out var c) ? c : null; }
        public bool Placed(Vector2Int p) => Inside(p) && !IsEnd(p) && cells[p.x, p.y] != null;
        public int Count => order.Count;

        /// <summary>A node the hero can stand on: entrance, exit or a placed room.</summary>
        public bool Node(Vector2Int p) => Inside(p) && (IsEnd(p) || cells[p.x, p.y] != null);

        public bool CanPlace(Vector2Int p)
        {
            if (!Inside(p) || IsEnd(p) || cells[p.x, p.y] != null) return false;
            foreach (var d in Dirs)
            {
                var q = p + d;
                if (q == GameInfo.Entrance || Placed(q)) return true;
            }
            return false;
        }

        public void Place(Vector2Int p, string id) { cells[p.x, p.y] = id; order.Add(p); }

        /// <summary>Puts a different room in a placed cell (the path stays the same). Returns the old room's id.</summary>
        public string Replace(Vector2Int p, string id) { string old = cells[p.x, p.y]; cells[p.x, p.y] = id; return old; }

        /// <summary>A room can go back to the hand if every other room still links to the entrance.</summary>
        public bool CanRemove(Vector2Int p)
        {
            if (!Placed(p)) return false;
            string keep = cells[p.x, p.y];
            cells[p.x, p.y] = null;
            bool ok = AllLinked(p);
            cells[p.x, p.y] = keep;
            return ok;
        }

        public string Remove(Vector2Int p)
        {
            string id = cells[p.x, p.y];
            cells[p.x, p.y] = null;
            order.Remove(p);
            return id;
        }

        /// <summary>Every placed room (except 'skip', the one being taken away) links back to the entrance.</summary>
        bool AllLinked(Vector2Int? skip = null)
        {
            var seen = new HashSet<Vector2Int> { GameInfo.Entrance };
            var q = new Queue<Vector2Int>();
            q.Enqueue(GameInfo.Entrance);
            while (q.Count > 0)
            {
                var c = q.Dequeue();
                foreach (var d in Dirs)
                {
                    var n = c + d;
                    if (Placed(n) && seen.Add(n)) q.Enqueue(n);
                }
            }
            foreach (var p in order) if (p != skip && !seen.Contains(p)) return false;
            return true;
        }

        /// <summary>True when a room touches the exit (every room is linked to the entrance by the placement rule).</summary>
        public bool ReachesExit()
        {
            foreach (var d in Dirs) if (Placed(GameInfo.Exit + d)) return true;
            return false;
        }

        public IEnumerable<Vector2Int> Neighbours(Vector2Int p)
        {
            foreach (var d in Dirs) { var q = p + d; if (Node(q)) yield return q; }
        }

        public int Danger
        {
            get { int s = 0; foreach (var p in order) { var c = Card(p); if (c != null) s += c.cost; } return s; }
        }

        // ---------- Combos ----------
        public List<Combo> Combos()
        {
            var list = new List<Combo>();
            var nested = new HashSet<Vector2Int>();
            foreach (var p in order)
            {
                var c = Card(p);
                if (c == null) continue;
                // every unordered neighbour pair is reached once: from its left/lower room going right/up
                AddPair(list, nested, p, p + Vector2Int.right);
                AddPair(list, nested, p, p + Vector2Int.up);
            }
            // campfire next to the exit on a boss floor
            if (boss != null)
                foreach (var d in Dirs)
                {
                    var q = GameInfo.Exit + d;
                    if (Placed(q) && At(q) == "campfire") list.Add(new Combo { a = q, b = GameInfo.Exit, kind = ComboKind.Bonfire });
                }
            return list;
        }

        void AddPair(List<Combo> list, HashSet<Vector2Int> nested, Vector2Int p, Vector2Int q)
        {
            if (!Placed(p) || !Placed(q)) return;
            // avoid adding the same unordered pair twice
            foreach (var cb in list) if ((cb.a == p && cb.b == q) || (cb.a == q && cb.b == p)) return;
            var a = Card(p); var b = Card(q);
            if (a == null || b == null) return;
            if (TryCombo(a, b, p, q, out var k) || TryCombo(b, a, q, p, out k))
            {
                if (k.kind == ComboKind.Nest)
                {
                    if (nested.Contains(p) || nested.Contains(q)) return;
                    nested.Add(p); nested.Add(q);
                }
                list.Add(k);
            }
        }

        static bool TryCombo(CardDef a, CardDef b, Vector2Int pa, Vector2Int pb, out Combo combo)
        {
            combo = new Combo { a = pa, b = pb };
            if (a.id == "library" && b.IsUndead) { combo.kind = ComboKind.Scroll; return true; }
            if (a.id == "spike_hall" && b.IsMonster) { combo.kind = ComboKind.Spikes; return true; }
            if (a.id == "gas_vent" && b.IsMonster) { combo.kind = ComboKind.Gas; return true; }
            if (a.id == "gem_vein" && b.IsMonster) { combo.kind = ComboKind.Gems; return true; }
            if (a.id == "shrine" && b.id == "armory") { combo.kind = ComboKind.Blessed; return true; }
            if (a.IsMonster && a.id == b.id && a.type == CardType.Monster) { combo.kind = ComboKind.Nest; return true; }
            return false;
        }

        public bool HasCombo(List<Combo> combos, Vector2Int p, ComboKind k)
        {
            foreach (var c in combos) if (c.kind == k && (c.a == p || c.b == p)) return true;
            return false;
        }

        public Vector2Int NestPartner(List<Combo> combos, Vector2Int p)
        {
            foreach (var c in combos)
                if (c.kind == ComboKind.Nest) { if (c.a == p) return c.b; if (c.b == p) return c.a; }
            return new Vector2Int(-9, -9);
        }

        public int CountAround(Vector2Int p, System.Func<CardDef, bool> f)
        {
            int n = 0;
            foreach (var d in Dirs) { var c = Card(p + d); if (c != null && Placed(p + d) && f(c)) n++; }
            return n;
        }

        // ---------- Hero route ----------
        /// <summary>How much a hero of this personality wants to walk into a room.</summary>
        public static float Desire(CardDef c, Personality pers, RunState run)
        {
            if (c == null) return 0f;
            bool seesMimic = run.HasFx("lantern");
            CardType t = c.type;
            if (c.mon != null && c.mon.mimic && !seesMimic) t = CardType.Treasure;
            switch (pers)
            {
                case Personality.Greedy:
                    switch (t)
                    {
                        case CardType.Treasure: return 5f;
                        case CardType.Support: return c.id == "merchant" ? 2f : 1f;
                        case CardType.Monster: return 0.6f;
                        case CardType.Trap: return -2f;
                        case CardType.Curse: return -1f;
                        case CardType.Event: return 3f;
                    }
                    break;
                case Personality.Cautious:
                    switch (t)
                    {
                        case CardType.Support: return 5f;
                        case CardType.Treasure: return 2f;
                        case CardType.Monster: return -4f;
                        case CardType.Trap: return -3f;
                        case CardType.Curse: return -2f;
                        case CardType.Event: return 1f;
                    }
                    break;
                case Personality.Righteous:
                    switch (t)
                    {
                        case CardType.Monster: return (c.mon != null && c.mon.undead ? 5f : 2f) + c.cost * 0.5f;
                        case CardType.Support: return 1.5f;
                        case CardType.Treasure: return 1f;
                        case CardType.Trap: return -4f;
                        case CardType.Curse: return -1f;
                        case CardType.Event: return 1f;
                    }
                    break;
                case Personality.Curious:
                    switch (t)
                    {
                        case CardType.Support: return c.id == "library" ? 6f : 2.5f;
                        case CardType.Treasure: return 2.5f;
                        case CardType.Monster: return 1f;
                        case CardType.Trap: return 0.5f;
                        case CardType.Curse: return 0.5f;
                        case CardType.Event: return 4f;
                    }
                    break;
                case Personality.Reckless:
                    switch (t)
                    {
                        case CardType.Monster: return 3f + c.cost;
                        case CardType.Treasure: return 1f;
                        case CardType.Support: return 0.3f;
                        case CardType.Trap: return 0.2f;
                        case CardType.Curse: return 0f;
                        case CardType.Event: return 2f;
                    }
                    break;
            }
            return 0f;
        }

        /// <summary>
        /// Plans the hero's whole walk, entrance to exit. At each step the hero looks at every unexplored room
        /// next to where it has already been, rates the branch behind it by its personality, and walks back
        /// through explored rooms if it has to. When nothing appeals, it heads for the exit by the shortest way.
        /// Darkness (without a Lantern) makes those choices random.
        /// </summary>
        /// <summary>A hero only leaves the way to the exit for rooms rated at least this by his personality.</summary>
        public const float Love = 2.5f;
        /// <summary>From the last PlanRoute: the room each side trip is for and why; placed rooms the hero won't enter.</summary>
        public readonly List<(Vector2Int cell, string why)> Detours = new List<(Vector2Int, string)>();
        public readonly List<Vector2Int> Skipped = new List<Vector2Int>();

        /// <summary>Why a hero wants a room, in a few words ("smells gold").</summary>
        public static string Reason(CardDef c, Personality pers)
        {
            if (c == null) return null;
            var t = c.type;
            switch (pers)
            {
                case Personality.Greedy: return t == CardType.Event ? "wants to see it" : t == CardType.Monster ? "smells loot" : "smells gold";
                case Personality.Cautious: return c.id == "campfire" || c.id == "fountain" ? "wants to rest" : c.id == "shrine" ? "wants to pray" : "feels safe there";
                case Personality.Righteous: return t == CardType.Monster ? (c.mon != null && c.mon.undead ? "hunts the undead" : "hunts evil") : "duty calls";
                case Personality.Curious: return c.id == "library" ? "loves books" : "wants to explore";
                case Personality.Reckless: return t == CardType.Monster ? "wants a fight" : "goes for it";
            }
            return null;
        }

        public List<Vector2Int> PlanRoute(RunState run, System.Random rng)
        {
            Detours.Clear(); Skipped.Clear();
            var route = new List<Vector2Int> { GameInfo.Entrance };
            var visited = new HashSet<Vector2Int> { GameInfo.Entrance };
            var cur = GameInfo.Entrance;
            var pers = run.H.pers;
            bool dark = !run.HasFx("lantern");
            bool darkness = false;
            foreach (var p in order) if (At(p) == "darkness") darkness = true;
            darkness &= dark;

            for (int guard = 0; guard < 64; guard++)
            {
                // frontier: unexplored rooms touching explored ground
                float bestScore = 0f;
                List<Vector2Int> bestPath = null;
                Vector2Int bestGoal = default;
                foreach (var f in order)
                {
                    if (visited.Contains(f)) continue;
                    var path = PathThrough(cur, f, visited);
                    if (path == null) continue;
                    float score;
                    Vector2Int goal = f;
                    if (darkness) score = (float)rng.NextDouble() * 1.5f - 0.4f;
                    else
                    {
                        float v = BranchValue(f, visited, pers, run, out goal);
                        if (v < Love) continue;                       // only rooms he loves pull him off the way out
                        score = v * Mathf.Pow(0.88f, path.Count - 1);
                    }
                    if (score > bestScore + 0.001f || (bestPath != null && Mathf.Abs(score - bestScore) <= 0.001f && path.Count < bestPath.Count))
                    {
                        bestScore = score;
                        bestPath = path;
                        bestGoal = goal;
                    }
                }
                if (bestPath == null) break;
                if (!Detours.Exists(d => d.cell == bestGoal))
                    Detours.Add((bestGoal, darkness ? "lost in the dark" : Reason(Card(bestGoal), pers)));
                foreach (var s in bestPath) { route.Add(s); visited.Add(s); }
                cur = bestPath[bestPath.Count - 1];
            }

            // to the exit: cheapest path, preferring explored rooms
            var toExit = PathToExit(cur, visited);
            if (toExit != null) route.AddRange(toExit);
            // detours whose room ended up on the way to the exit anyway aren't side trips
            var onWay = new HashSet<Vector2Int>(route);
            foreach (var p in order) if (!onWay.Contains(p)) Skipped.Add(p);
            return route;
        }

        /// <summary>Best desire in the unexplored branch behind f, discounted by distance.</summary>
        float BranchValue(Vector2Int f, HashSet<Vector2Int> visited, Personality pers, RunState run, out Vector2Int goal)
        {
            goal = f;
            float best = Desire(Card(f), pers, run);
            if (best < 0f) return best; // the first room has to be worth entering
            var seen = new HashSet<Vector2Int> { f };
            var q = new Queue<(Vector2Int, int)>();
            q.Enqueue((f, 0));
            while (q.Count > 0)
            {
                var (c, d) = q.Dequeue();
                foreach (var n in Neighbours(c))
                {
                    if (IsEnd(n) || visited.Contains(n) || !seen.Add(n)) continue;
                    float v = Desire(Card(n), pers, run) * Mathf.Pow(0.7f, d + 1) - 0.4f * Mathf.Max(0f, -Desire(Card(c), pers, run));
                    if (v > best) { best = v; goal = n; }
                    q.Enqueue((n, d + 1));
                }
            }
            return best;
        }

        /// <summary>Path from cur to the unexplored room f, walking only through explored rooms. Excludes cur.</summary>
        List<Vector2Int> PathThrough(Vector2Int cur, Vector2Int f, HashSet<Vector2Int> visited)
        {
            var prev = new Dictionary<Vector2Int, Vector2Int>();
            var q = new Queue<Vector2Int>();
            q.Enqueue(cur);
            prev[cur] = cur;
            while (q.Count > 0)
            {
                var c = q.Dequeue();
                foreach (var n in Neighbours(c))
                {
                    if (prev.ContainsKey(n)) continue;
                    if (n == f)
                    {
                        prev[n] = c;
                        return Unwind(prev, cur, f);
                    }
                    if (!visited.Contains(n) || n == GameInfo.Exit) continue;
                    prev[n] = c;
                    q.Enqueue(n);
                }
            }
            return null;
        }

        List<Vector2Int> PathToExit(Vector2Int cur, HashSet<Vector2Int> visited)
        {
            // Dijkstra on a tiny grid: explored rooms cost 1, unexplored 1.05 (prefer known ground on ties)
            var dist = new Dictionary<Vector2Int, float> { [cur] = 0f };
            var prev = new Dictionary<Vector2Int, Vector2Int> { [cur] = cur };
            var open = new List<Vector2Int> { cur };
            while (open.Count > 0)
            {
                int bi = 0;
                for (int i = 1; i < open.Count; i++) if (dist[open[i]] < dist[open[bi]]) bi = i;
                var c = open[bi];
                open.RemoveAt(bi);
                if (c == GameInfo.Exit) return Unwind(prev, cur, c);
                foreach (var n in Neighbours(c))
                {
                    float nd = dist[c] + (visited.Contains(n) ? 1f : 1.05f);
                    if (!dist.TryGetValue(n, out float od) || nd < od - 0.0001f)
                    {
                        dist[n] = nd;
                        prev[n] = c;
                        if (!open.Contains(n)) open.Add(n);
                    }
                }
            }
            return null;
        }

        static List<Vector2Int> Unwind(Dictionary<Vector2Int, Vector2Int> prev, Vector2Int start, Vector2Int end)
        {
            var path = new List<Vector2Int>();
            var c = end;
            int guard = 0;
            while (c != start && guard++ < 100) { path.Add(c); c = prev[c]; }
            path.Reverse();
            return path;
        }
    }
}
