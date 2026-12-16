using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using DungeonDraft;
using UnityEngine;

// Three players (one hosting) play a Party run over a real MQTT broker, as bots.
// Checks: joining, turns, walking together, camp, next floors, the end; no stalls, no exceptions.
static class Program
{
    static string Host = "127.0.0.1";
    static int Port = 1884;
    static readonly List<string> log = new List<string>();
    static int errors;

    static void Main(string[] args)
    {
        if (args.Length > 0) Host = args[0];
        if (args.Length > 1) Port = int.Parse(args[1]);
        int floors = args.Length > 2 ? int.Parse(args[2]) : 6;
        var code = CoopNet.NewCode(new System.Random()) ;
        Console.WriteLine("room " + code + " on " + Host + ":" + Port);

        var hostNet = new MiniMqtt { Host = Host, Port = Port };
        if (!hostNet.Connect()) { Console.WriteLine("FAIL connect " + hostNet.error); Environment.Exit(1); }
        var meta = new Meta(); while (meta.sanctum.Count < Db.Sanctum.Count) meta.sanctum.Add(0);
        var host = new CoopHost(code, new CoopPlayer { pid = "P0", name = "Host", hero = "paladin" }, 4242, meta);
        host.send = m => hostNet.Publish(CoopNet.Down(code), JsonUtility.ToJson(m));
        host.sendOpen = o => hostNet.Publish(CoopNet.Open(code), o == null ? "" : JsonUtility.ToJson(o), true);
        hostNet.Subscribe(CoopNet.Up(code));

        var bots = new List<Bot> { new Bot("P0", "Host", "paladin", code), new Bot("P1", "Maria", "wizard", code), new Bot("P2", "Nikos", "rogue", code) };
        foreach (var b in bots) if (!b.net.Connect()) { Console.WriteLine("FAIL bot connect"); Environment.Exit(1); }
        Thread.Sleep(300);
        // the lobby list sees the open room
        var lobby = new MiniMqtt { Host = Host, Port = Port }; lobby.Connect(); lobby.Subscribe(CoopNet.Root + "open/+");
        foreach (var b in bots.Skip(1)) b.Send(new CoopUp { t = "join", name = b.name, hero = b.hero });
        bots[0].Send(new CoopUp { t = "hb" });

        var sw = System.Diagnostics.Stopwatch.StartNew();
        bool started = false, sawOpen = false;
        float lastProgress = 0f; int lastRev = -1;
        while (sw.Elapsed.TotalSeconds < 240)
        {
            float now = (float)sw.Elapsed.TotalSeconds;
            while (hostNet.Poll(out var t, out var p))
            {
                try { host.Handle(JsonUtility.FromJson<CoopUp>(p), now); } catch (Exception e) { Err("host: " + e); }
            }
            host.Tick(now);
            while (lobby.Poll(out var lt, out var lp)) if (lp.Length > 0 && lp.Contains(code)) sawOpen = true;
            foreach (var b in bots) b.Step(now);
            if (!started && host.st.players.Count == 3 && host.st.phase == 0) { bots[0].Send(new CoopUp { t = "start" }); started = true; log.Add("start"); }
            if (host.st.rev != lastRev) { lastRev = host.st.rev; lastProgress = now; }
            if (now - lastProgress > 20f) { Err($"STALL phase {host.st.phase} floor {host.st.floor} turn {host.st.turn} done {string.Join(",", host.st.players.Select(x => x.done))}"); break; }
            if (host.st.phase == 4 || host.st.floor > floors) break;
            Thread.Sleep(15);
        }
        if (!sawOpen) Err("lobby never saw the open room");
        foreach (var b in bots) { if (b.walks == 0) Err(b.name + " saw no walk"); if (b.errors.Count > 0) { errors += b.errors.Count; foreach (var e in b.errors) Console.WriteLine(b.name + ": " + e); } }
        int expectedWalks = bots.Min(b => b.walks);
        Console.WriteLine($"floors reached {host.st.floor}, phase {host.st.phase}, walks {string.Join("/", bots.Select(b => b.walks))}, events {host.lastWalk?.evs.Count}, party HP {string.Join(" ", host.st.players.Select(p => p.hp + "/" + p.max))}");
        // the walk's events must name every hero at least once (everyone took part)
        if (host.lastWalk != null)
            for (int i = 0; i < 3; i++) if (!host.lastWalk.evs.Any(e => e.hero == i)) Err("no events for hero " + i);
        // all players saw the same final board
        var boards = bots.Select(b => b.lastBoardSig).Distinct().Count();
        if (boards > 1) Err("players disagree on the board");
        foreach (var l in log.Take(30)) Console.WriteLine("  " + l);
        Console.WriteLine(errors == 0 ? "COOP TEST OK" : "COOP TEST FAILED: " + errors);
        Environment.Exit(errors == 0 ? 0 : 1);
    }

    static void Err(string s) { errors++; Console.WriteLine("ERROR " + s); }

    class Bot
    {
        public readonly string pid, name, hero, code;
        public readonly MiniMqtt net;
        public RunState run;
        CoopState st;
        Meta meta = new Meta();
        int myFloor, lastWalk, sentRunFloor, sentCampFloor;
        float lastHb, lastAct;
        public int walks;
        public string lastBoardSig = "";
        public readonly List<string> errors = new List<string>();
        readonly System.Random rng;

