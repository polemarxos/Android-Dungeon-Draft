using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace DungeonDraft
{
    /// <summary>
    /// Play together: the lobby, the room, turn-based building on a shared grid, the party's walk, camp and the Daily leaderboard.
    /// Everyone (host included) sends moves on r/CODE/u and reads the room on r/CODE/d; the host's CoopHost decides.
    /// </summary>
    public partial class Game
    {
        MiniMqtt net;
        volatile bool netBusy;
        string netStatus;
        System.Action afterConnect;

        bool coop, coopHosting;
        CoopHost coopHost;
        CoopState cst;
        string coopCode;
        int coopMyFloor, coopPlacedCount, coopBoardFloor, coopSentRun, coopSentCamp, coopLastWalk;
        string coopPending;
        float coopLastDown, coopLastHb, coopPendingAt;
        bool coopWaiting;
        readonly Dictionary<string, CoopOpen> openRooms = new Dictionary<string, CoopOpen>();
        string joinInput = "";
        readonly List<Actor> party = new List<Actor>();     // by player slot; my slot is dio.hero
        readonly List<int> partyHp = new List<int>(), partyMax = new List<int>();
        readonly Dictionary<string, DailyScore> dailyBoard = new Dictionary<string, DailyScore>();
        int dailyBoardDay;

        static string MyPid
        {
            get
            {
                var p = PlayerPrefs.GetString("dd_pid", "");
                if (p.Length < 8) { p = System.Guid.NewGuid().ToString("N").Substring(0, 12); PlayerPrefs.SetString("dd_pid", p); PlayerPrefs.Save(); }
                return p;
            }
        }

        string MyName
        {
            get => PlayerPrefs.GetString("dd_name", "Hero" + MyPid.Substring(0, 4).ToUpperInvariant());
            set { PlayerPrefs.SetString("dd_name", value); PlayerPrefs.Save(); }
        }

        int MyIdx => cst != null ? cst.Index(MyPid) : -1;
        bool MyTurn => coop && cst != null && cst.phase == 1 && cst.turn == MyIdx && MyIdx >= 0 && !cst.players[MyIdx].done;

        // ---------------------------------------------------------------- connection
        void EnsureNet(System.Action then)
        {
            if (net != null && net.Connected) { then?.Invoke(); return; }
            if (netBusy) { afterConnect = then; return; }
            if (net == null) net = new MiniMqtt();
            afterConnect = then;
            netBusy = true;
            netStatus = "Connecting…";
            var n = net;
            new Thread(() => { n.Connect(); netBusy = false; }) { IsBackground = true }.Start();
        }

        float netRetry;

        // loopback (screenshot tour): the host and fake players inside this app, no network
        bool coopLoop;
        readonly Queue<CoopUp> loopUp = new Queue<CoopUp>();
        readonly Queue<CoopMsg> loopDown = new Queue<CoopMsg>();

        void CoopUpdate()
        {
            if (coopLoop)
            {
                int g = 0;
                while (g++ < 100 && (loopUp.Count > 0 || loopDown.Count > 0))
                {
                    if (loopUp.Count > 0) { var u = loopUp.Dequeue(); coopHost?.Handle(u, Time.unscaledTime); }
                    if (loopDown.Count > 0)
                    {
                        var m = loopDown.Dequeue();
                        coopLastDown = Time.unscaledTime;
                        if (m.t == "state" && m.st != null) OnCoopState(m.st);
                        else if (m.t == "walk" && m.walk != null) { OnCoopWalk(m.walk); onLoopWalk?.Invoke(m.walk); }
                    }
                }
                coopHost?.Tick(Time.unscaledTime);
                return;
            }
            if (net == null) return;
            if (!netBusy && afterConnect != null)
            {
                var a = afterConnect; afterConnect = null;
                if (net.Connected) { netStatus = null; a(); }
                else netStatus = "Can't reach the game server. Check your internet.";
            }
            // keep the line up while in a room
            if (!net.Connected && !netBusy && coop && Time.unscaledTime > netRetry)
            {
                netRetry = Time.unscaledTime + 5f;
                netStatus = "Connection lost, reconnecting…";
                EnsureNet(() => { netStatus = null; SendUp(new CoopUp { t = "hb" }); });
            }
            int guard = 0;
            while (guard++ < 200 && net.Poll(out var topic, out var payload))
            {
                try { OnNet(topic, payload); }
                catch (System.Exception e) { Debug.LogWarning("[DungeonDraft] net message: " + e.Message); }
            }
            float now = Time.unscaledTime;
            if (coopHosting && coopHost != null) coopHost.Tick(now);
            if (coop && cst != null && now - coopLastHb > 5f) { coopLastHb = now; SendUp(new CoopUp { t = "hb" }); }
            if (coop && !coopHosting && cst != null && coopLastDown > 0f && now - coopLastDown > 150f)
            {
                Toast("The host left the game");
                LeaveCoop(false);
                if (run != null && scr != Scr.End) EndRun(false); else ShowTitle();
            }
            // a placement the host never confirmed goes back to normal
            if (coopPending != null && now - coopPendingAt > 6f) { coopPending = null; coopSwapOld = null; }
            if (coopTakeCard != null && now - coopPendingAt > 6f) coopTakeCard = null;
        }

        void OnNet(string topic, string payload)
        {
            if (CloudOnNet(topic, payload)) return;
            if (topic.StartsWith(CoopNet.Root + "open/"))
            {
                string code = topic.Substring((CoopNet.Root + "open/").Length);
                if (string.IsNullOrEmpty(payload)) openRooms.Remove(code);
                else { var o = JsonUtility.FromJson<CoopOpen>(payload); if (o != null) openRooms[code] = o; }
                return;
            }
            if (topic.StartsWith(CoopNet.Root + "daily/"))
            {
                if (string.IsNullOrEmpty(payload)) return;
                var d = JsonUtility.FromJson<DailyScore>(payload);
                if (d != null && d.day == dailyBoardDay && !string.IsNullOrEmpty(d.pid)) dailyBoard[d.pid] = d;
                return;
            }
            if (coopCode == null) return;
            string vp = CoopNet.Root + "r/" + coopCode + "/v/";
            if (topic.StartsWith(vp)) { OnVoice(topic.Substring(vp.Length), payload); return; }
            if (topic == CoopNet.Up(coopCode))
            {
                if (coopHosting && coopHost != null) coopHost.Handle(JsonUtility.FromJson<CoopUp>(payload), Time.unscaledTime);
                return;
            }
            if (topic == CoopNet.Down(coopCode))
            {
                coopLastDown = Time.unscaledTime;
                var m = JsonUtility.FromJson<CoopMsg>(payload);
                if (m == null) return;
                if (m.t == "closed" && !coopHosting)
                {
                    Toast("The host closed the game");
                    bool inRun = run != null && scr != Scr.End && scr != Scr.Lobby && scr != Scr.Room;
                    LeaveCoop(false);
                    if (inRun) EndRun(false); else { scr = Scr.Lobby; }
                }
                else if (m.t == "state" && m.st != null) OnCoopState(m.st);
                else if (m.t == "walk" && m.walk != null) OnCoopWalk(m.walk);
            }
        }

        System.Action<CoopWalk> onLoopWalk;

        void SendUp(CoopUp u)
        {
            if (coopLoop) { if (u.pid == null) u.pid = MyPid; loopUp.Enqueue(u); return; }
            if (net == null || coopCode == null) return;
            u.pid = MyPid;
            net.Publish(CoopNet.Up(coopCode), JsonUtility.ToJson(u));
        }

        // ---------------------------------------------------------------- lobby actions
        void OpenLobby()
        {
            scr = Scr.Lobby;
            openRooms.Clear();
            EnsureNet(() => net.Subscribe(CoopNet.Root + "open/+"));
        }

        HeroDef CoopHero
        {
            get
            {
                var id = PlayerPrefs.GetString("dd_coop_hero", "rogue");
                var h = Db.Heroes.Find(x => x.id == id);
                return h != null && meta.HeroAvailable(h) ? h : Db.Heroes[0];
            }
        }

        void HostGame(string mode = "coop")
        {
            EnsureNet(() =>
            {
                coopCode = CoopNet.NewCode(new System.Random());
                coop = true; coopHosting = true;
                ResetCoop();
                var me = new CoopPlayer { pid = MyPid, name = MyName, hero = CoopHero.id };
                coopHost = new CoopHost(coopCode, me, Random.Range(1, 999999), meta);
                coopHost.st.mode = mode;
                string code = coopCode;
                coopHost.send = msg => net.Publish(CoopNet.Down(code), JsonUtility.ToJson(msg));
                coopHost.sendOpen = o => net.Publish(CoopNet.Open(code), o == null ? "" : JsonUtility.ToJson(o), true);
                net.Subscribe(CoopNet.Up(coopCode));
                net.Subscribe(CoopNet.Down(coopCode));
                coopHost.Tick(Time.unscaledTime);
                SendUp(new CoopUp { t = "hb" });
                scr = Scr.Room;
            });
        }

        void JoinGame(string code)
        {
            code = (code ?? "").Trim().ToUpperInvariant();
            if (code.Length != 4) { Toast("A game code has 4 letters"); return; }
            EnsureNet(() =>
            {
                coopCode = code;
                coop = true; coopHosting = false;
                ResetCoop();
                net.Subscribe(CoopNet.Down(code));
                coopLastDown = Time.unscaledTime;
                SendUp(new CoopUp { t = "join", name = MyName, hero = CoopHero.id });
                netStatus = "Joining " + code + "…";
            });
        }

        /// <summary>The app came back from the background: reconnect at once and say we're here.</summary>
        void CoopResume()
        {
            if (!coop || coopLoop) return;
            coopLastDown = Time.unscaledTime;
            if (coopHosting && coopHost != null) coopHost.Resume(Time.unscaledTime);
            if (net != null) net.Close();
            netRetry = 0f;
            netStatus = "Reconnecting…";
            EnsureNet(() => { netStatus = null; SendUp(new CoopUp { t = "hb" }); if (coopHosting && coopHost != null) coopHost.Resume(Time.unscaledTime); });
        }

        void ResetCoop()
        {
            cst = null;
            coopMyFloor = coopPlacedCount = coopBoardFloor = coopSentRun = coopSentCamp = coopLastWalk = 0;
            coopPending = null; coopSwapOld = null; coopBoardSig = null; coopTakeCard = null; coopWaiting = false;
            coopLastDown = 0f;
        }

        /// <summary>Leaves the room (the host closes it for everyone).</summary>
        void LeaveCoop(bool tell = true)
        {
            if (coop && tell)
            {
                if (coopHosting && coopHost != null) coopHost.Close();
                else SendUp(new CoopUp { t = "leave" });
            }
            if (net != null && coopCode != null) { net.Unsubscribe(CoopNet.Up(coopCode)); net.Unsubscribe(CoopNet.Down(coopCode)); }
            coop = false; coopHosting = false; coopHost = null; coopCode = null; cst = null;
            dio.ClearPartners();
            party.Clear();
        }

        // ---------------------------------------------------------------- room state
        void OnCoopState(CoopState s)
        {
            int me = s.Index(MyPid);
            if (me < 0)
            {
                if (scr == Scr.Lobby || scr == Scr.Room) { Toast(s.phase == 0 ? "That game is full" : "That game has already started"); LeaveCoop(false); scr = Scr.Lobby; netStatus = null; }
                return;
            }
            bool first = cst == null;
            string lastNote = cst != null ? cst.note : null;
            cst = s;
            if (s.note != null && s.note != lastNote && !first) Toast(s.note);
            if (s.phase == 0) { if (scr == Scr.Lobby) { scr = Scr.Room; netStatus = null; } return; }
            if (s.Duel) { DuelState(s, me); return; }
            if (s.phase == 4) return;
            if (s.phase == 1)
            {
                if (run == null || run.mode != "coop")
                {
                    var h = Db.Heroes.Find(x => x.id == s.players[me].hero) ?? Db.Heroes[0];
                    run = RunState.New(h, meta, s.seed);   // a solo run saved on the phone stays untouched
                    run.mode = "coop";
                    run.partySize = s.Active;
                    meta.runs++;
                    meta.Save();
                    CoopBeginFloor();
                }
                else if (s.floor != coopMyFloor)
                {
                    // next floor: my own way down (act change, curses), then a fresh hand
                    int oldAct = run.Act;
                    run.floor = s.floor;
                    if (run.Act != oldAct)
                    {
                        int n = run.EnterAct(run.Act);
                        Banner(GameInfo.Acts[run.Act - 1].ToUpperInvariant(), "Act " + (run.Act == 2 ? "II" : "III") + (n > 0 ? "  ·  the monsters change" : ""));
                    }
                    var curse = run.CurseForFloor();
                    if (curse != null) { run.deck.Add(curse); Toast("A curse joins your deck: " + Db.Cards[curse].name); }
                    run.partySize = s.Active;
                    CoopBeginFloor();
                }
                else CoopSyncBoard();
            }
            if (s.phase == 2 && coopSentRun != s.floor && run != null && coopMyFloor == s.floor)
            {
                coopSentRun = s.floor;
                DiscoverCombos();
                run.hand.Clear();
                run.placed.Clear();
                SendUp(new CoopUp { t = "run", floor = s.floor, run = JsonUtility.ToJson(run) });
            }
        }

        void CoopBeginFloor()
        {
            roomInfo = null;
            coopMyFloor = cst.floor;
            coopBoardFloor = cst.floor;
            coopPlacedCount = 0;
            coopPending = null; coopSwapOld = null; coopBoardSig = null; coopTakeCard = null;
            coopWaiting = false;
            board = cst.MakeBoard(run.BossId);
            Diorama.CurrentRun = run;
            dio.SetAct(run.Act);
            run.DrawHand(meta);
            run.phase = "build";
            sel = -1;
            dio.ClearBoard();
            dio.SyncBoard(board);
            SpawnParty(null);
            heroCell = GameInfo.Entrance;
            scr = Scr.Build;
            RefreshPlan();
            shownHp = run.hp; shownMax = run.MaxHp; shownGold = run.gold; shownLevel = run.level;
            Banner(run.floor == run.MaxFloor ? "Final floor" : "Floor " + run.floor, run.BossFloor ? "A boss waits at the exit" : "Party of " + cst.Active + "  ·  take turns placing rooms");
            sfx.Play(run.BossFloor ? "roar" : "door", 0.6f);
        }

        /// <summary>My hero plus the others at the entrance, in player order (runs: gear to show, when known).</summary>
        void SpawnParty(List<RunState> runs)
        {
            dio.SpawnHero(run.H, Db.Cos(meta.HeroLook(run.hero)), run);
            dio.ClearPartners();
            party.Clear(); partyHp.Clear(); partyMax.Clear();
            int me = MyIdx;
            for (int i = 0; i < cst.players.Count; i++)
            {
                var p = cst.players[i];
                Actor a;
                if (i == me) a = dio.hero;
                else
                {
                    var h = Db.Heroes.Find(x => x.id == p.hero) ?? Db.Heroes[0];
                    RunState r = runs != null && i < runs.Count ? runs[i] : null;
                    a = dio.SpawnPartner(h, null, r, Diorama.Cell(GameInfo.Entrance) + Formation(i) + new Vector3(0, 0.02f, -0.12f));
                    if (p.gone) a.gameObject.SetActive(false);
                }
                party.Add(a);
                partyHp.Add(p.hp > 0 || p.max == 0 ? p.hp : 0);
                partyMax.Add(p.max);
            }
            if (dio.hero != null) { dio.hero.Place(Diorama.Cell(GameInfo.Entrance) + Formation(me) + new Vector3(0, 0.02f, -0.12f)); dio.hero.Face(Vector3.forward); }
            // keep the ghost route preview clear of the others
            foreach (var a in party) if (a != null) a.baseScale = cst.players.Count >= 3 ? 0.85f : 0.92f;
            dio.fightParty = party;
            foreach (var a in party) if (a != null && a != dio.hero) a.Face(Vector3.forward);
        }

        /// <summary>
        /// Where each hero of the party stands, a full body apart: a row across the way the party is walking
        /// (left, centre, right), the fourth hero one step behind. dir = walking direction.
        /// </summary>
        Vector3 Formation(int slot, Vector3 dir)
        {
            int n = cst != null ? cst.players.Count : 1;
            if (n <= 1) return Vector3.zero;
            dir.y = 0;
            if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
            dir.Normalize();
            var side = new Vector3(dir.z, 0f, -dir.x);
            const float gap = 0.36f;
            // centre the row: 2 heroes at ±half a gap, 3 at -gap, 0, +gap
            int row = Mathf.Min(n, 3);
            if (slot >= 3) return -dir * 0.32f;
            float x = (slot - (row - 1) * 0.5f) * gap;
            return side * x;
        }

        Vector3 Formation(int slot) => Formation(slot, Vector3.forward);

        Actor PartyActor(int idx) => coop && idx >= 0 && idx < party.Count && party[idx] != null ? party[idx] : dio.hero;

        void CoopSyncBoard()
        {
            if (scr != Scr.Build || board == null) return;
            int me = MyIdx;
            int mine = 0;
            foreach (var c in cst.board) if (c.owner == me) mine++;
            if (coopPending != null && coopSwapOld == null && mine > coopPlacedCount) { run.hand.Remove(coopPending); coopPending = null; sel = -1; }
            if (coopPending != null && coopSwapOld != null)
                foreach (var c in cst.board)
                    if (c.x == coopSwapCell.x && c.y == coopSwapCell.y && c.owner == me && c.card == coopPending)
                    {
                        // the host took the swap: the old room comes back into the hand where the new card was
                        int i = run.hand.IndexOf(coopPending);
                        if (i >= 0) run.hand[i] = coopSwapOld; else run.hand.Add(coopSwapOld);
                        Toast(Db.Cards[coopSwapOld].name + " went back to your hand");
                        coopPending = null; coopSwapOld = null; sel = -1;
                        break;
                    }
            if (coopTakeCard != null && !cst.board.Exists(c => c.x == coopTakeCell.x && c.y == coopTakeCell.y))
            {
                // the host took the room off the board: it comes back into my hand
                run.hand.Add(coopTakeCard);
                Toast(Db.Cards[coopTakeCard].name + " went back to your hand");
                coopTakeCard = null;
            }
            coopPlacedCount = mine;
            string sig = cst.BoardSig();
            if (sig != coopBoardSig)
            {
                bool someoneElse = cst.board.Count > 0 && cst.board[cst.board.Count - 1].owner != me && board.Count != cst.board.Count;
                bool first = coopBoardSig == null;
                coopBoardSig = sig;
                board = cst.MakeBoard(run.BossId);
                dio.SyncBoard(board);
                RefreshPlan();
                if (!first) sfx.Play(someoneElse ? "card" : "place", 0.7f);
            }
            // a soft tick when it becomes my turn (not on every state message)
            bool myTurnNow = MyTurn && coopPending == null;
            if (myTurnNow && !coopTurnWasMine) sfx.Play("select", 0.5f, 1.1f);
            coopTurnWasMine = myTurnNow;
        }
        string coopBoardSig, coopSwapOld;
        Vector2Int coopSwapCell;
        bool coopTurnWasMine;

        /// <summary>Co-op / duel: drag one of your rooms back into the hand; the host confirms.</summary>
        void CoopTakeBack(Vector2Int cell)
        {
            if (cst.Duel)
            {
                if (!DuelBuilder) return;
                SendUp(new CoopUp { t = "take", x = cell.x, y = cell.y });
                sfx.Play("undo");
                return;
            }
            if (coopPending != null || coopTakeCard != null) return;
            coopTakeCard = board.At(cell);
            coopTakeCell = cell;
            coopPendingAt = Time.unscaledTime;
            SendUp(new CoopUp { t = "take", x = cell.x, y = cell.y });
            sfx.Play("undo");
        }
        string coopTakeCard;
        Vector2Int coopTakeCell;

        /// <summary>Co-op / duel: drop a card on one of your rooms to swap it; the host confirms.</summary>
        void CoopSwap(int handIdx, Vector2Int cell)
        {
            if (cst.Duel)
            {
                if (!DuelBuilder) return;
                SendUp(new CoopUp { t = "swap", card = run.hand[handIdx], x = cell.x, y = cell.y });
                sfx.Play("swap");
                return;
            }
            if (!MyTurn) { Toast(cst != null && MyIdx >= 0 && cst.players[MyIdx].done ? "You're done for this floor" : "Wait for your turn"); return; }
            if (coopPending != null) return;
            coopPending = run.hand[handIdx];
            coopSwapOld = board.At(cell);
            coopSwapCell = cell;
            coopPendingAt = Time.unscaledTime;
            SendUp(new CoopUp { t = "swap", card = coopPending, x = cell.x, y = cell.y });
            sfx.Play("swap");
        }

        /// <summary>Co-op building: on your turn, send the placement; the host confirms it for everyone.</summary>
        bool CoopPlace(int handIdx, Vector2Int cell)
        {
            if (!coop) return false;
            if (!MyTurn) { Toast(cst != null && MyIdx >= 0 && cst.players[MyIdx].done ? "You're done for this floor" : "Wait for your turn"); sel = -1; return true; }
            if (coopPending != null) return true;
            if (!board.CanPlace(cell)) { Toast(Board.Inside(cell) && !board.Node(cell) ? "Rooms must touch the entrance or another room" : "That spot is taken"); return true; }
            coopPending = run.hand[handIdx];
            coopPendingAt = Time.unscaledTime;
            SendUp(new CoopUp { t = "place", card = coopPending, x = cell.x, y = cell.y });
            sel = -1;
            sfx.Play("place");
            return true;
        }

        bool CoopCanDone => MyTurn && coopPending == null && !CursesLeft() && (board.ReachesExit() || run.hand.Count == 0);

        void CoopDone()
        {
            if (!CoopCanDone) return;
            SendUp(new CoopUp { t = "done" });
            sfx.Play("door", 0.5f);
        }

        // ---------------------------------------------------------------- duel
        int duelHandHalf = -1, duelRunHalf = -1, duelBuildHalf = -1;
        RunState duelMine;                    // my own run while I watch my rival's hero walk
        bool duelEnded;
        public bool DuelBuilder => coop && cst != null && cst.Duel && cst.builder == MyIdx;

        void DuelState(CoopState s, int me)
        {
            if (run == null || run.mode != "coop")
            {
                var h = Db.Heroes.Find(x => x.id == s.players[me].hero) ?? Db.Heroes[0];
                run = RunState.New(h, meta, s.seed);
                run.mode = "coop";
                run.partySize = 1;
                meta.runs++; meta.Save();
                duelHandHalf = duelRunHalf = duelBuildHalf = -1;
                duelEnded = false;
            }
            if (s.phase == 4)
            {
                if (duelEnded || scr == Scr.Walk) return;     // a walk that ends the duel finishes first
                DuelEnd();
                return;
            }
            if (s.phase == 1)
            {
                // my hero walks next: my own way down, then my hand goes to my rival
                if (s.walker == me && !s.handIn && duelHandHalf != s.half)
                {
                    duelHandHalf = s.half;
                    int oldAct = run.Act;
                    run.floor = s.floor;
                    if (run.Act != oldAct) run.EnterAct(run.Act);
                    if (s.floor > 1) { var curse = run.CurseForFloor(); if (curse != null) run.deck.Add(curse); }
                    run.DrawHand(meta);
                    SendUp(new CoopUp { t = "hand", card = string.Join(",", run.hand) });
                }
                if (duelBuildHalf != s.half && scr != Scr.Walk && scr != Scr.Reward && (scr != Scr.Camp || coopWaiting)) DuelBeginHalf();
                else if (scr == Scr.Build) DuelSync();
            }
            if (s.phase == 2 && s.walker == me && duelRunHalf != s.half && duelMine == null)
            {
                duelRunHalf = s.half;
                run.hand.Clear();
                run.placed.Clear();
                SendUp(new CoopUp { t = "run", floor = s.floor, run = JsonUtility.ToJson(run) });
            }
        }

        /// <summary>A new half-round: the builder lays out the walker's floor with the walker's cards.</summary>
        void DuelBeginHalf()
        {
            roomInfo = null;
            duelBuildHalf = cst.half;
            coopWaiting = false;
            var w = cst.players[cst.walker];
            var wh = Db.Heroes.Find(x => x.id == w.hero) ?? Db.Heroes[0];
            var lead = CoopNet.LeaderRun(cst);
            board = cst.MakeBoard(lead.BossId);
            Diorama.CurrentRun = lead;
            dio.SetAct(lead.Act);
            run.hand.Clear();
            run.hand.AddRange(cst.duelHand);
            sel = -1;
            dio.ClearBoard();
            dio.SyncBoard(board);
            dio.ClearPartners(); party.Clear();
            if (cst.walker == MyIdx) dio.SpawnHero(run.H, Db.Cos(meta.HeroLook(run.hero)), run);
            else dio.SpawnHero(wh, null, null);
            dio.hero.Place(Diorama.Cell(GameInfo.Entrance) + new Vector3(0, 0.02f, -0.12f));
            dio.hero.Face(Vector3.forward);
            heroCell = GameInfo.Entrance;
            scr = Scr.Build;
            RefreshPlan();
            shownHp = run.hp; shownMax = run.MaxHp; shownGold = run.gold; shownLevel = run.level;
            bool me = cst.builder == MyIdx;
            Banner("Round " + cst.floor + (me ? ": you build" : ": you walk"), me ? "Lay out " + w.name + "'s floor with their own cards" : cst.players[cst.builder].name + " builds your floor");
            sfx.Play("door", 0.6f);
        }

        void DuelSync()
        {
            string dsig = cst.BoardSig() + "|" + string.Join(",", cst.duelHand);
            bool changed = dsig != coopBoardSig;
            coopBoardSig = dsig;
            run.hand.Clear();
            run.hand.AddRange(cst.duelHand);
            coopPending = null;
            if (sel >= run.hand.Count) sel = -1;
            if (!changed) return;
            var lead = CoopNet.LeaderRun(cst);
            board = cst.MakeBoard(lead.BossId);
            dio.SyncBoard(board);
            RefreshPlan();
            sfx.Play(DuelBuilder ? "place" : "card", 0.7f);
        }

        bool DuelCanDone => DuelBuilder && cst.phase == 1 && cst.handIn && (cst.duelHand.Count == 0 || cst.GridFull) && board.ReachesExit();

        string DuelLine()
        {
            var w = cst.players[cst.walker];
            if (cst.phase == 2) return "The floor is ready. " + w.name + "'s hero sets off…";
            if (DuelBuilder)
            {
                if (!cst.handIn) return "Waiting for " + w.name + "'s cards…";
                if (cst.duelHand.Count > 0 && !cst.GridFull) return "Your turn: place all of " + w.name + "'s cards (" + cst.duelHand.Count + " left). Make it deadly.";
                return board.ReachesExit() ? "All placed. Press Done to send their hero in." : "The path must reach the exit. Take back a room with Undo.";
            }
            return cst.players[cst.builder].name + " is building your floor with your cards…";
        }

        void DuelEnd()
        {
            duelEnded = true;
            if (duelMine != null) { run = duelMine; duelMine = null; }
            bool won = cst.winner == MyPid;
            duelResult = (won ? "You win the duel" : "You lose the duel") + (string.IsNullOrEmpty(cst.why) ? "" : ".  " + cst.why);
            EndRun(won);
        }

        string duelResult;

        // ---------------------------------------------------------------- walking together
        void OnCoopWalk(CoopWalk w)
        {
            if (w.walkId == coopLastWalk) return;
            coopLastWalk = w.walkId;
            int me = w.pids.IndexOf(MyPid);
            if (me < 0 || me >= w.runs.Count) return;
            if (string.IsNullOrEmpty(w.runs[me]))
            {
                // duel: my rival's hero walks the floor I built; I watch with their run on screen
                if (cst == null || !cst.Duel || cst.walker >= w.runs.Count || string.IsNullOrEmpty(w.runs[cst.walker])) return;
                duelMine = run;
            }
            var runs = new List<RunState>();
            foreach (var js in w.runs)
            {
                RunState r = null;
                if (!string.IsNullOrEmpty(js)) { try { r = JsonUtility.FromJson<RunState>(js); r.Fix(); } catch { r = null; } }
                runs.Add(r);
            }
            int who = duelMine != null ? cst.walker : me;
            int levelBefore = duelMine != null ? runs[who].level : run != null ? run.level : 1;
            int goldBefore = run != null && duelMine == null ? run.gold : 0;
            killsBefore = run != null && duelMine == null ? run.kills : 0;
            int hpBefore = duelMine != null ? (cst.players[who].hp > 0 ? cst.players[who].hp : runs[who].MaxHp) : run != null ? run.hp : 1;
            run = runs[who];
            run.mode = "coop";
            board = cst != null ? cst.MakeBoard(run.BossId) : board;
            combos = board.Combos();
            route = w.route;
            if (cst.Duel)
            {
                dio.ClearPartners(); party.Clear(); partyHp.Clear(); partyMax.Clear();
                var wh = Db.Heroes.Find(x => x.id == run.hero) ?? Db.Heroes[0];
                dio.SpawnHero(wh, duelMine == null ? Db.Cos(meta.HeroLook(run.hero)) : null, run);
                dio.hero.Place(Diorama.Cell(GameInfo.Entrance) + new Vector3(0, 0.02f, -0.12f));
                dio.hero.Face(Vector3.forward);
            }
            else SpawnParty(runs);
            // the party bars start from where everyone was before the walk (first event fixes them)
            for (int i = 0; i < partyHp.Count; i++) if (runs[i] != null) { partyMax[i] = runs[i].MaxHp; if (partyHp[i] <= 0) partyHp[i] = runs[i].MaxHp; }
            evs = w.evs;
            res = w.Result();
            foreach (var e in evs) if (e.kind == EvKind.Gear && e.hero == me && e.item != null && !e.item.Empty) res.found.Add(e.item);
            evIdx = 0;
            evWait = 0.3f;
            skipping = false;
            inFight = false;
            foes.Clear(); foeHp.Clear(); foeMax.Clear(); foeNames.Clear();
            heroCell = prevCell = GameInfo.Entrance;
            shownLevel = levelBefore;
            shownGold = goldBefore;
            shownHp = hpBefore; shownMax = run.MaxHp;
            dio.SetSlots(null);
            dio.SetPulse(null, Color.clear);
            dio.SetRoute(null);
            dio.ClearBoard();
            dio.SyncBoard(board);
            dio.SetCombos(combos);
            scr = Scr.Walk;
            dio.cinematic = !meta.boardCam;
            dio.BeginFollow();
        }

        /// <summary>After the walk: a fallen hero gets up at camp.</summary>
        void CoopAfterWalk()
        {
            if (run.hp <= 0)
            {
                run.hp = Mathf.Max(1, Mathf.CeilToInt(run.MaxHp * 0.3f));
                run.poison = 0;
                Toast("Your hero is back on their feet (30% HP)");
            }
        }

        void CoopCampDone()
        {
            if (cst == null || coopWaiting) return;
            coopWaiting = true;
            coopSentCamp = cst.floor;
            SendUp(new CoopUp { t = "camp", floor = cst.floor });
            sfx.Play("door", 0.5f);
        }

        // ---------------------------------------------------------------- daily leaderboard
        void WatchDaily(int day)
        {
            if (dailyBoardDay == day || UpdateRequired) return;   // an old version waits for the update
            dailyBoardDay = day;
            dailyBoard.Clear();
            EnsureNet(() => net.Subscribe(CoopNet.Root + "daily/" + day + "/+"));
        }

        /// <summary>Daily: the hero and the board before each walk, kept so others can replay the score.</summary>
        void RecordDaily()
        {
            string key = "dd_daily_proof_" + run.daily;
            DailyProof p = null;
            try { p = JsonUtility.FromJson<DailyProof>(PlayerPrefs.GetString(key, "")); } catch { }
            if (p == null) p = new DailyProof();
            int i = run.ShownFloor - 1;
            while (p.runs.Count > i) { p.runs.RemoveAt(p.runs.Count - 1); p.boards.RemoveAt(p.boards.Count - 1); }
            p.boards.Add(Daily.BoardCode(board));
            p.runs.Add(JsonUtility.ToJson(run));
            PlayerPrefs.SetString(key, JsonUtility.ToJson(p));
            PlayerPrefs.Save();
        }

        void PostDaily(RunState r, bool won)
        {
            if (UpdateRequired) return;
            var s = new DailyScore { pid = MyPid, name = MyName, hero = r.hero, day = r.daily, floor = r.ShownFloor, souls = r.souls, won = won, t = CoopNet.Now, ver = Application.version };
            s.proof = PlayerPrefs.GetString("dd_daily_proof_" + r.daily, "");
            dailyBoard[s.pid] = s;
            EnsureNet(() => net.Publish(CoopNet.DailyTopic(s.day, s.pid), JsonUtility.ToJson(s), true));
        }

        // replayed scores: key pid|t -> true (checked), false (failed)
        readonly Dictionary<string, bool> dailyChecked = new Dictionary<string, bool>();

        /// <summary>Checks one waiting score per frame (each takes up to five floor replays).</summary>
        void CheckOneDaily()
        {
            foreach (var d in dailyBoard.Values)
            {
                string k = d.pid + "|" + d.t;
                if (dailyChecked.ContainsKey(k)) continue;
                bool ok = false;
                if (d.ver == Application.version)
                {
                    DailyProof p = null;
                    try { p = JsonUtility.FromJson<DailyProof>(d.proof ?? ""); } catch { }
                    try { ok = Daily.Verify(d, p, out string why); if (!ok) Debug.Log("[DungeonDraft] daily score of " + d.name + " rejected: " + why); }
                    catch (System.Exception e) { Debug.LogWarning("[DungeonDraft] daily check failed: " + e.Message); ok = false; }
                }
                dailyChecked[k] = ok;
                return;
            }
        }

        List<DailyScore> DailyTop()
        {
            CheckOneDaily();
            var l = new List<DailyScore>();
            // only scores that replay correctly (on this game version) count
            foreach (var d in dailyBoard.Values) if (dailyChecked.TryGetValue(d.pid + "|" + d.t, out bool ok) && ok) l.Add(d);
            l.Sort((a, b) => a.won != b.won ? (a.won ? -1 : 1) : a.floor != b.floor ? b.floor.CompareTo(a.floor) : b.souls.CompareTo(a.souls));
            return l;
        }

        // ---------------------------------------------------------------- screens
        void DrawLobby()
        {
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.6f));
            float y = Top + 4f * U;
            Txt(new Rect(X0, y, CW, 8f * U), "PLAY TOGETHER", 5.4f, GoldC, TextAnchor.MiddleCenter, fTitle);
            y += 9f * U;
            Txt(new Rect(X0 + 4f * U, y, CW - 8f * U, 5f * U), "Party: 2–4 players walk together.  Duel: build your rival's floor and try to break their hero.", 2.5f, Dim, TextAnchor.MiddleCenter, fBody, false);
            y += 7f * U;

            // name and hero
            Rect np = new Rect(X0 + 4f * U, y, CW - 8f * U, 22f * U);
            Panel(np);
            Txt(new Rect(np.x + 3f * U, np.y + 1f * U, 30f * U, 5f * U), "YOUR NAME", 2.6f, Dim, TextAnchor.MiddleLeft, fTitle, false);
            var ts = St(fBold, 3.2f, TextAnchor.MiddleLeft, false);
            ts.normal.textColor = Ink;
            string nm = GUI.TextField(new Rect(np.x + 3f * U, np.y + 6f * U, np.width - 6f * U, 6.5f * U), MyName, 14, ts);
            RRLine(new Rect(np.x + 2.5f * U, np.y + 5.8f * U, np.width - 5f * U, 7f * U), new Color(1, 1, 1, 0.25f), 1f, 1.5f);
            if (nm != MyName) MyName = nm;
            Txt(new Rect(np.x + 3f * U, np.y + 14f * U, 20f * U, 6f * U), "HERO", 2.6f, Dim, TextAnchor.MiddleLeft, fTitle, false);
            var hero = CoopHero;
            if (Button(new Rect(np.x + 16f * U, np.y + 14f * U, 7f * U, 6.5f * U), "<", Btn.Ghost, true, 3.4f)) CycleCoopHero(-1);
            Txt(new Rect(np.x + 24f * U, np.y + 14f * U, np.width - 40f * U, 6.5f * U), hero.name, 3.2f, GoldC, TextAnchor.MiddleCenter, fBold, false);
            if (Button(new Rect(np.xMax - 10f * U, np.y + 14f * U, 7f * U, 6.5f * U), ">", Btn.Ghost, true, 3.4f)) CycleCoopHero(1);
            y += 24f * U;

            bool ready = net != null && net.Connected && !netBusy;
            float hw2 = (CW - 10f * U) / 2f;
            if (Button(new Rect(X0 + 4f * U, y, hw2, 9f * U), "Host a party", Btn.Primary, ready || !netBusy, 3.4f)) HostGame("coop");
            if (Button(new Rect(X0 + 6f * U + hw2, y, hw2, 9f * U), "Host a duel", Btn.Primary, ready || !netBusy, 3.4f)) HostGame("duel");
            y += 11f * U;
            var cs = St(fTitle, 4f, TextAnchor.MiddleCenter, false);
            cs.normal.textColor = GoldC;
            Rect cf = new Rect(X0 + 4f * U, y, CW * 0.45f, 9f * U);
            RR(cf, new Color(0, 0, 0, 0.5f), 1.6f);
            RRLine(cf, new Color(1, 1, 1, 0.25f), 1f, 1.6f);
            joinInput = GUI.TextField(cf, joinInput, 4, cs).ToUpperInvariant();
            if (joinInput.Length == 0) Txt(cf, "CODE", 3.2f, new Color(1, 1, 1, 0.25f), TextAnchor.MiddleCenter, fTitle, false);
            if (Button(new Rect(cf.xMax + 2f * U, y, X0 + CW - 4f * U - cf.xMax - 2f * U, 9f * U), "Join", Btn.Normal, joinInput.Length == 4, 3.8f)) JoinGame(joinInput);
            y += 12f * U;

            Txt(new Rect(X0 + 4f * U, y, CW - 8f * U, 5f * U), "OPEN GAMES", 2.8f, Dim, TextAnchor.MiddleLeft, fTitle, false);
            y += 6f * U;
            int shown = 0;
            long now = CoopNet.Now;
            foreach (var o in openRooms.Values)
            {
                if (now - o.t > 90 || o.n >= o.max) continue;
                if (y > Screen.height - Bot - 24f * U) break;
                Rect r = new Rect(X0 + 4f * U, y, CW - 8f * U, 8.5f * U);
                Panel(r, 0.9f);
                Txt(new Rect(r.x + 3f * U, r.y, r.width * 0.62f, r.height), o.host + (o.mode == "duel" ? "'s duel" : "'s party") + "   ·   " + o.n + "/" + o.max, 3f, Ink, TextAnchor.MiddleLeft, fBold, false);
                if (Button(new Rect(r.xMax - 20f * U, r.y + 1f * U, 18f * U, r.height - 2f * U), "Join " + o.code, Btn.Normal, true, 2.8f)) JoinGame(o.code);
                y += 9.5f * U;
                shown++;
            }
            if (shown == 0) Txt(new Rect(X0 + 4f * U, y, CW - 8f * U, 6f * U), netBusy ? "Connecting…" : "No open games right now. Host one and share the code.", 2.7f, Dim, TextAnchor.MiddleLeft, fBody, false);
            if (netStatus != null) Txt(new Rect(X0, Screen.height - Bot - 20f * U, CW, 6f * U), netStatus, 2.8f, Pal.H("FF9A7A"), TextAnchor.MiddleCenter, fBold, false);
            if (Button(new Rect(X0 + CW * 0.3f, Screen.height - Bot - 11f * U, CW * 0.4f, 8.5f * U), "Back", Btn.Normal)) { netStatus = null; if (net != null) net.Unsubscribe(CoopNet.Root + "open/+"); scr = Scr.Title; }
        }

        void CycleCoopHero(int dir)
        {
            var list = Db.Heroes.FindAll(h => meta.HeroAvailable(h));
            int i = Mathf.Max(0, list.IndexOf(CoopHero));
            var h2 = list[(i + dir + list.Count) % list.Count];
            PlayerPrefs.SetString("dd_coop_hero", h2.id);
            if (coop && cst != null && cst.phase == 0) SendUp(new CoopUp { t = "hero", hero = h2.id });
        }

        void DrawRoom()
        {
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.6f));
            float y = Top + 4f * U;
            Txt(new Rect(X0, y, CW, 8f * U), (cst != null && cst.Duel ? "DUEL " : "PARTY ") + coopCode, 5.4f, GoldC, TextAnchor.MiddleCenter, fTitle);
            y += 9f * U;
            Txt(new Rect(X0, y, CW, 5f * U), coopHosting ? (cst != null && cst.Duel ? "Share the code with your rival. Start when they're here." : "Share the code. Start when everyone is here (2–4 players).") : "Waiting for the host to start.", 2.7f, Dim, TextAnchor.MiddleCenter, fBody, false);
            y += 8f * U;
            if (cst == null) { Txt(new Rect(X0, y, CW, 6f * U), netStatus ?? "Joining…", 3f, Ink, TextAnchor.MiddleCenter, fBold); }
            else
            {
                for (int i = 0; i < cst.players.Count; i++)
                {
                    var p = cst.players[i];
                    var h = Db.Heroes.Find(x => x.id == p.hero) ?? Db.Heroes[0];
                    Rect r = new Rect(X0 + 4f * U, y, CW - 8f * U, 11f * U);
                    Panel(r, p.pid == MyPid ? 1f : 0.85f);
                    Txt(new Rect(r.x + 3f * U, r.y + 0.8f * U, r.width - 6f * U, 5f * U), p.name + (i == 0 ? "   ·   host" : "") + (p.pid == MyPid ? "   (you)" : ""), 3.2f, p.pid == MyPid ? GoldC : Ink, TextAnchor.MiddleLeft, fBold, false);
                    Txt(new Rect(r.x + 3f * U, r.y + 5.6f * U, r.width - 6f * U, 4.5f * U), h.name + "  ·  " + h.passive, 2.6f, Dim, TextAnchor.MiddleLeft, fBody, false);
                    y += 12.5f * U;
                }
                for (int i = cst.players.Count; i < (cst.Duel ? 2 : 4); i++)
                {
                    Rect r = new Rect(X0 + 4f * U, y, CW - 8f * U, 11f * U);
                    RRLine(r, new Color(1, 1, 1, 0.12f), 1f, 2f);
                    Txt(r, "free seat", 2.8f, new Color(1, 1, 1, 0.25f), TextAnchor.MiddleCenter, fBody, false);
                    y += 12.5f * U;
                }
                y += 2f * U;
                var hero = CoopHero;
                if (Button(new Rect(X0 + 4f * U, y, 9f * U, 7.5f * U), "<", Btn.Ghost, true, 3.4f)) CycleCoopHero(-1);
                Txt(new Rect(X0 + 14f * U, y, CW - 28f * U, 7.5f * U), "Your hero: " + hero.name, 3.2f, GoldC, TextAnchor.MiddleCenter, fBold, false);
                if (Button(new Rect(X0 + CW - 13f * U, y, 9f * U, 7.5f * U), ">", Btn.Ghost, true, 3.4f)) CycleCoopHero(1);
                y += 10f * U;
                Txt(new Rect(X0 + 4f * U, y, CW - 8f * U, 10f * U), cst.Duel ? "You build your rival's floor with their own cards, then their hero walks it. Then they build yours. The first hero to fall loses." : "More players, more monsters: every room holds one per hero, and bosses grow with the party. Mixed classes make duo moves.", 2.5f, Dim, TextAnchor.UpperCenter, fBody, false);
                y += 11f * U;
                if (Button(new Rect(X0 + CW * 0.2f, y, CW * 0.6f, 7.5f * U), VoiceModeName, Btn.Ghost, true, 3f)) CycleVoice();
                if (coopHosting && Button(new Rect(X0 + 8f * U, Screen.height - Bot - 22f * U, CW - 16f * U, 9.5f * U), "Start (" + cst.players.Count + "/" + (cst.Duel ? 2 : 4) + ")", Btn.Primary, cst.players.Count >= 2, 4f))
                    SendUp(new CoopUp { t = "start" });
            }
            if (netStatus != null && cst != null) Txt(new Rect(X0, Screen.height - Bot - 28f * U, CW, 5f * U), netStatus, 2.7f, Pal.H("FF9A7A"), TextAnchor.MiddleCenter, fBold, false);
            if (Button(new Rect(X0 + CW * 0.3f, Screen.height - Bot - 11f * U, CW * 0.4f, 8.5f * U), "Leave", Btn.Normal)) { LeaveCoop(); scr = Scr.Lobby; }
        }

        /// <summary>Who is in the party, whose turn it is, who is done (shown while building and walking).</summary>
        void DrawPartyStrip(float y)
        {
            if (!coop || cst == null) return;
            int n = cst.players.Count;
            float gap = 1.2f * U, w = (CW - 4f * U - gap * (n - 1)) / n;
            for (int i = 0; i < n; i++)
            {
                var p = cst.players[i];
                Rect r = new Rect(X0 + 2f * U + i * (w + gap), y, w, 7.5f * U);
                bool turn = cst.Duel ? (cst.phase == 1 ? cst.builder == i : cst.walker == i) : cst.phase == 1 && cst.turn == i && !p.done;
                RR(r, new Color(0.08f, 0.07f, 0.1f, p.gone ? 0.4f : 0.88f), 1.5f);
                if (turn) RRLine(r, new Color(1f, 0.82f, 0.35f, 0.6f + 0.4f * Mathf.Sin(Time.time * 5f)), U * 0.45f, 1.5f);
                if (Speaking(p.pid)) RRLine(r, new Color(0.35f, 1f, 0.55f, 0.95f), U * 0.55f, 1.5f);
                var h = Db.Heroes.Find(x => x.id == p.hero) ?? Db.Heroes[0];
                string label = (p.pid == MyPid ? "You" : p.name) + (p.gone ? " (left)" : p.away ? " (away)" : cst.Duel ? (i == cst.builder ? " · builds" : " · walks") : cst.phase == 1 && p.done ? " ✓" : "");
                FitTxt(new Rect(r.x + 1f * U, r.y + 0.3f * U, r.width - 2f * U, 3.8f * U), label, 2.3f, p.pid == MyPid ? GoldC : Ink, fBold);
                float hp = i < partyHp.Count && scr == Scr.Walk ? partyHp[i] : p.hp, mx = i < partyMax.Count && scr == Scr.Walk ? partyMax[i] : p.max;
                if (p.pid == MyPid && run != null) { hp = scr == Scr.Walk ? shownHp : run.hp; mx = run.MaxHp; }
                if (mx > 0) Bar(new Rect(r.x + 1f * U, r.y + 4.6f * U, r.width - 2f * U, 1.6f * U), Mathf.Clamp01(hp / mx), hp <= 0 ? Pal.H("666666") : Pal.H("D84040"), new Color(0, 0, 0, 0.6f));
                else Txt(new Rect(r.x + 1f * U, r.y + 3.6f * U, r.width - 2f * U, 3.6f * U), h.name.Split(' ')[1], 2f, Dim, TextAnchor.MiddleCenter, fBody, false);
            }
        }

        string CoopBuildLine()
        {
            if (cst == null) return null;
            int me = MyIdx;
            if (me < 0) return null;
            if (cst.phase == 2) return "Everyone is done. The party sets off…";
            if (cst.players[me].done) return "You're done. Waiting for the others to finish the floor.";
            if (MyTurn)
            {
                if (coopPending != null) return "Placing…";
                if (CursesLeft()) return "Your turn. Curses in your hand must be placed.";
                return board.ReachesExit() ? "Your turn: place a room, or press Done if you're happy with the floor." : "Your turn: place a room. The path must reach the exit.";
            }
            var t = cst.turn >= 0 && cst.turn < cst.players.Count ? cst.players[cst.turn] : null;
            return t != null ? t.name + " is placing a room…" : null;
        }
    }
}
