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
        if (args.Length > 0 && args[0] == "dailycheck") { DailyCheck(); return; }
        if (args.Length > 0) Host = args[0];
        if (args.Length > 1) Port = int.Parse(args[1]);
        int floors = args.Length > 2 ? int.Parse(args[2]) : 6;
        if (args.Length > 3 && args[3] == "cloud") { CloudTest(); return; }
        bool duel = args.Length > 3 && args[3] == "duel";
        bool away = args.Length > 3 && args[3] == "away";
        var code = CoopNet.NewCode(new System.Random()) ;
        Console.WriteLine("room " + code + " on " + Host + ":" + Port);

        var hostNet = new MiniMqtt { Host = Host, Port = Port };
        if (!hostNet.Connect()) { Console.WriteLine("FAIL connect " + hostNet.error); Environment.Exit(1); }
        var meta = new Meta(); while (meta.sanctum.Count < Db.Sanctum.Count) meta.sanctum.Add(0);
        var host = new CoopHost(code, new CoopPlayer { pid = "P0", name = "Host", hero = "paladin" }, 4242, meta);
        host.send = m => hostNet.Publish(CoopNet.Down(code), JsonUtility.ToJson(m));
        host.sendOpen = o => hostNet.Publish(CoopNet.Open(code), o == null ? "" : JsonUtility.ToJson(o), true);
        hostNet.Subscribe(CoopNet.Up(code));
        if (duel) host.st.mode = "duel";

        var bots = new List<Bot> { new Bot("P0", "Host", "paladin", code), new Bot("P1", "Maria", "wizard", code) };
        if (!duel) bots.Add(new Bot("P2", "Nikos", "rogue", code));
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
            foreach (var b in bots)
            {
                // "away": the third player's app goes to the background on floor 2 for 30 s, then comes back
                if (away && b.pid == "P2" && b.awayUntil == 0f && host.st.floor == 2 && host.st.phase == 1) { b.awayUntil = now + 30f; b.net.Close(); log.Add("Nikos goes away"); }
                if (b.awayUntil > 0f && now < b.awayUntil) continue;
                if (b.awayUntil > 0f && !b.back) { b.back = true; b.net.Connect(); b.Send(new CoopUp { t = "hb" }); log.Add("Nikos is back"); }
                b.Step(now);
            }
            if (!started && host.st.players.Count == bots.Count && host.st.phase == 0) { bots[0].Send(new CoopUp { t = "start" }); started = true; log.Add("start"); }
            if (host.st.rev != lastRev) { lastRev = host.st.rev; lastProgress = now; }
            if (now - lastProgress > 20f) { Err($"STALL phase {host.st.phase} floor {host.st.floor} turn {host.st.turn} done {string.Join(",", host.st.players.Select(x => x.done))}"); break; }
            if (host.st.phase == 4 || (!duel && host.st.floor > floors)) break;
            Thread.Sleep(15);
        }
        if (!sawOpen) Err("lobby never saw the open room");
        if (away && host.st.players.Any(p => p.gone)) Err("the player who went away was dropped");
        if (away && host.st.floor < 4 && host.st.phase != 4) Err("the game didn't go on after the player came back");
        Console.WriteLine("swaps " + string.Join("/", bots.Select(b => b.swaps)) + ", take-backs " + string.Join("/", bots.Select(b => b.takes)) + ", refused-swap checks " + bots.Sum(b => b.badSwapsTried));
        if (bots.Sum(b => b.takes) == 0) Err("no room was taken back");
        if (bots.Sum(b => b.swaps) == 0) Err("no room was swapped");
        foreach (var b in bots) { if (b.walks == 0) Err(b.name + " saw no walk"); if (b.errors.Count > 0) { errors += b.errors.Count; foreach (var e in b.errors) Console.WriteLine(b.name + ": " + e); } }
        int expectedWalks = bots.Min(b => b.walks);
        Console.WriteLine($"floors reached {host.st.floor}, phase {host.st.phase}, walks {string.Join("/", bots.Select(b => b.walks))}, events {host.lastWalk?.evs.Count}, party HP {string.Join(" ", host.st.players.Select(p => p.hp + "/" + p.max))}");
        // the walk's events must name every hero at least once (everyone took part)
        if (host.lastWalk != null && !duel)
            for (int i = 0; i < 3; i++) if (!host.lastWalk.evs.Any(e => e.hero == i)) Err("no events for hero " + i);
        if (duel)
        {
            Console.WriteLine($"debug: handIn {host.st.handIn} hand {host.st.duelHand.Count} board {host.st.board.Count} walker {host.st.walker} builder {host.st.builder} note {host.st.note}");
            Console.WriteLine($"duel over: phase {host.st.phase}, round {host.st.floor}, half {host.st.half}, winner {host.st.winner}: {host.st.why}");
            if (host.st.phase != 4 || string.IsNullOrEmpty(host.st.winner)) Err("duel did not finish with a winner");
            if (host.st.half < 1) Err("duel never swapped builder and walker");
        }
        // all players saw the same final board
        var boards = bots.Select(b => b.lastBoardSig).Distinct().Count();
        if (boards > 1) Err("players disagree on the board");
        foreach (var l in log.Take(30)) Console.WriteLine("  " + l);
        Console.WriteLine(errors == 0 ? "COOP TEST OK" : "COOP TEST FAILED: " + errors);
        Environment.Exit(errors == 0 ? 0 : 1);
    }

    static void Err(string s) { errors++; Console.WriteLine("ERROR " + s); }

    /// <summary>Plays Dailies with a simple bot, records them like the game does, and checks the replay: honest scores pass, edited ones fail.</summary>
    /// <summary>
    /// Cloud save with an account, on the real broker, done the way the game does it: phone A creates an account
    /// (the name must be free) and posts a sealed save; phone B signs in, opens the save; a wrong password fails;
    /// the recovery key sets a new password. Test data is removed at the end.
    /// </summary>
    static string Fetch(MiniMqtt m, string topic, int secs)
    {
        m.Subscribe(topic);
        var until = DateTime.UtcNow.AddSeconds(secs);
        string got = null;
        while (DateTime.UtcNow < until && got == null) { if (m.Poll(out var t, out var p) && t == topic) got = p; else Thread.Sleep(30); }
        m.Unsubscribe(topic);
        return string.IsNullOrEmpty(got) ? null : got;
    }

    static void CloudTest()
    {
        string user = "test_" + new System.Random().Next(100000, 999999);
        string acctTopic = CoopNet.Root + "acct/" + CloudCrypto.UserId(user);
        string saveTopic = CoopNet.Root + "save/" + CloudCrypto.UserId(user);
        void Fail(string why) { Console.WriteLine("CLOUD TEST FAILED: " + why); Environment.Exit(1); }
        var a = new MiniMqtt { Host = Host, Port = Port };
        if (!a.Connect()) Fail("connect " + a.error);
        if (Fetch(a, acctTopic, 3) != null) Fail("fresh name already taken");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var acct = CloudCrypto.Create("secret1", out var key, out var rk);
        Console.WriteLine("account made in " + sw.ElapsedMilliseconds + " ms, recovery key " + rk.Substring(0, 4) + "-…");
        a.Publish(acctTopic, JsonUtility.ToJson(acct), true);
        string save = "{\"meta\":\"{}\",\"souls\":240,\"runs\":17}";
        a.Publish(saveTopic, "{\"v\":1,\"t\":1,\"s\":\"" + CloudCrypto.SealText(key, save) + "\"}", true);
        Thread.Sleep(800);
        a.Close();

        var b = new MiniMqtt { Host = Host, Port = Port };
        if (!b.Connect()) Fail("connect 2");
        if (Fetch(b, acctTopic, 6) == null) Fail("the name should now be taken");
        var got = JsonUtility.FromJson<CloudCrypto.Account>(Fetch(b, acctTopic, 6));
        if (CloudCrypto.SignIn(got, "wrong!") != null) Fail("wrong password accepted");
        var k2 = CloudCrypto.SignIn(got, "secret1");
        if (k2 == null) Fail("right password refused");
        string blob = Fetch(b, saveTopic, 6);
        if (blob == null) Fail("no save found");
        int i = blob.IndexOf("\"s\":\"") + 5;
        string sealedText = blob.Substring(i, blob.LastIndexOf('"') - i);
        if (CloudCrypto.OpenText(k2, sealedText) != save) Fail("save didn't open");
        if (blob.Contains("souls")) Fail("save readable without the key");
        var n = CloudCrypto.Recover(got, rk, "newpass1", out var k3);
        if (n == null || k3 == null) Fail("recovery key refused");
        b.Publish(acctTopic, JsonUtility.ToJson(n), true);
        Thread.Sleep(500);
        var got2 = JsonUtility.FromJson<CloudCrypto.Account>(Fetch(b, acctTopic, 6));
        if (CloudCrypto.SignIn(got2, "secret1") != null) Fail("old password still works after recovery");
        var k4 = CloudCrypto.SignIn(got2, "newpass1");
        if (k4 == null || CloudCrypto.OpenText(k4, sealedText) != save) Fail("new password doesn't open the save");
        // clean up the test account
        b.Publish(acctTopic, "", true); b.Publish(saveTopic, "", true);
        Thread.Sleep(400);
        b.Close();
        Console.WriteLine("CLOUD TEST OK (account " + user + ": create, name taken, sign in, wrong password, sealed save, recovery)");
    }

    static void DailyCheck()
    {
        int pass = 0, fail = 0, caught = 0, tampered = 0;
        var rng = new System.Random(5);
        var start = new DateTime(2026, 12, 1);
        for (int d = 0; d < 12; d++)
        {
            int day = int.Parse(start.AddDays(d).ToString("yyyyMMdd"));
            var meta = new Meta(); while (meta.sanctum.Count < Db.Sanctum.Count) meta.sanctum.Add(0);
            var run = RunState.New(Daily.HeroFor(day), meta, day, "daily");
            var proof = new DailyProof();
            bool won = false;
            while (true)
            {
                run.DrawHand(meta);
                var b = new Board { boss = run.BossId };
                var spots = new[] { new Vector2Int(1, 1), new Vector2Int(0, 1), new Vector2Int(0, 2), new Vector2Int(0, 3), new Vector2Int(1, 3), new Vector2Int(2, 1), new Vector2Int(2, 2), new Vector2Int(2, 3), new Vector2Int(1, 2) };
                foreach (var c in run.hand.ToList()) foreach (var p in spots) if (b.CanPlace(p)) { b.Place(p, c); run.hand.Remove(c); break; }
                if (!b.ReachesExit()) { foreach (var p in new[] { new Vector2Int(1, 2) }) if (b.CanPlace(p)) b.Place(p, run.deck[0]); }
                run.hand.Clear(); run.placed.Clear();
                proof.boards.Add(Daily.BoardCode(b)); proof.runs.Add(JsonUtility.ToJson(run));
                var sim = new Sim(run, b, new Meta());
                sim.Run(b.PlanRoute(run, run.Rng(9)));
                if (sim.result.died) break;
                if (sim.result.victory) { won = true; break; }
                run.MakeRewards(meta);
                if (run.offer.Count > 0) run.deck.Add(run.offer[0]);
                while (run.pendingPerks > 0) { run.MakePerkOffer(); run.ApplyPerk(run.perkOffer[0]); run.pendingPerks--; }
                run.floor = Daily.Next(run);
            }
            var score = new DailyScore { pid = "p", name = "bot", hero = run.hero, day = day, floor = run.ShownFloor, souls = run.souls, won = won };
            // the proof travels as JSON, like over the network
            var back = JsonUtility.FromJson<DailyProof>(JsonUtility.ToJson(proof));
            if (Daily.Verify(score, back, out string why)) pass++; else { fail++; Console.WriteLine($"  honest {day} rejected: {why}"); }
            // cheats: more souls, a better floor, and a stronger hero in the record
            var s2 = new DailyScore { pid = "p", name = "bot", hero = run.hero, day = day, floor = score.floor, souls = score.souls + 50, won = won };
            tampered++; if (!Daily.Verify(s2, back, out _)) caught++;
            if (!won) { var s3 = new DailyScore { pid = "p", name = "bot", hero = run.hero, day = day, floor = 5, souls = score.souls, won = true }; tampered++; if (!Daily.Verify(s3, back, out _)) caught++; }
            var r0 = JsonUtility.FromJson<RunState>(back.runs[back.runs.Count - 1]); r0.baseAtk += 40;
            var p2 = JsonUtility.FromJson<DailyProof>(JsonUtility.ToJson(back)); p2.runs[p2.runs.Count - 1] = JsonUtility.ToJson(r0);
            tampered++; if (!Daily.Verify(score, p2, out _)) caught++;
        }
        Console.WriteLine($"daily check: honest {pass} passed / {fail} rejected; cheats caught {caught} of {tampered}");
        Console.WriteLine(fail == 0 && caught == tampered ? "DAILY CHECK OK" : "DAILY CHECK FAILED");
        Environment.Exit(fail == 0 && caught == tampered ? 0 : 1);
    }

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
        public float awayUntil; public bool back;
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
            if (s.Duel) { DuelState(s, me); lastBoardSig = string.Join(";", s.board.Select(c => c.x + "," + c.y + c.card)); return; }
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
            // a confirmed swap: the new card leaves my hand and the old room comes back
            if (s.phase == 1 && run != null && pending != null && swapOld != null)
            {
                var at = s.board.FirstOrDefault(c => c.x == swapCell.x && c.y == swapCell.y);
                if (at != null && at.card == pending && at.owner == me)
                {
                    int i = run.hand.IndexOf(pending); if (i >= 0) run.hand[i] = swapOld;
                    swaps++; pending = null; swapOld = null;
                }
                else if (s.turn != me) { pending = null; swapOld = null; }
            }
            // a confirmed take-back: the room is gone from the board and comes back to my hand
            if (s.phase == 1 && run != null && takeCard != null)
            {
                if (!s.board.Any(c => c.x == takeCell.x && c.y == takeCell.y)) { run.hand.Add(takeCard); takes++; takeCard = null; placedCount = s.board.Count(c => c.owner == me); }
                else if (s.turn != me) takeCard = null;
            }
            // confirmed placements leave my hand
            if (s.phase == 1 && run != null && pending != null && swapOld == null)
            {
                int mine = s.board.Count(c => c.owner == me);
                if (mine > placedCount) { run.hand.Remove(pending); placedCount = mine; pending = null; }
                else if (s.turn != me) pending = null;
            }
            lastBoardSig = string.Join(";", s.board.Select(c => c.x + "," + c.y + c.card));
            // the host must refuse a swap of someone else's room
            if (badSwapLeft > 0 && s.phase == 1)
            {
                badSwapLeft--;
                var at = s.board.FirstOrDefault(c => c.x == badCell.x && c.y == badCell.y);
                if (at != null && at.card == badCard && at.owner != me && at.card != badOld) errors.Add("host let me swap someone else's room");
            }
        }

        string pending; int placedCount; int boardFloor;
        string swapOld; Vector2Int swapCell; string takeCard; Vector2Int takeCell; public int takes; float sentAt; public int swaps, badSwapsTried; int badSwapLeft; Vector2Int badCell; string badCard, badOld;
        int handHalf = -1, runHalf = -1, campHalf = -1, duelSwapHalf = -1, duelTakeHalf = -1;

        void DuelState(CoopState s, int me)
        {
            if (s.phase == 0) return;
            if (run == null)
            {
                var h = Db.Heroes.Find(x => x.id == s.players[me].hero);
                run = RunState.New(h, meta, s.seed);
                run.mode = "coop";
            }
        }

        void DuelAct(float now, int me)
        {
            if (run == null || now - lastAct < 0.12f) return;
            if (st.phase == 1 && st.walker == me && !st.handIn && handHalf != st.half)
            {
                lastAct = now;
                handHalf = st.half;
                int oa = run.Act; run.floor = st.floor; if (run.Act != oa) run.EnterAct(run.Act);
                if (st.floor > 1) { var c = run.CurseForFloor(); if (c != null) run.deck.Add(c); }
                run.DrawHand(meta);
                Send(new CoopUp { t = "hand", card = string.Join(",", run.hand) });
            }
            else if (st.phase == 1 && st.builder == me && st.handIn)
            {
                lastAct = now;
                var b = st.MakeBoard(null);
                if (st.duelHand.Count == 0 || st.GridFull) { Send(new CoopUp { t = b.ReachesExit() ? "done" : "undo" }); return; }
                // one take-back per build: the last room returns to the rival's hand
                if (duelTakeHalf != st.half && st.board.Count >= 2)
                {
                    var lastC = st.board[st.board.Count - 1];
                    if (b.CanRemove(new Vector2Int(lastC.x, lastC.y))) { duelTakeHalf = st.half; Send(new CoopUp { t = "take", x = lastC.x, y = lastC.y }); takes++; return; }
                }
                // one swap per build: a placed room for a card from the rival's hand
                if (duelSwapHalf != st.half && st.board.Count >= 2 && st.duelHand.Count > 0)
                {
                    duelSwapHalf = st.half;
                    var c0 = st.board[0];
                    Send(new CoopUp { t = "swap", card = st.duelHand[0], x = c0.x, y = c0.y });
                    swaps++;
                    return;
                }
                // put monsters on a winding path, everything else off to the side
                var path = new[] { new Vector2Int(1, 1), new Vector2Int(0, 1), new Vector2Int(0, 2), new Vector2Int(0, 3), new Vector2Int(1, 3) };
                var side = new[] { new Vector2Int(2, 1), new Vector2Int(2, 2), new Vector2Int(2, 3), new Vector2Int(1, 2) };
                var mon = st.duelHand.FirstOrDefault(c => Db.Cards[c].type == CardType.Monster || Db.Cards[c].type == CardType.Trap || Db.Cards[c].type == CardType.Curse);
                var card = mon ?? st.duelHand[0];
                Vector2Int? spot = null;
                int need = path.Count(p => !b.Placed(p));
                bool pathFirst = mon != null || st.duelHand.Count <= need;   // finish the path before the cards run out
                foreach (var p in (pathFirst ? path.Concat(side) : side.Concat(path))) if (b.CanPlace(p)) { spot = p; break; }
                if (spot == null) for (int x = 0; x < GameInfo.GridW && spot == null; x++) for (int y = 0; y < GameInfo.GridH && spot == null; y++) if (b.CanPlace(new Vector2Int(x, y))) spot = new Vector2Int(x, y);
                if (spot == null) { Send(new CoopUp { t = "undo" }); return; }
                Send(new CoopUp { t = "place", card = card, x = spot.Value.x, y = spot.Value.y });
            }
            else if (st.phase == 2 && st.walker == me && runHalf != st.half)
            {
                runHalf = st.half; lastAct = now;
                run.hand.Clear();
                Send(new CoopUp { t = "run", floor = st.floor, run = JsonUtility.ToJson(run) });
            }
            else if (st.phase == 3 && st.walker == me && campHalf != st.half && lastWalk > 0)
            {
                campHalf = st.half; lastAct = now;
                // a sensible camp: heal when low
                while (run.hp < run.MaxHp * 0.7f && run.gold >= run.HealPrice) { run.gold -= run.HealPrice; run.hp = Math.Min(run.MaxHp, run.hp + Mathf.CeilToInt(run.MaxHp * 0.25f)); }
                Send(new CoopUp { t = "camp", floor = st.floor });
            }
        }

        void OnWalk(CoopWalk w)
        {
            if (w.walkId == lastWalk) return;
            lastWalk = w.walkId;
            walks++;
            int me = w.pids.IndexOf(pid);
            if (me >= 0 && st != null && st.Duel && string.IsNullOrEmpty(w.runs[me])) return;   // I built this floor: just watching
            if (me < 0 || string.IsNullOrEmpty(w.runs[me])) { errors.Add("my run missing from the walk"); return; }
            run = JsonUtility.FromJson<RunState>(w.runs[me]);
            run.Fix();
            if (run.floor != w.floor) errors.Add("floor mismatch " + run.floor + " vs " + w.floor);
            if (st != null && st.Duel) { log.Add($"{name}: duel floor {w.floor} walked, hp {run.hp}/{run.MaxHp}, died {w.died}"); if (!w.died) { run.MakeRewards(meta); if (run.offer.Count > 0) run.deck.Add(run.offer[0]); while (run.pendingPerks > 0) { run.MakePerkOffer(); run.ApplyPerk(run.perkOffer[0]); run.pendingPerks--; } } return; }
            if (w.died || w.victory) { log.Add(name + ": run over, died " + w.died); return; }
            if (run.hp <= 0) run.hp = Mathf.Max(1, Mathf.CeilToInt(run.MaxHp * 0.3f));   // revive at camp
            run.MakeRewards(meta);
            if (run.offer.Count > 0) run.deck.Add(run.offer[0]);
            while (run.pendingPerks > 0) { run.MakePerkOffer(); run.ApplyPerk(run.perkOffer[0]); run.pendingPerks--; }
            log.Add($"{name}: floor {w.floor} walked, hp {run.hp}/{run.MaxHp}, lvl {run.level}, gold {run.gold}");
        }

        void Act(float now)
        {
            if (st == null) return;
            int me = st.Index(pid);
            if (me < 0) return;
            if (st.Duel) { DuelAct(now, me); return; }
            if (run == null || now - lastAct < 0.15f) return;
            if (st.phase == 1 && st.floor != boardFloor) { boardFloor = st.floor; placedCount = 0; pending = null; takeCard = null; }
            // like the game: a move the host never answered (lost when the app went away) is given up after 6 s
            if ((pending != null || takeCard != null) && now - sentAt > 6f) { pending = null; swapOld = null; takeCard = null; placedCount = st.board.Count(c => c.owner == me); }
            if (st.phase == 1 && st.turn == me && !st.players[me].done && pending == null && takeCard == null && myFloor == st.floor)
            {
                lastAct = now; sentAt = now;
                var b = st.MakeBoard(null);
                // a winding path first, then anywhere
                var spots = new[] { new Vector2Int(1, 1), new Vector2Int(0, 1), new Vector2Int(0, 2), new Vector2Int(0, 3), new Vector2Int(1, 3), new Vector2Int(2, 1), new Vector2Int(2, 2), new Vector2Int(2, 3), new Vector2Int(1, 2) };
                bool curses = run.hand.Any(c => Db.Cards[c].type == CardType.Curse);
                if (run.hand.Count == 0 || (b.ReachesExit() && !curses && rng.Next(3) == 0)) { Send(new CoopUp { t = "done" }); return; }
                // now and then take one of my own rooms back (only if the rest stays linked)
                var minePlaced = st.board.Where(c => c.owner == me).ToList();
                var removable = minePlaced.Where(c => b.CanRemove(new Vector2Int(c.x, c.y))).ToList();
                if (takeCard == null && removable.Count > 0 && (takes == 0 || rng.Next(3) == 0))
                {
                    var tb = removable[rng.Next(removable.Count)];
                    takeCard = tb.card; takeCell = new Vector2Int(tb.x, tb.y);
                    Send(new CoopUp { t = "take", x = tb.x, y = tb.y });
                    return;
                }
                // now and then swap one of my own rooms for a hand card
                if (minePlaced.Count > 0 && run.hand.Count > 0 && rng.Next(4) == 0)
                {
                    var c0 = minePlaced[rng.Next(minePlaced.Count)];
                    var card = run.hand[rng.Next(run.hand.Count)];
                    pending = card; swapOld = c0.card; swapCell = new Vector2Int(c0.x, c0.y);
                    Send(new CoopUp { t = "swap", card = card, x = c0.x, y = c0.y });
                    return;
                }
                // once, try to swap someone else's room: the host must refuse it
                var theirs = st.board.FirstOrDefault(c => c.owner != me);
                if (theirs != null && badSwapsTried == 0 && run.hand.Count > 0)
                {
                    badSwapsTried++;
                    badCell = new Vector2Int(theirs.x, theirs.y); badCard = run.hand[0]; badOld = theirs.card; badSwapLeft = 3;
                    Send(new CoopUp { t = "swap", card = run.hand[0], x = theirs.x, y = theirs.y });
                }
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
