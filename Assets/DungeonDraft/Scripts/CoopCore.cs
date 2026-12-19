using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDraft
{
    // ---------------------------------------------------------------- messages (JSON over MQTT)
    // Topics under bg/dungeondraft/v1/:
    //   open/<CODE>   retained: an open room for the lobby list (empty payload = gone)
    //   r/<CODE>/u    players -> host (CoopUp)
    //   r/<CODE>/d    host -> players (CoopMsg: state or walk)
    //   daily/<yyyymmdd>/<pid>  retained: a Daily Dungeon score

    [Serializable] public class CoopPlayer
    {
        public string pid, name, hero = "rogue";
        public bool done, gone, away;              // away: not heard from for a while (app in the background)
        public int hp, max, level;
    }

    [Serializable] public class CoopPlace { public int x, y, owner; public string card; }

    [Serializable] public class CoopState
    {
        public string code, host;
        public int phase;              // 0 lobby, 1 build, 2 waiting for runs, 3 camp, 4 over
        public int seed, floor = 1, turn, walkId, rev;
        public bool won, wiped;
        public List<CoopPlayer> players = new List<CoopPlayer>();
        public List<CoopPlace> board = new List<CoopPlace>();
        public List<string> campDone = new List<string>();
        public string note;            // a line for everyone ("Maria left")
        // Duel (2 players): one builds the other's floor with the other's own hand, then that hero walks it
        public string mode = "coop";   // "coop" or "duel"
        public int builder, walker, half;
        public List<string> duelHand = new List<string>();
        public bool handIn;
        public string winner;          // pid of the duel's winner
        public string why;             // how the duel ended
        public bool Duel => mode == "duel";
        /// <summary>No free spot left that touches the dungeon (a big hand can't always all go down).</summary>
        public bool GridFull { get { var b = MakeBoard(null); for (int x = 0; x < GameInfo.GridW; x++) for (int y = 0; y < GameInfo.GridH; y++) if (b.CanPlace(new Vector2Int(x, y))) return false; return true; } }
        public const int DuelFloors = 10;

        public int Index(string pid) { for (int i = 0; i < players.Count; i++) if (players[i].pid == pid) return i; return -1; }
        public int Active { get { int n = 0; foreach (var p in players) if (!p.gone) n++; return n; } }
        public CoopPlayer Leader { get { var act = new List<CoopPlayer>(); foreach (var p in players) if (!p.gone) act.Add(p); return act.Count == 0 ? null : act[floor % act.Count]; } }

        /// <summary>Changes whenever a room is placed or swapped.</summary>
        public string BoardSig()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var c in board) sb.Append(c.x).Append(c.y).Append(c.card).Append(';');
            return sb.ToString();
        }

        public Board MakeBoard(string boss)
        {
            var b = new Board { boss = boss };
            foreach (var c in board) b.Place(new Vector2Int(c.x, c.y), c.card);
            return b;
        }
    }

    [Serializable] public class CoopWalk
    {
        public int walkId, floor;
        public List<Vector2Int> route = new List<Vector2Int>();
        public List<Ev> evs = new List<Ev>();
        public List<string> runs = new List<string>();      // in player order (gone players: empty)
        public List<string> pids = new List<string>();
        public bool died, victory;
        public int souls, gold, xp, over, elitesKilled, events, legendaries;
        public List<string> bosses = new List<string>();
        public string killer;

        public FloorResult Result()
        {
            var r = new FloorResult { died = died, victory = victory, souls = souls, gold = gold, xp = xp, over = over, killer = killer, elitesKilled = elitesKilled, events = events, legendaries = legendaries };
            r.bosses.AddRange(bosses);
            return r;
        }
    }

    [Serializable] public class CoopMsg
    {
        public string t;               // "state", "walk", "closed"
        public CoopState st;
        public CoopWalk walk;
    }

    [Serializable] public class CoopUp
    {
        public string t;               // join, hero, leave, start, place, done, run, camp, hb
        public string pid, name, hero, card, run;
        public int x, y, floor;
    }

    [Serializable] public class CoopOpen { public string code, host, mode = "coop"; public int n, max = 4; public long t; }

    [Serializable] public class DailyScore { public string pid, name, hero, ver, proof; public int day, floor, souls; public bool won; public long t; }

    public static class CoopNet
    {
        public const string Root = "bg/dungeondraft/v1/";
        public static string Up(string code) => Root + "r/" + code + "/u";
        public static string Down(string code) => Root + "r/" + code + "/d";
        public static string Open(string code) => Root + "open/" + code;
        public static string DailyTopic(int day, string pid) => Root + "daily/" + day + "/" + pid;
        public static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        public static string NewCode(System.Random rng)
        {
            const string a = "ABCDEFGHJKLMNPQRSTUVWXYZ";
            var c = new char[4];
            for (int i = 0; i < 4; i++) c[i] = a[rng.Next(a.Length)];
            return new string(c);
        }

        /// <summary>The run everyone plans the route with: the leader's personality, the shared seed and floor.</summary>
        public static RunState LeaderRun(CoopState st, string mode = "coop")
        {
            var l = st.Duel ? (st.walker < st.players.Count ? st.players[st.walker] : null) : st.Leader;
            var r = new RunState { hero = l != null ? l.hero : "rogue", floor = st.floor, seed = st.seed, mode = mode };
            r.Fix();
            return r;
        }
    }

    /// <summary>
    /// The host's side of a Party run: keeps the room, checks turns, runs the party's walk and moves everyone to the next floor.
    /// It only sees messages and sends messages, so it can be tested without the game around it.
    /// </summary>
    public class CoopHost
    {
        public CoopState st = new CoopState();
        public Action<CoopMsg> send;                    // publish to r/<code>/d
        public Action<CoopOpen> sendOpen;               // publish to open/<code> (null = remove)
        public Meta meta;
        readonly Dictionary<string, string> runs = new Dictionary<string, string>();
        readonly Dictionary<string, float> seen = new Dictionary<string, float>();
        public CoopWalk lastWalk;
        public bool NoDrops;                             // loopback test: never drop silent players
        public const float DropAfter = 120f;             // a player away this long leaves the game

        /// <summary>The host's own app was in the background: don't count that time against the others.</summary>
        public void Resume(float now)
        {
            var keys = new List<string>(seen.Keys);
            foreach (var k in keys) seen[k] = now;
            Broadcast(now);
        }
        float lastBroadcast;

        public CoopHost(string code, CoopPlayer me, int seed, Meta meta)
        {
            st.code = code; st.host = me.pid; st.seed = seed;
            st.players.Add(me);
            this.meta = meta;
        }

        void Broadcast(float now)
        {
            st.rev++;
            lastBroadcast = now;
            send?.Invoke(new CoopMsg { t = "state", st = st });
            if (st.phase == 0) sendOpen?.Invoke(new CoopOpen { code = st.code, host = st.players.Count > 0 ? st.players[0].name : "?", n = st.players.Count, max = st.Duel ? 2 : 4, mode = st.mode, t = CoopNet.Now });
        }

        /// <summary>Call often: drops players who went silent, re-sends the state every few seconds.</summary>
        public void Tick(float now)
        {
            if (st.phase == 4) return;
            bool changed = false;
            foreach (var p in st.players)
            {
                if (p.gone || p.pid == st.host || NoDrops) continue;
                if (!seen.TryGetValue(p.pid, out float t)) { seen[p.pid] = now; continue; }
                bool away = now - t > 12f;
                if (away != p.away) { p.away = away; changed = true; if (away) st.note = p.name + " is away…"; }
                if (now - t > DropAfter) { changed |= Drop(p, now); }
            }
            if (changed || now - lastBroadcast > 8f) Broadcast(now);
        }

        bool Drop(CoopPlayer p, float now)
        {
            if (st.phase == 0) { st.players.Remove(p); st.note = p.name + " left"; return true; }
            p.gone = true; p.done = true;
            st.note = p.name + " left the party";
            if (st.Duel)
            {
                st.phase = 4;
                foreach (var o in st.players) if (o != p) st.winner = o.pid;
                st.why = p.name + " left the duel";
                return true;
            }
            runs.Remove(p.pid);
            if (st.Active == 0) { st.phase = 4; return true; }
            if (st.phase == 1 && st.players[st.turn] == p) NextTurn();
            if (st.phase == 1 && AllDone()) st.phase = 2;
            TryWalk(now);
            TryNextFloor();
            return true;
        }

        bool AllDone() { foreach (var p in st.players) if (!p.gone && !p.done) return false; return true; }

        void NextTurn()
        {
            int n = st.players.Count;
            for (int k = 1; k <= n; k++)
            {
                int i = (st.turn + k) % n;
                if (!st.players[i].gone && !st.players[i].done) { st.turn = i; return; }
            }
        }

        public void Handle(CoopUp u, float now)
        {
            if (u == null || string.IsNullOrEmpty(u.pid)) return;
            bool wasAway = seen.TryGetValue(u.pid, out float lastSeen) && now - lastSeen > 12f;
            seen[u.pid] = now;
            int me = st.Index(u.pid);
            if (me >= 0 && (wasAway || st.players[me].away))
            {
                // back from the background: they may have missed the walk, so send it again (same walkId, phones ignore repeats)
                st.players[me].away = false;
                st.note = st.players[me].name + " is back";
                if (lastWalk != null && lastWalk.walkId == st.walkId && (st.phase == 3 || st.phase == 4)) send?.Invoke(new CoopMsg { t = "walk", walk = lastWalk });
                Broadcast(now);
            }
            switch (u.t)
            {
                case "hb": return;
                case "join":
                    if (me >= 0) { st.players[me].gone = false; Broadcast(now); return; }
                    if (st.phase != 0 || st.players.Count >= (st.Duel ? 2 : 4)) { Broadcast(now); return; }
                    st.players.Add(new CoopPlayer { pid = u.pid, name = Clean(u.name), hero = u.hero ?? "rogue" });
                    st.note = Clean(u.name) + " joined";
                    break;
                case "hero":
                    if (me < 0 || st.phase != 0) return;
                    st.players[me].hero = u.hero;
                    break;
                case "leave":
                    if (me < 0) return;
                    if (u.pid == st.host) { Close(); return; }
                    Drop(st.players[me], now);
                    break;
                case "start":
                    if (u.pid != st.host || st.phase != 0 || st.players.Count < 2) return;
                    if (st.Duel && st.players.Count != 2) return;
                    sendOpen?.Invoke(null);
                    if (st.Duel) { st.half = 0; StartDuelHalf(); st.note = "The duel begins"; }
                    else { StartFloor(); st.note = "The party sets out"; }
                    break;
                case "hand":
                    if (!st.Duel || st.phase != 1 || me != st.walker || st.handIn) return;
                    st.duelHand = new List<string>((u.card ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
                    st.duelHand.RemoveAll(c => !Db.Cards.ContainsKey(c));
                    st.handIn = true;
                    break;
                case "undo":
                {
                    if (!st.Duel || st.phase != 1 || me != st.builder || st.board.Count == 0) return;
                    var last = st.board[st.board.Count - 1];
                    // only take back a room whose removal keeps the rest linked to the entrance
                    var b = st.MakeBoard(null);
                    if (!b.CanRemove(new Vector2Int(last.x, last.y))) return;
                    st.board.RemoveAt(st.board.Count - 1);
                    st.duelHand.Add(last.card);
                    break;
                }
                case "place" when st.Duel:
                {
                    if (st.phase != 1 || me != st.builder || !st.handIn || !st.duelHand.Contains(u.card ?? "")) return;
                    var b = st.MakeBoard(null);
                    var p = new Vector2Int(u.x, u.y);
                    if (!b.CanPlace(p)) { Broadcast(now); return; }
                    st.board.Add(new CoopPlace { x = u.x, y = u.y, owner = me, card = u.card });
                    st.duelHand.Remove(u.card);
                    break;
                }
                case "take" when st.Duel:
                {
                    // the builder takes a room back into the rival's hand (the rest must stay linked)
                    if (st.phase != 1 || me != st.builder || !st.handIn) return;
                    int at = st.board.FindIndex(c => c.x == u.x && c.y == u.y);
                    if (at < 0 || !st.MakeBoard(null).CanRemove(new Vector2Int(u.x, u.y))) { Broadcast(now); return; }
                    st.duelHand.Add(st.board[at].card);
                    st.board.RemoveAt(at);
                    break;
                }
                case "take":
                {
                    // take one of your own rooms back on your turn; it counts as your turn
                    if (st.phase != 1 || me != st.turn || st.players[me].done) return;
                    int at = st.board.FindIndex(c => c.x == u.x && c.y == u.y);
                    if (at < 0 || st.board[at].owner != me || !st.MakeBoard(null).CanRemove(new Vector2Int(u.x, u.y))) { Broadcast(now); return; }
                    st.board.RemoveAt(at);
                    NextTurn();
                    break;
                }
                case "swap" when st.Duel:
                {
                    // the builder swaps a placed room for one in the rival's hand; the old room goes back to that hand
                    if (st.phase != 1 || me != st.builder || !st.handIn || !st.duelHand.Contains(u.card ?? "")) return;
                    int at = st.board.FindIndex(c => c.x == u.x && c.y == u.y);
                    if (at < 0) return;
                    string old = st.board[at].card;
                    st.board[at].card = u.card;
                    st.duelHand.Remove(u.card);
                    st.duelHand.Add(old);
                    break;
                }
                case "done" when st.Duel:
                    if (st.phase != 1 || me != st.builder || !st.handIn || (st.duelHand.Count > 0 && !st.GridFull)) return;
                    if (!st.MakeBoard(null).ReachesExit()) { st.note = "The path must reach the exit"; break; }
                    st.phase = 2;
                    break;
                case "camp" when st.Duel:
                    if (st.phase != 3 || me != st.walker || u.floor != st.floor) return;
                    st.half++;
                    if (st.half % 2 == 0 && st.floor >= CoopState.DuelFloors) EndDuelOnHp();
                    else StartDuelHalf();
                    break;
                case "place":
                {
                    if (st.phase != 1 || me != st.turn || st.players[me].done) return;
                    var b = st.MakeBoard(null);
                    var p = new Vector2Int(u.x, u.y);
                    if (!Db.Cards.ContainsKey(u.card ?? "") || !b.CanPlace(p)) { Broadcast(now); return; }
                    st.board.Add(new CoopPlace { x = u.x, y = u.y, owner = me, card = u.card });
                    NextTurn();
                    break;
                }
                case "swap":
                {
                    // swap one of your own rooms for a card from your hand; it counts as your turn
                    if (st.phase != 1 || me != st.turn || st.players[me].done || !Db.Cards.ContainsKey(u.card ?? "")) return;
                    int at = st.board.FindIndex(c => c.x == u.x && c.y == u.y);
                    if (at < 0 || st.board[at].owner != me) { Broadcast(now); return; }
                    st.board[at].card = u.card;
                    NextTurn();
                    break;
                }
                case "done":
                    if (st.phase != 1 || me < 0) return;
                    st.players[me].done = true;
                    if (AllDone())
                    {
                        if (!st.MakeBoard(null).ReachesExit())
                        {
                            // nobody can finish the path: everyone gets another go
                            foreach (var pl in st.players) if (!pl.gone) pl.done = false;
                            st.note = "The path doesn't reach the exit yet";
                        }
                        else st.phase = 2;
                    }
                    else if (st.turn == me) NextTurn();
                    break;
                case "run":
                    if (st.phase != 2 || me < 0 || u.floor != st.floor) return;
                    runs[u.pid] = u.run;
                    TryWalk(now);
                    break;
                case "camp":
                    if (st.phase != 3 || me < 0 || u.floor != st.floor) return;
                    if (!st.campDone.Contains(u.pid)) st.campDone.Add(u.pid);
                    TryNextFloor();
                    break;
            }
            Broadcast(now);
        }

        static string Clean(string s)
        {
            s = (s ?? "Hero").Trim();
            if (s.Length > 14) s = s.Substring(0, 14);
            return s.Length == 0 ? "Hero" : s;
        }

        void StartFloor()
        {
            st.phase = 1;
            st.board.Clear();
            st.campDone.Clear();
            foreach (var p in st.players) p.done = p.gone;
            // the builder after the last floor's leader starts
            st.turn = st.floor % Math.Max(1, st.players.Count);
            if (st.players[st.turn].gone) NextTurn();
        }

        void TryWalk(float now)
        {
            if (st.phase != 2) return;
            if (st.Duel) { DuelWalk(now); return; }
            foreach (var p in st.players) if (!p.gone && !runs.ContainsKey(p.pid)) return;
            var party = new List<RunState>();
            var order = new List<int>();
            for (int i = 0; i < st.players.Count; i++)
            {
                var p = st.players[i];
                if (p.gone) continue;
                RunState r = null;
                try { r = JsonUtility.FromJson<RunState>(runs[p.pid]); } catch { }
                if (r == null) continue;
                r.Fix();
                r.partySize = st.Active;
                party.Add(r);
                order.Add(i);
            }
            runs.Clear();
            if (party.Count == 0) return;
            var lead = CoopNet.LeaderRun(st);
            var board = st.MakeBoard(lead.BossId);
            var route = board.PlanRoute(lead, lead.Rng(9));
            var sim = new Sim(party, board, meta ?? new Meta());
            sim.Run(route);
            var w = new CoopWalk { walkId = ++st.walkId, floor = st.floor, route = route, evs = sim.events, died = sim.result.died, victory = sim.result.victory };
            var res = sim.result;
            w.souls = res.souls; w.gold = res.gold; w.xp = res.xp; w.over = res.over; w.killer = res.killer;
            w.elitesKilled = res.elitesKilled; w.events = res.events; w.legendaries = res.legendaries; w.bosses.AddRange(res.bosses);
            // events carry the index inside the party; map them back to player slots
            foreach (var e in w.evs) e.hero = e.hero >= 0 && e.hero < order.Count ? order[e.hero] : 0;
            for (int i = 0; i < st.players.Count; i++) { w.runs.Add(""); w.pids.Add(st.players[i].pid); }
            for (int k = 0; k < party.Count; k++)
            {
                w.runs[order[k]] = JsonUtility.ToJson(party[k]);
                var pl = st.players[order[k]];
                pl.hp = party[k].hp; pl.max = party[k].MaxHp; pl.level = party[k].level;
            }
            lastWalk = w;
            send?.Invoke(new CoopMsg { t = "walk", walk = w });
            if (w.died || w.victory) { st.phase = 4; st.won = w.victory; st.wiped = w.died; }
            else { st.phase = 3; st.campDone.Clear(); }
        }

        void TryNextFloor()
        {
            if (st.phase != 3) return;
            foreach (var p in st.players) if (!p.gone && !st.campDone.Contains(p.pid)) return;
            st.floor++;
            StartFloor();
        }

        // ---------------------------------------------------------------- duel
        void StartDuelHalf()
        {
            st.phase = 1;
            st.board.Clear();
            st.duelHand.Clear();
            st.handIn = false;
            st.walker = st.half % 2 == 0 ? 1 : 0;     // the guest's hero walks first
            st.builder = 1 - st.walker;
            st.turn = st.builder;
            st.floor = st.half / 2 + 1;
            foreach (var p in st.players) p.done = false;
        }

        void DuelWalk(float now)
        {
            var w = st.players[st.walker];
            if (!runs.TryGetValue(w.pid, out var js)) return;
            runs.Clear();
            RunState r = null;
            try { r = JsonUtility.FromJson<RunState>(js); } catch { }
            if (r == null) return;
            r.Fix();
            r.partySize = 1;
            var board = st.MakeBoard(r.BossId);
            var route = board.PlanRoute(r, r.Rng(9));
            var sim = new Sim(r, board, meta ?? new Meta());
            sim.Run(route);
            var res = sim.result;
            var cw = new CoopWalk { walkId = ++st.walkId, floor = st.floor, route = route, evs = sim.events, died = res.died, victory = false };
            cw.souls = res.souls; cw.gold = res.gold; cw.xp = res.xp; cw.over = res.over; cw.killer = res.killer;
            cw.elitesKilled = res.elitesKilled; cw.events = res.events; cw.legendaries = res.legendaries; cw.bosses.AddRange(res.bosses);
            foreach (var e in cw.evs) e.hero = st.walker;
            for (int i = 0; i < st.players.Count; i++) { cw.runs.Add(i == st.walker ? JsonUtility.ToJson(r) : ""); cw.pids.Add(st.players[i].pid); }
            w.hp = r.hp; w.max = r.MaxHp; w.level = r.level;
            lastWalk = cw;
            if (res.died)
            {
                st.phase = 4;
                st.winner = st.players[st.builder].pid;
                st.why = w.name + "'s hero fell on floor " + st.floor + (res.killer != null ? " to " + res.killer : "");
            }
            else st.phase = 3;
            send?.Invoke(new CoopMsg { t = "walk", walk = cw });
        }

        void EndDuelOnHp()
        {
            st.phase = 4;
            var a = st.players[0]; var b = st.players[1];
            float fa = a.max > 0 ? a.hp / (float)a.max : 0f, fb = b.max > 0 ? b.hp / (float)b.max : 0f;
            st.winner = fa >= fb ? a.pid : b.pid;
            st.why = "Both heroes cleared floor " + CoopState.DuelFloors + "; " + (fa >= fb ? a.name : b.name) + " has more HP left";
        }

        public void Close()
        {
            st.phase = 4;
            sendOpen?.Invoke(null);
            send?.Invoke(new CoopMsg { t = "closed" });
        }
    }
}