        public Bot(string pid, string name, string hero, string code)
        {
            this.pid = pid; this.name = name; this.hero = hero; this.code = code;
            rng = new System.Random(pid.GetHashCode());
            while (meta.sanctum.Count < Db.Sanctum.Count) meta.sanctum.Add(0);
            net = new MiniMqtt { Host = Program.Host, Port = Program.Port };
            net.Subscribe(CoopNet.Down(code));
        }

        public void Send(CoopUp u) { u.pid = pid; net.Publish(CoopNet.Up(code), JsonUtility.ToJson(u)); }

        public void Step(float now)
        {
            if (now - lastHb > 5f) { lastHb = now; Send(new CoopUp { t = "hb" }); }
            while (net.Poll(out var t, out var p))
            {
                CoopMsg m;
                try { m = JsonUtility.FromJson<CoopMsg>(p); } catch (Exception e) { errors.Add("bad msg " + e.Message); continue; }
                if (m.t == "state") OnState(m.st);
                else if (m.t == "walk") OnWalk(m.walk);
            }
            Act(now);
        }

        void OnState(CoopState s)
        {
            st = s;
            int me = s.Index(pid);
            if (me < 0) return;
            if (s.phase == 1 && run == null)
            {
                var h = Db.Heroes.Find(x => x.id == s.players[me].hero);
                run = RunState.New(h, meta, s.seed);
                run.mode = "coop"; run.partySize = s.Active;
                run.DrawHand(meta);
                myFloor = s.floor;
            }
            else if (s.phase == 1 && run != null && s.floor != myFloor)
            {
                // next floor: my own descend
                int oa = run.Act; run.floor = s.floor; if (run.Act != oa) run.EnterAct(run.Act);
                var c = run.CurseForFloor(); if (c != null) run.deck.Add(c);
                run.partySize = s.Active;
                run.DrawHand(meta);
                myFloor = s.floor;
            }
            // confirmed placements leave my hand
            if (s.phase == 1 && run != null && pending != null)
            {
                int mine = s.board.Count(c => c.owner == me);
                if (mine > placedCount) { run.hand.Remove(pending); placedCount = mine; pending = null; }
                else if (s.turn != me) pending = null;
            }
            lastBoardSig = string.Join(";", s.board.Select(c => c.x + "," + c.y + c.card));
        }

        string pending; int placedCount; int boardFloor;

        void OnWalk(CoopWalk w)
        {
            if (w.walkId == lastWalk) return;
            lastWalk = w.walkId;
            walks++;
            int me = w.pids.IndexOf(pid);
            if (me < 0 || string.IsNullOrEmpty(w.runs[me])) { errors.Add("my run missing from the walk"); return; }
            run = JsonUtility.FromJson<RunState>(w.runs[me]);
            run.Fix();
            if (run.floor != w.floor) errors.Add("floor mismatch " + run.floor + " vs " + w.floor);
            if (w.died || w.victory) { log.Add(name + ": run over, died " + w.died); return; }
            if (run.hp <= 0) run.hp = Mathf.Max(1, Mathf.CeilToInt(run.MaxHp * 0.3f));   // revive at camp
            run.MakeRewards(meta);
            if (run.offer.Count > 0) run.deck.Add(run.offer[0]);
            while (run.pendingPerks > 0) { run.MakePerkOffer(); run.ApplyPerk(run.perkOffer[0]); run.pendingPerks--; }
            log.Add($"{name}: floor {w.floor} walked, hp {run.hp}/{run.MaxHp}, lvl {run.level}, gold {run.gold}");
        }

        void Act(float now)
        {
            if (st == null || run == null || now - lastAct < 0.15f) return;
            int me = st.Index(pid);
            if (me < 0) return;
            if (st.phase == 1 && st.floor != boardFloor) { boardFloor = st.floor; placedCount = 0; pending = null; }
            if (st.phase == 1 && st.turn == me && !st.players[me].done && pending == null && myFloor == st.floor)
            {
                lastAct = now;
                var b = st.MakeBoard(null);
                // a winding path first, then anywhere
                var spots = new[] { new Vector2Int(1, 1), new Vector2Int(0, 1), new Vector2Int(0, 2), new Vector2Int(0, 3), new Vector2Int(1, 3), new Vector2Int(2, 1), new Vector2Int(2, 2), new Vector2Int(2, 3), new Vector2Int(1, 2) };
                bool curses = run.hand.Any(c => Db.Cards[c].type == CardType.Curse);
                if (run.hand.Count == 0 || (b.ReachesExit() && !curses && rng.Next(3) == 0)) { Send(new CoopUp { t = "done" }); return; }
                foreach (var p in spots)
                    if (b.CanPlace(p))
                    {
                        var card = run.hand.FirstOrDefault(c => Db.Cards[c].type == CardType.Curse) ?? run.hand[rng.Next(run.hand.Count)];
                        pending = card;
                        Send(new CoopUp { t = "place", card = card, x = p.x, y = p.y });
                        return;
                    }
                Send(new CoopUp { t = "done" });
            }
            else if (st.phase == 2 && sentRunFloor != st.floor)
            {
                sentRunFloor = st.floor;
                run.hand.Clear();
                Send(new CoopUp { t = "run", floor = st.floor, run = JsonUtility.ToJson(run) });
            }
            else if (st.phase == 3 && sentCampFloor != st.floor && lastWalk > 0)
            {
                sentCampFloor = st.floor;
                Send(new CoopUp { t = "camp", floor = st.floor });
            }
        }
    }
}
