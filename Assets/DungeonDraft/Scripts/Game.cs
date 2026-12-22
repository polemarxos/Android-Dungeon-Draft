using System.Collections.Generic;
using UnityEngine;

namespace DungeonDraft
{
    /// <summary>Starts the game automatically in any scene: no scene setup or prefabs needed.</summary>
    public static class Boot
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Start()
        {
            if (Object.FindAnyObjectByType<Game>() != null) return;
            new GameObject(GameInfo.Name).AddComponent<Game>();
        }
    }

    public enum Scr { Title, Heroes, Unlocks, Build, Walk, Reward, Camp, End, Book, Lobby, Room }

    class Floater
    {
        public Vector3 world;
        public string text;
        public Color col;
        public float t, life = 1.2f, size = 1f;
        public bool big;
    }

    /// <summary>The game: screens, input, the build phase and the playback of a floor.</summary>
    public partial class Game : MonoBehaviour
    {
        public static Game I;
        Meta meta;
        RunState run;
        Board board;
        Diorama dio;
        Sfx sfx;
        Scr scr = Scr.Title;

        // build
        int sel = -1;
        int pressIdx = -1;
        Vector2Int? roomInfo;               // a placed room whose info panel is open
        Vector2Int? shownRoomInfo;
        Vector2 pressPos;
        bool dragging;
        List<Vector2Int> route;
        List<Combo> combos = new List<Combo>();
        Vector2Int? hoverCell;
        // combo hints for the selected card: empty spots and the combos placing it there would make
        readonly Dictionary<Vector2Int, List<ComboKind>> hints = new Dictionary<Vector2Int, List<ComboKind>>();
        string hintKey = "";

        // guided first floor
        static readonly string[] TutCard = { "goblin_den", "goblin_den", "spike_hall", "campfire" };
        static readonly Vector2Int[] TutCell = { new Vector2Int(1, 1), new Vector2Int(1, 2), new Vector2Int(2, 2), new Vector2Int(1, 3) };
        static readonly string[] TutText =
        {
            "Monster rooms give XP and gold. Drag the Goblin Den onto the glowing spot above the entrance.",
            "Two of the same monster side by side make a NEST: one bigger fight, +50% loot. Put the other Goblin Den above it.",
            "A Spike Hall hurts the monsters next to it. Place it beside the goblins.",
            "The Campfire heals the hero. Put it at the top: the path now reaches the exit and a ghost of the hero shows his walk.",
            "Add the rest anywhere (the Rogue loves treasure), then press GO.",
        };
        bool Tut => run != null && run.tutorial && run.floor == 1 && scr == Scr.Build;
        bool TutGuided => Tut && run.tutStep < TutCard.Length;

        // walk playback
        List<Ev> evs;
        int evIdx;
        float evWait;
        FloorResult res;
        readonly List<Actor> foes = new List<Actor>();
        readonly List<int> foeHp = new List<int>();
        readonly List<int> foeMax = new List<int>();
        readonly List<string> foeNames = new List<string>();
        bool inFight;
        string fightTitle;
        Vector2Int heroCell, prevCell;
        int shownHp, shownMax, shownGold, shownLevel = 1;
        bool skipping;
        float walkSpeed = 1f;

        readonly List<Floater> floaters = new List<Floater>();
        string toast; float toastT;
        string banner, bannerSub; float bannerT;

        // overlays
        bool deckView, deckRemove, confirmQuit, settings, help;
        int helpPage;
        int gearPopPack = -1, gearPopSlot = -1;
        int rewardStep;
        bool endWon;
        int endSouls, endFloor;
        string endKiller;
        Vector2 scroll;

        void Awake()
        {
            I = this;
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Input.multiTouchEnabled = false;
            CloudInit();
            meta = Meta.Load();
            Fx.High = meta.gfx == 0 ? AutoHigh() : meta.gfx == 2;
            dio = gameObject.AddComponent<Diorama>();
            dio.Init();
            sfx = Sfx.Create(transform);
            // the old "Sound off" switch becomes zero volume on the new sliders
            if (!meta.sound) { sfx.SetVolumes(0f, 0f); meta.sound = true; meta.Save(); }
            walkSpeed = meta.fast ? 2f : 1f;
            Art.SetTileStyle(meta.tiles);
            dio.RenderCardArt();
            InitUI();
            ShowTitle();
            if (!meta.seenHelp) { help = true; helpPage = 0; }
        }

        void OnApplicationPause(bool paused)
        {
            if (quitting) return;
            if (paused)
            {
                meta.Save();
                if (run != null && scr != Scr.Walk) run.Save();
                // only over a connection that's already open: a new one could still be starting while Android closes the app
                if (net != null && net.Connected) CloudUpload(false); else if (SignedIn) cloudDirty = true;
            }
            else CoopResume();
        }

        bool quitting;

        /// <summary>
        /// Closing the game: save, then shut down everything that runs beside the main thread (the online
        /// connection and its reader thread, the microphone, the voice stream, background work), so nothing
        /// is left running while Android tears the app down.
        /// </summary>
        void Shutdown()
        {
            if (quitting) return;
            quitting = true;
            try { meta?.Save(); if (run != null && scr != Scr.Walk && !coop) run.Save(); } catch { }
            try { if (net != null && net.Connected && SignedIn) CloudUpload(false); } catch { }
            try { VoiceShutdown(); } catch { }
            try { StopAllCoroutines(); } catch { }
            try { net?.Close(); } catch { }
            try { net?.Join(300); } catch { }
            net = null;
        }

        void OnApplicationQuit() => Shutdown();
        void OnDestroy() => Shutdown();

        /// <summary>Back on the title screen: close down cleanly, then quit.</summary>
        void QuitGame()
        {
            Shutdown();
            Application.Quit();
        }

        // ---------------------------------------------------------------- screens
        void ShowTitle()
        {
            duelResult = null;
            scr = Scr.Title;
            run = null;
            board = DemoBoard();
            dio.ClearBoard();
            dio.SyncBoard(board);
            dio.SpawnHero(Db.Heroes[0], Db.Cos(meta.HeroLook(Db.Heroes[0].id)));
            dio.hero.Place(Diorama.Cell(new Vector2Int(1, 1)) + new Vector3(0.1f, 0.02f, -0.1f));
            dio.hero.Face(Vector3.forward);
            dio.SetCombos(board.Combos());
            dio.SetRoute(null);
            dio.SetSlots(null);
        }

        static Board DemoBoard()
        {
            var b = new Board { boss = null };
            b.Place(new Vector2Int(1, 1), "campfire");
            b.Place(new Vector2Int(1, 2), "skeleton_crypt");
            b.Place(new Vector2Int(0, 2), "library");
            b.Place(new Vector2Int(2, 2), "vault");
            b.Place(new Vector2Int(1, 3), "goblin_den");
            b.Place(new Vector2Int(2, 3), "gem_vein");
            b.Place(new Vector2Int(0, 3), "spike_hall");
            return b;
        }

        void StartRun(HeroDef h, string mode = "normal")
        {
            duelResult = null;
            RunState.Clear();
            run = RunState.New(h, meta, 0, mode);
            run.tutorial = !meta.tutorialDone && h.id == "rogue" && mode == "normal";
            meta.runs++;
            meta.Save();
            BeginFloor(true);
        }

        void ContinueRun()
        {
            run = RunState.Load();
            if (run == null) { RunState.Clear(); ShowTitle(); return; }
            switch (run.phase)
            {
                case "reward": EnterReward(false); break;
                case "camp": EnterCamp(false); break;
                default: BeginFloor(run.hand.Count == 0 && (run.placed == null || run.placed.Count == 0)); break;
            }
        }

        void BeginFloor(bool redraw)
        {
            roomInfo = null;
            board = new Board { boss = run.BossId };
            Diorama.CurrentRun = run;
            dio.SetAct(run.Act);
            if (redraw) run.DrawHand(meta);
            else RestorePlacements();
            if (redraw && run.tutorial && run.floor == 1)
            {
                run.hand.Clear();
                run.hand.AddRange(new[] { "goblin_den", "goblin_den", "spike_hall", "campfire", "vault", "coin_cache" });
                run.tutStep = 0;
            }
            run.phase = "build";
            run.Save();
            sel = -1;
            dio.ClearBoard();
            dio.SyncBoard(board);
            dio.SpawnHero(run.H, Db.Cos(meta.HeroLook(run.hero)), run);
            heroCell = GameInfo.Entrance;
            dio.hero.Place(Diorama.Cell(GameInfo.Entrance) + new Vector3(0, 0.02f, -0.12f));
            dio.hero.Face(Vector3.forward);
            scr = Scr.Build;
            RefreshPlan();
            shownHp = run.hp; shownMax = run.MaxHp; shownGold = run.gold;
            Banner(run.floor == run.MaxFloor ? "Final floor" : (run.mode == "daily" ? "Daily floor " + run.ShownFloor : "Floor " + run.floor), run.BossFloor ? "A boss waits at the exit" : "Danger target " + run.DangerTarget);
            if (run.BossFloor) sfx.Play("boss", 0.6f);
            else sfx.Play("door", 0.6f);
        }

        /// <summary>Rebuilds the grid from the saved placements (the app was closed in the middle of building).</summary>
        void RestorePlacements()
        {
            if (run.placed == null) { run.placed = new List<string>(); return; }
            foreach (var s in run.placed)
            {
                var parts = s.Split(',');
                if (parts.Length != 3 || !int.TryParse(parts[0], out int x) || !int.TryParse(parts[1], out int y) || !Db.Cards.ContainsKey(parts[2])) continue;
                var p = new Vector2Int(x, y);
                if (board.CanPlace(p)) board.Place(p, parts[2]);
                else run.hand.Add(parts[2]); // shouldn't happen; never lose the card
            }
            SyncPlacements();
        }

        void SyncPlacements()
        {
            run.placed.Clear();
            foreach (var p in board.order) run.placed.Add(p.x + "," + p.y + "," + board.At(p));
        }

        void RefreshPlan()
        {
            combos = board.Combos();
            dio.SetCombos(combos);
            if (coop && cst != null) { var lead = CoopNet.LeaderRun(cst); route = board.ReachesExit() ? board.PlanRoute(lead, lead.Rng(9)) : null; }
            else route = board.ReachesExit() ? board.PlanRoute(run, run.Rng(9)) : null;
            dio.SetRoute(route);
            hintKey = "";
        }

        bool CursesLeft()
        {
            foreach (var id in run.hand) if (Db.Cards[id].type == CardType.Curse) return true;
            return false;
        }

        bool CanGo => scr == Scr.Build && board.ReachesExit() && !CursesLeft();

        void PlaceCard(int handIdx, Vector2Int cell)
        {
            if (handIdx < 0 || handIdx >= run.hand.Count) return;
            if (coop) { CoopPlace(handIdx, cell); return; }
            if (TutGuided)
            {
                if (run.hand[handIdx] != TutCard[run.tutStep] || cell != TutCell[run.tutStep]) { Toast("Follow the guide, or tap Skip guide"); sel = -1; return; }
                run.tutStep++;
            }
            if (!board.CanPlace(cell))
            {
                Toast(Board.Inside(cell) && !board.Node(cell) ? "Rooms must touch the entrance or another room" : "That spot is taken");
                return;
            }
            board.Place(cell, run.hand[handIdx]);
            run.hand.RemoveAt(handIdx);
            roomInfo = null;
            SyncPlacements();
            sel = -1;
            sfx.Play("place");
            dio.SyncBoard(board);
            RefreshPlan();
            if (board.ReachesExit() && route != null && !CursesLeft() && run.floor == 1 && run.hand.Count > 0 && meta.runs <= 1)
                Toast("The path is open. Add more rooms or press Go");
        }

        void TakeBack(Vector2Int cell)
        {
            if (!board.Placed(cell)) return;
            if (TutGuided) { Toast("Follow the guide, or tap Skip guide"); return; }
            if (!board.CanRemove(cell)) { Toast("Other rooms are linked through this one"); return; }
            string id = board.Remove(cell);
            run.hand.Add(id);
            SyncPlacements();
            sfx.Play("undo");
            dio.ClearMonsters(cell);
            dio.SyncBoard(board);
            RefreshPlan();
        }

        void Undo()
        {
            for (int i = board.order.Count - 1; i >= 0; i--)
            {
                var p = board.order[i];
                if (board.CanRemove(p)) { TakeBack(p); return; }
            }
        }

        void Go()
        {
            if (!CanGo) return;
            sfx.Play("door");
            if (run.tutorial) { run.tutorial = false; meta.tutorialDone = true; meta.Save(); }
            DiscoverCombos();
            run.hand.Clear();
            run.placed.Clear();
            shownLevel = run.level;
            shownGold = run.gold;
            killsBefore = run.kills;
            if (run.mode == "daily") RecordDaily();
            var sim = new Sim(run, board, run.mode == "daily" ? new Meta() : meta);
            sim.Run(route);
            evs = sim.events;
            res = sim.result;
            evIdx = 0;
            evWait = 0.3f;
            skipping = false;
            inFight = false;
            foes.Clear(); foeHp.Clear(); foeMax.Clear(); foeNames.Clear();
            heroCell = prevCell = GameInfo.Entrance;
            dio.SetSlots(null);
            dio.SetPulse(null, Color.clear);
            scr = Scr.Walk;
            dio.cinematic = !meta.boardCam;
            dio.BeginFollow();
        }

        /// <summary>Combos on the hero's route that the player hasn't found before go into the combo book (+10 souls each).</summary>
        void DiscoverCombos()
        {
            var found = new List<string>();
            foreach (var c in combos)
            {
                string k = c.kind.ToString();
                if (meta.discovered.Contains(k) || found.Contains(k)) continue;
                if (route == null || (!route.Contains(c.a) && !route.Contains(c.b))) continue;
                found.Add(k);
            }
            if (found.Count == 0) return;
            meta.discovered.AddRange(found);
            run.souls += 10 * found.Count;
            meta.Save();
            var names = new List<string>();
            foreach (var k in found) names.Add(Combo.Title((ComboKind)System.Enum.Parse(typeof(ComboKind), k)));
            Banner("New combo!", string.Join(", ", names) + "  ·  +" + 10 * found.Count + " souls");
            sfx.Play("level", 0.7f);
        }

        void SkipTutorial()
        {
            run.tutorial = false;
            meta.tutorialDone = true;
            meta.Save();
            run.Save();
        }

        /// <summary>Recomputes which empty spots would make a new combo with the selected card.</summary>
        void RefreshHints()
        {
            string id = sel >= 0 && sel < run.hand.Count ? run.hand[sel] : null;
            string key = id + "|" + board.Count + "|" + string.Join(",", run.placed);
            if (key == hintKey) return;
            hintKey = key;
            hints.Clear();
            if (id != null)
                for (int x = 0; x < GameInfo.GridW; x++)
                    for (int y = 0; y < GameInfo.GridH; y++)
                    {
                        var p = new Vector2Int(x, y);
                        if (!board.CanPlace(p)) continue;
                        var b = board.Clone();
                        b.Place(p, id);
                        foreach (var c in b.Combos())
                            if (c.a == p || c.b == p)
                            {
                                if (!hints.TryGetValue(p, out var l)) { l = new List<ComboKind>(); hints[p] = l; }
                                if (!l.Contains(c.kind)) l.Add(c.kind);
                            }
                    }
            dio.SetSlots(board, true, hints, TutGuided ? TutCell[run.tutStep] : (Vector2Int?)null);
        }

        // ---------------------------------------------------------------- update / input
        void Update()
        {
            TickHitStop();
            ZoomUpdate();
            // battery: 60 FPS while things move (the walk, fights, a finger on the screen), 30 when it's still
            bool busy = scr == Scr.Walk || Input.GetMouseButton(0) || Input.touchCount > 0 || dio.Moving;
            int fps = busy ? 60 : 30;
            if (Application.targetFrameRate != fps) Application.targetFrameRate = fps;
            sfx.InRun(run != null && (scr == Scr.Build || scr == Scr.Walk || scr == Scr.Reward || scr == Scr.Camp || scr == Scr.End));
            if (scr != Scr.Build) roomInfo = null;
            if (roomInfo != shownRoomInfo && !dragging)
            {
                shownRoomInfo = roomInfo;
                dio.SetPulse(roomInfo, new Color(0.55f, 0.85f, 1f, 0.85f));
            }
            CoopUpdate();
            CloudUpdate();
            UpdateTick();
            VoiceUpdate();
            if (scr != Scr.Walk || skipping) dio.ToBoard();
            Actor.Speed = (scr == Scr.Walk ? walkSpeed * (skipping ? 6f : 1f) : 1f) * dio.slowmo;
            float top = 1f - HudBottom() / Screen.height;
            float bottom = BoardBottom() / Screen.height;
            dio.Fit(bottom, top);

            for (int i = floaters.Count - 1; i >= 0; i--)
            {
                floaters[i].t += Time.deltaTime * (scr == Scr.Walk ? Mathf.Max(1f, walkSpeed) : 1f);
                if (floaters[i].t >= floaters[i].life) floaters.RemoveAt(i);
            }
            if (toastT > 0f) toastT -= Time.deltaTime;
            if (bannerT > 0f) bannerT -= Time.deltaTime;

            if (Input.GetKeyDown(KeyCode.Escape)) Back();

            if (scr == Scr.Build) { RefreshHints(); BuildInput(); }
            if (scr == Scr.Walk) Playback();

            if (dio.ArtLost()) dio.RebuildArt();
        }

        void Back()
        {
            if (help) { help = false; return; }
            if (gearPopPack >= 0 || gearPopSlot >= 0) { gearPopPack = gearPopSlot = -1; return; }
            if (deckView) { deckView = false; deckRemove = false; return; }
            if (settings && cloudOpen) { if (cloudUi != "" && cloudFound == null && !cloudBusy) cloudUi = ""; else if (!cloudBusy) { cloudOpen = false; cloudFound = null; } return; }
            if (settings) { settings = false; return; }
            if (confirmQuit) { confirmQuit = false; return; }
            switch (scr)
            {
                case Scr.Title: QuitGame(); break;
                case Scr.Heroes: case Scr.Unlocks: case Scr.Book: scr = Scr.Title; break;
                case Scr.Build: confirmQuit = true; break;
                case Scr.Camp: case Scr.Reward: confirmQuit = true; break;
                case Scr.End: ShowTitle(); break;
            }
        }

        bool OverlayOpen => help || deckView || confirmQuit || settings || gearPopPack >= 0 || gearPopSlot >= 0 || (updateOpen && scr == Scr.Title);

        void BuildInput()
        {
            if (dragShotPos != null) return;   // the tour is staging a drag for a screenshot
            if (OverlayOpen) { pressIdx = -1; dragging = false; roomPress = null; roomDragging = false; return; }
            Vector2 mouse = Input.mousePosition;
            Vector2 gui = new Vector2(mouse.x, Screen.height - mouse.y);

            // cards are only ever dragged: pick one up from the hand, drop it on a glowing spot,
            // or on a placed room to swap them (the old room goes back to the hand)
            if (pressIdx >= 0)
            {
                if (Input.GetMouseButton(0))
                {
                    if (!dragging && zoomCard == null && (gui - pressPos).magnitude > U * 3f) { dragging = true; sel = pressIdx; roomInfo = null; sfx.Play("pick", 0.7f); }
                    if (dragging)
                    {
                        hoverCell = dio.ScreenToCell(mouse, out var c) ? c : (Vector2Int?)null;
                        var hc = hoverCell;
                        if (hc != null && board.CanPlace(hc.Value)) dio.SetPulse(hc, new Color(1f, 0.85f, 0.4f, 0.8f));
                        else if (hc != null && CanSwap(hc.Value)) dio.SetPulse(hc, new Color(1f, 0.5f, 0.15f, 0.9f));
                        else dio.SetPulse(null, Color.clear);
                    }
                }
                else
                {
                    if (dragging)
                    {
                        var hc = hoverCell;
                        if (hc != null && board.CanPlace(hc.Value)) PlaceCard(pressIdx, hc.Value);
                        else if (hc != null && CanSwap(hc.Value)) SwapCard(pressIdx, hc.Value);
                        else if (hc != null) { PlaceCard(pressIdx, hc.Value); sfx.Play("error", 0.6f); }   // says why it can't go there
                        else sfx.Play("card", 0.4f, 0.9f);                                                   // dropped back in the hand
                    }
                    else if (!zoomUsed)
                    {
                        dragTips++;
                        if (dragTips <= 3 || dragTips % 5 == 0) Toast("Drag the card onto the board");
                        sfx.Play("card", 0.5f);
                    }
                    sel = -1;
                    pressIdx = -1;
                    dragging = false;
                    hoverCell = null;
                    dio.SetPulse(null, Color.clear);
                }
                return;
            }

            // a placed room: a tap opens its info panel; dragging it down into the hand takes it back
            bool onBoard = gui.y >= HudBottom() && gui.y <= BoardBottomGui() && !OverVoiceButton(gui) && !pttHeld;
            if (Input.GetMouseButtonDown(0))
            {
                roomPress = onBoard && dio.ScreenToCell(mouse, out var pc) && board.Placed(pc) ? pc : (Vector2Int?)null;
                roomPressPos = gui;
                roomDragging = false;
            }
            if (roomPress != null && Input.GetMouseButton(0))
            {
                if (!roomDragging && (gui - roomPressPos).magnitude > U * 3f)
                {
                    roomDragging = true; roomInfo = null;
                    sfx.Play("pick", 0.7f);
                }
                if (roomDragging)
                {
                    bool ok = CanTakeBack(roomPress.Value, out _);
                    dio.SetPulse(roomPress, ok ? new Color(0.45f, 0.75f, 1f, 0.9f) : new Color(1f, 0.3f, 0.25f, 0.9f));
                }
                return;
            }
            if (Input.GetMouseButtonUp(0))
            {
                var rp = roomPress;
                bool wasDrag = roomDragging;
                roomPress = null; roomDragging = false;
                if (wasDrag)
                {
                    dio.SetPulse(null, Color.clear);
                    if (rp != null && gui.y >= handZoneTop)
                    {
                        if (CanTakeBack(rp.Value, out string why)) TakeBackDrag(rp.Value);
                        else { Toast(why); sfx.Play("error", 0.6f); }
                    }
                    else sfx.Play("drop", 0.4f);
                    return;
                }
                if (!onBoard) return;
                if (!dio.ScreenToCell(mouse, out var cell)) { return; }
                if (board.Placed(cell)) { roomInfo = roomInfo == cell ? (Vector2Int?)null : cell; sfx.Play("card", 0.5f, 1.2f); }
                else roomInfo = null;
            }
        }
        Vector2Int? roomPress;
        Vector2 roomPressPos;
        bool roomDragging;
        float handZoneTop = float.MaxValue;

        /// <summary>Can this placed room go back to the hand? (solo: any; co-op: your own, on your turn; duel: the builder)</summary>
        bool CanTakeBack(Vector2Int cell, out string why)
        {
            why = null;
            if (!board.Placed(cell)) { why = ""; return false; }
            if (TutGuided) { why = "Follow the guide, or tap Skip guide"; return false; }
            if (!board.CanRemove(cell)) { why = "Other rooms are linked through this one"; return false; }
            if (!coop) return true;
            if (cst == null) { why = ""; return false; }
            if (cst.Duel) { if (!DuelBuilder) { why = "Only the builder can take rooms back"; return false; } return true; }
            foreach (var c in cst.board)
                if (c.x == cell.x && c.y == cell.y)
                {
                    if (c.owner != MyIdx) { why = "That room belongs to " + cst.players[c.owner].name; return false; }
                    if (!MyTurn) { why = "Wait for your turn"; return false; }
                    return true;
                }
            why = ""; return false;
        }

        void TakeBackDrag(Vector2Int cell)
        {
            if (coop) { CoopTakeBack(cell); return; }
            string name = Db.Cards[board.At(cell)].name;
            TakeBack(cell);
            Toast(name + " went back to your hand");
        }
        int dragTips;
        Vector2? dragShotPos;   // the screenshot tour's stand-in for a finger

        /// <summary>A placed room can be swapped for a hand card (solo; in co-op only your own rooms; the duel builder any room).</summary>
        bool CanSwap(Vector2Int cell)
        {
            if (!board.Placed(cell) || TutGuided) return false;
            if (!coop) return true;
            if (cst == null) return false;
            if (cst.Duel) return DuelBuilder;
            foreach (var c in cst.board) if (c.x == cell.x && c.y == cell.y) return c.owner == MyIdx;
            return false;
        }

        void SwapCard(int handIdx, Vector2Int cell)
        {
            if (handIdx < 0 || handIdx >= run.hand.Count || !CanSwap(cell)) return;
            if (coop) { CoopSwap(handIdx, cell); return; }
            string old = board.Replace(cell, run.hand[handIdx]);
            run.hand[handIdx] = old;
            roomInfo = null;
            SyncPlacements();
            sfx.Play("swap");
            Toast(Db.Cards[old].name + " went back to your hand");
            dio.ClearMonsters(cell);
            dio.SyncBoard(board);
            RefreshPlan();
        }

        // ---------------------------------------------------------------- playback
        Vector3 HeroSpot(Vector2Int cell, Vector2Int from)
        {
            Vector3 c = Diorama.Cell(cell);
            Vector3 f = Diorama.Cell(from);
            Vector3 d = f - c;
            if (d.sqrMagnitude < 0.001f) d = Vector3.back;
            return c + d.normalized * 0.2f + Vector3.up * 0.02f;
        }

        void Playback()
        {
            if (evs == null) return;
            float dt = Time.deltaTime * walkSpeed * (skipping ? 8f : 1f) * dio.slowmo;
            evWait -= dt;
            int guard = 0;
            while (evWait <= 0f && guard++ < 50)
            {
                if (evIdx >= evs.Count) { FinishWalk(); return; }
                var e = evs[evIdx++];
                evWait += Show(e);
                if (scr != Scr.Walk) return;
            }
        }

        /// <summary>A sideways shift in screen terms (the camera looks straight down the board's Z axis).</summary>
        static Vector3 SideOffset(float x) => new Vector3(x, 0f, 0f);

        Actor FoeAt(int idx) => idx >= 0 && idx < foes.Count ? foes[idx] : null;

        Vector3 Above(Actor a, float h = 0.45f) => a != null ? a.transform.position + Vector3.up * h : Diorama.Cell(heroCell) + Vector3.up * h;

        float Show(Ev e)
        {
            bool mine = !coop || e.hero == MyIdx;
            if (mine) { shownHp = Mathf.Max(0, e.heroHp); shownMax = e.heroMax; }
            if (coop && e.hero >= 0 && e.hero < partyHp.Count) { partyHp[e.hero] = Mathf.Max(0, e.heroHp); partyMax[e.hero] = e.heroMax; }
            var hero = coop ? PartyActor(e.hero) : dio.hero;
            if (hero == null) hero = dio.hero;
            switch (e.kind)
            {
                case EvKind.Move:
                {
                    prevCell = heroCell;
                    heroCell = e.cell;
                    if (coop)
                    {
                        for (int k = 0; k < party.Count; k++)
                            if (party[k] != null && party[k].gameObject.activeSelf && !party[k].Dead) party[k].MoveTo(HeroSpot(e.cell, prevCell) + Formation(k, Diorama.Cell(e.cell) - Diorama.Cell(prevCell)), 0.34f);
                    }
                    else hero.MoveTo(HeroSpot(e.cell, prevCell), 0.34f);
                    // monsters in the room the hero walks into notice them
                    var watch = dio.MonstersAt(e.cell);
                    if (watch != null && !skipping)
                        foreach (var m in watch)
                            if (m != null && m.gameObject.activeSelf && !m.Dead)
                            {
                                m.StopWander();
                                m.Face(HeroSpot(e.cell, prevCell) - m.transform.localPosition);
                                if (m.rig != null) m.Act(m.rig.taunt, 0.9f);
                            }
                    sfx.PlayAt("step", hero.transform.position, 0.5f);
                    return 0.36f;
                }
                case EvKind.FightStart:
                {
                    inFight = true;
                    fightTitle = e.s;
                    foes.Clear(); foeHp.Clear(); foeMax.Clear(); foeNames.Clear();
                    var here = dio.MonstersAt(e.cell);
                    var pool = new List<Actor>();
                    if (here != null) pool.AddRange(here);
                    // a nest: the neighbour's monsters join in
                    var partner = board.NestPartner(combos, e.cell);
                    if (Board.Inside(partner))
                    {
                        var there = dio.MonstersAt(partner);
                        if (there != null)
                            foreach (var a in there)
                            {
                                a.MoveTo(Diorama.Cell(e.cell) + new Vector3(Random.Range(-0.25f, 0.25f), 0.02f, Random.Range(0.05f, 0.3f)), 0.4f);
                                pool.Add(a);
                            }
                    }
                    for (int i = 0; i < e.names.Count; i++)
                    {
                        Actor a = i < pool.Count ? pool[i] : null;
                        if (a == null) a = dio.SpawnFoe(e.cell, e.arts[i], e.skins[i], new Vector3(Random.Range(-0.2f, 0.2f), 0.02f, 0.15f));
                        if (!a.gameObject.activeSelf) { a.gameObject.SetActive(true); a.Spawn(); }
                        a.StopWander();
                        a.Face(hero.transform.position - a.transform.position);
                        foes.Add(a);
                        foeHp.Add(e.hps[i]);
                        foeMax.Add(Mathf.Max(e.hps[i], 1));
                        foeNames.Add(e.names[i]);
                    }
                    if (foes.Count > 0) hero.Face(foes[0].transform.position - hero.transform.position);
                    if (coop && foes.Count > 0)
                    {
                        // the party lines up facing the monsters: a row across the way to them
                        Vector3 fc = Vector3.zero; foreach (var f in foes) fc += f.transform.localPosition; fc /= foes.Count;
                        Vector3 pc = Vector3.zero; int pn = 0;
                        foreach (var pa in party) if (pa != null && !pa.Dead && pa.gameObject.activeSelf) { pc += pa.transform.localPosition; pn++; }
                        if (pn > 0) pc /= pn;
                        var axis = fc - pc; axis.y = 0;
                        if (axis.sqrMagnitude < 0.0001f) axis = Vector3.forward;
                        var spot = fc - axis.normalized * 0.42f; spot.y = pc.y;
                        for (int k = 0; k < party.Count; k++)
                        {
                            var pa = party[k];
                            if (pa == null || pa.Dead || !pa.gameObject.activeSelf) continue;
                            pa.MoveTo(spot + Formation(k, axis), 0.3f);
                            pa.Face(fc - (spot + Formation(k, axis)));
                        }
                    }
                    bool boss = e.cell == GameInfo.Exit && board.boss != null;
                    if (!skipping) dio.FightFocus(foes, boss);
                    float extra = skipping ? 0f : HeroBeforeFight(hero, boss);
                    if (boss)
                    {
                        // boss intro: the camera swoops in, the name comes up, the boss roars
                        sfx.Play("roar"); dio.shake = 0.8f;
                        var bc = Db.Cards[board.boss];
                        Banner(e.s.ToUpperInvariant(), GameInfo.Acts[Mathf.Clamp(run.Act - 1, 0, 2)] + "  ·  floor " + run.floor);
                        if (!skipping && foes.Count > 0)
                        {
                            var ba = foes[foes.Count - 1];
                            dio.BossIntro(ba, 2.0f);
                            if (ba.rig != null) ba.Act(ba.rig.taunt ?? ba.rig.cheer, 1.6f);
                            Fx.Burst(Mid(ba) + Vector3.up * 0.2f, "summon");
                            return 2.3f + extra;
                        }
                    }
                    else if (e.elites != null && e.elites.Contains(1) && !skipping)
                    {
                        int ei = e.elites.IndexOf(1);
                        var fa = FoeAt(ei);
                        Float(Above(fa, 0.6f), "Elite!", Pal.H("FF8A4A"), 1.15f, true);
                        dio.Punch(0.4f, 0f);
                        return 0.9f + extra;
                    }
                    return (boss ? 1.1f : 0.45f) + extra;
                }
                case EvKind.HeroHit:
                {
                    var f = FoeAt(e.idx);
                    if (e.s == "shielded")
                    {
                        if (f != null) { hero.Lunge(f.transform.position - hero.transform.position); Fx.Burst(Mid(f), "magic"); }
                        Float(Above(f) + SideOffset(0.13f), "Shielded!", Pal.H("9FD8FF"), 1.1f);
                        sfx.PlayAt("block", f != null ? f.transform.position : hero.transform.position, 0.8f);
                        return 0.4f;
                    }
                    bool crit = e.s == "crit";
                    if (f != null)
                    {
                        hero.Lunge(f.transform.position - hero.transform.position);
                        f.Hit(Color.white);
                        Fx.Burst(Mid(f), crit ? "crit" : "hit");
                        if (!skipping) Fx.Burst(Mid(f), Impact(f));
                        if (!skipping && Caster()) Fx.Bolt(hero.HandPos(), Mid(f), run.hero == "cleric" ? Pal.H("FFE89A") : Pal.H("9AB8FF"), 0.18f, null);
                    }
                    if (e.idx < foeHp.Count) foeHp[e.idx] = e.b;
                    bool big = crit || (e.idx < foeMax.Count && e.a * 2 >= foeMax[e.idx] && e.b > 0);
                    if (big && !skipping) { dio.Punch(0.45f, 0f); HitStop(crit ? 0.09f : 0.05f); }
                    if (crit && !skipping) Flash(new Color(1f, 0.9f, 0.6f, 0.18f));
                    Float(Above(f) + SideOffset(0.13f), (crit ? "CRIT -" : "-") + e.a, crit ? Pal.H("FFD040") : new Color(1f, 0.95f, 0.8f), big ? 1.35f : 1.1f, big);
                    Vector3 fp = f != null ? f.transform.position : hero.transform.position;
                    if (crit) sfx.PlayAt("crit", fp, 0.9f);
                    else { sfx.PlayAt("slash", fp, 0.7f); sfx.PlayAt("hit", fp, big ? 0.85f : 0.65f, big ? 0.9f : 1f); }
                    dio.shake = Mathf.Max(dio.shake, 0.15f);
                    return 0.4f;
                }
                case EvKind.AllyHit:
                {
                    var f = FoeAt(e.idx);
                    if (f != null) f.Hit(Pal.H("A0D8FF"));
                    if (e.idx < foeHp.Count) foeHp[e.idx] = e.b;
                    string what = e.s ?? "ally";
                    var col = what == "arcane" ? Pal.H("B48CFF") : what == "chain" ? Pal.H("8FD8FF") : what == "thorns" ? Pal.H("9AE07A") : Pal.H("A0D8FF");
                    Float(Above(f, 0.55f), "-" + e.a + " " + what, col, 0.8f);
                    if (!skipping && (what == "arcane" || what == "chain") && f != null) Fx.Bolt(hero.HandPos() + Vector3.up * 0.1f, Mid(f), col, what == "chain" ? 0.12f : 0.25f);
                    return 0.25f;
                }
                case EvKind.Phase:
                {
                    var f = FoeAt(e.idx);
                    if (e.idx < foeHp.Count) foeHp[e.idx] = e.b;
                    if (f != null) { f.Hit(Pal.H("FF3010")); if (f.rig != null) f.Act(f.rig.taunt ?? f.rig.cheer, 1.2f); Fx.Burst(Mid(f) + Vector3.up * 0.15f, "summon"); }
                    Banner("PHASE TWO", e.s);
                    sfx.Play("roar", 0.8f, 0.85f);
                    dio.shake = Mathf.Max(dio.shake, 0.6f);
                    if (!skipping) { dio.Punch(1f, 0.7f); Flash(new Color(1f, 0.2f, 0.1f, 0.35f)); }
                    return skipping ? 0.2f : 1.4f;
                }
                case EvKind.Dodge:
                {
                    var f = FoeAt(e.idx);
                    if (f != null) f.Lunge(hero.transform.position - f.transform.position);
                    string what = e.s ?? "Dodge!";
                    if (!skipping)
                    {
                        if (what.StartsWith("Blocked")) { if (!hero.Act("Block_Hit", 0.5f)) hero.Act("Block", 0.5f); sfx.PlayAt("block", hero.transform.position, 0.8f); }
                        else if (what.StartsWith("Shield")) { Fx.Burst(Mid(hero), "magic"); sfx.Play("magic", 0.4f, 1.4f); }
                        else hero.Act("Dodge_Backward", 0.5f);
                    }
                    Float(Above(hero) + SideOffset(-0.13f), what, Pal.H("9FD8FF"), 1f);
                    return 0.4f;
                }
                case EvKind.EnemyHit:
                {
                    var f = FoeAt(e.idx);
                    if (f != null) f.Lunge(hero.transform.position - f.transform.position);
                    {
                        var att = FoeAt(e.idx);
                        bool light = e.a <= 1;
                        hero.Hit(Pal.H("FF3030"), light);
                        if (att != null && !light) hero.Knock(hero.transform.position - att.transform.position);
                        if (att != null && att.rig != null && att.rig.attack != null && att.rig.attack.StartsWith("Spellcast"))
                        { if (!skipping) Fx.Bolt(att.HandPos(), Mid(hero), Pal.H("B070FF"), 0.22f, "summon"); else Fx.Burst(Mid(hero), "summon"); }
                        if (!skipping && att != null && att.art == 26 && e.a >= 6) Fx.Bolt(Mid(att) + Vector3.up * 0.25f, Mid(hero), Pal.H("FF7020"), 0.25f, "crit");
                    }
                    Fx.Burst(Mid(hero), "hurt");
                    Float(Above(hero) + SideOffset(-0.13f), "-" + e.a, Pal.H("FF5050"), 1.15f);
                    sfx.PlayAt("hurt", hero.transform.position, 0.6f);
                    dio.shake = Mathf.Max(dio.shake, 0.3f);
                    return 0.42f;
                }
                case EvKind.EnemyHeal:
                {
                    var f = FoeAt(e.idx);
                    if (e.idx < foeHp.Count) foeHp[e.idx] = e.b;
                    Float(Above(f, 0.55f), "+" + e.a + (e.s != null ? " " + e.s : ""), Pal.H("70E070"), 0.8f);
                    return 0.25f;
                }
                case EvKind.EnemyDie:
                {
                    var f = FoeAt(e.idx);
                    if (f != null) { f.Die(); Fx.Burst(Mid(f), "death"); }
                    if (e.idx < foeHp.Count) foeHp[e.idx] = 0;
                    bool last = true;
                    for (int i = 0; i < foeHp.Count; i++) if (foeHp[i] > 0) last = false;
                    if (!skipping) dio.Punch(last ? 0.9f : 0.4f, last ? (foes.Count > 0 && board.boss != null && heroCell == GameInfo.Exit ? 1.0f : 0.4f) : 0f);
                    sfx.PlayAt("die", f != null ? f.transform.position : hero.transform.position, 0.55f);
                    return 0.3f;
                }
                case EvKind.Summon:
                {
                    var a = dio.SpawnFoe(e.cell, e.a == 0 ? 2 : e.a, Art.Bone, new Vector3(Random.Range(-0.3f, 0.3f), 0.02f, Random.Range(-0.05f, 0.15f)));
                    a.Face(hero.transform.position - a.transform.position);
                    if (e.a != 10 && e.a != 12 && e.a != 0) a.baseScale *= 0.7f;   // an elite's smaller copy
                    foes.Insert(0, a);
                    int shp = Mathf.Max(1, e.b);
                    foeHp.Insert(0, shp); foeMax.Insert(0, shp); foeNames.Insert(0, e.s);
                    Float(Above(a), "Rise!", Pal.H("C0A0FF"), 1f);
                    Fx.Burst(a.transform.position + Vector3.up * 0.05f, "summon");
                    sfx.Play("magic");
                    return 0.5f;
                }
                case EvKind.FightWon:
                    inFight = false;
                    dio.EndFight();
                    return 0.25f;
                case EvKind.Revive:
                    hero.Hit(Pal.H("FFE070"));
                    Float(Above(hero, 0.75f), "SECOND CHANCE!", Pal.H("FFE070"), 1.4f, true);
                    Fx.Burst(Mid(hero), "level");
                    sfx.Play("level");
                    dio.shake = 0.6f;
                    return 1.0f;
                case EvKind.HeroDie:
                    hero.Die();
                    if (coop && !mine)
                    {
                        Float(Above(hero, 0.6f), (e.hero < cst.players.Count ? cst.players[e.hero].name : "A hero") + " falls!", Pal.H("FF6040"), 1.2f, true);
                        sfx.Play("hurt", 0.8f, 0.7f);
                        return 1.0f;
                    }
                    dio.Punch(1f, 1.2f);
                    sfx.Play("lose");
                    dio.shake = 1f;
                    return 2.0f;
                case EvKind.Hurt:
                {
                    float rx = skipping ? 0f : RoomAct(hero, "hurt");
                    if (rx <= 0f) hero.Hit(Pal.H("FF3030"));
                    else hero.HitFlash(Pal.H("FF3030"));
                    Float(Above(hero), "-" + e.a + "  " + e.s, Pal.H("FF6040"), 1f);
                    Fx.Burst(hero.transform.position + Vector3.up * 0.05f, "trap");
                    string trapId = board.At(heroCell);
                    sfx.PlayAt(trapId == "spike_hall" ? "spikes" : trapId != null && trapId.Contains("bridge") ? "bridge" : "trap", hero.transform.position);
                    dio.shake = Mathf.Max(dio.shake, 0.35f);
                    return 0.55f + rx;
                }
                case EvKind.Heal:
                {
                    float rx = skipping ? 0f : RoomAct(hero, "heal");
                    Float(Above(hero), "+" + e.a + " HP", Pal.H("6CF08A"), 1f);
                    Fx.Burst(Mid(hero), "heal");
                    sfx.Play("heal");
                    return 0.45f + rx;
                }
                case EvKind.Gold:
                {
                    float rx = !skipping && e.a > 0 && !inFight && mine ? RoomAct(hero, "gold") : 0f;
                    if (mine) shownGold += e.a;
                    Float(Above(hero, 0.6f), (e.a >= 0 ? "+" : "") + e.a + " gold" + (e.s != null ? "  " + e.s : ""), Pal.H("F2C14E"), 0.95f);
                    if (e.a > 0) { sfx.PlayAt("coin", hero.transform.position, 0.8f); Fx.Burst(Mid(hero) + Vector3.up * 0.15f, "coins"); }
                    return 0.35f + rx;
                }
                case EvKind.Gear:
                {
                    var col = e.item != null ? Items.RarityColor(e.item.R) : Color.white;
                    float rx = skipping || inFight ? 0f : RoomAct(hero, "gear");
                    Float(Above(hero, 0.7f), e.s + (e.b == 1 ? "" : " (pack full: +" + e.a + " shards)"), col, 1.1f, true);
                    if (e.item != null && e.item.r >= 3 && !skipping) Fx.Burst(Mid(hero) + Vector3.up * 0.2f, "magic");
                    if (!inFight) sfx.PlayAt("chest", hero.transform.position, 0.7f);
                    sfx.Play("gear");
                    return 0.8f + rx;
                }
                case EvKind.Xp:
                    Float(Above(hero, 0.55f), "+" + e.a + " XP", Pal.H("B48CFF"), 0.75f);
                    return 0.18f;
                case EvKind.LevelUp:
                    if (mine) shownLevel = e.a;
                    Float(Above(hero, 0.8f), "LEVEL " + e.a + "!", Pal.H("FFE070"), 1.5f, true);
                    Fx.Burst(Mid(hero), "level");
                    sfx.Play("level");
                    if (!inFight && !skipping) hero.Cheer();
                    return 0.8f;
                case EvKind.Buff:
                case EvKind.Text:
                {
                    float rx = !skipping && !inFight && e.kind == EvKind.Buff ? RoomAct(hero, "buff") : 0f;
                    Float(Above(hero, 0.62f), e.s, Pal.H("D8D0FF"), 1f);
                    if (e.s != null && (e.s.Contains("Mimic") || e.s.Contains("Nest"))) { sfx.Play("roar", 0.5f, 1.4f); dio.shake = 0.5f; }
                    else if (e.s != null && e.s.Contains("scroll")) { sfx.Play("magic"); if (!skipping) { hero.Act("Spellcast_Shoot", 0.7f); Fx.Burst(Mid(hero) + Vector3.forward * 0.2f, "magic"); } }
                    return 0.55f + rx;
                }
                case EvKind.Exit:
                    if (coop) { for (int k = 0; k < party.Count; k++) if (party[k] != null && !party[k].Dead) party[k].MoveTo(Diorama.Cell(GameInfo.Exit) + new Vector3(0, 0.02f, 0.32f) + Formation(k), 0.5f); }
                    else hero.MoveTo(Diorama.Cell(GameInfo.Exit) + new Vector3(0, 0.02f, 0.32f), 0.5f);
                    sfx.Play("door");
                    Fx.Burst(Diorama.Cell(GameInfo.Exit) + new Vector3(0, 0.3f, 0.35f), "magic");
                    return 0.9f;
            }
            return 0.1f;
        }

        /// <summary>The hero's personality shows before a fight: the Barbarian roars, the Cleric blesses, the Rogue readies.</summary>
        float HeroBeforeFight(Actor hero, bool boss)
        {
            if (hero == null || hero.rig == null) return 0f;
            switch (hero.rig.personality)
            {
                case "barbarian":
                    if (hero.Act("Cheer", 0.7f)) { sfx.Play("roar", 0.45f, 1.3f); dio.shake = Mathf.Max(dio.shake, 0.25f); return 0.45f; }
                    break;
                case "cleric":
                    if (hero.Act("Spellcast_Raise", 0.8f)) { Fx.Burst(Mid(hero) + Vector3.up * 0.1f, "heal"); sfx.Play("magic", 0.5f, 1.2f); return 0.45f; }
                    break;
                case "wizard":
                    if (hero.Act("Spellcast_Raise", 0.8f)) { Fx.Burst(Mid(hero) + Vector3.up * 0.1f, "magic"); sfx.Play("magic", 0.5f, 1f); return 0.45f; }
                    break;
                case "paladin":
                    if (hero.Act("Block", 0.6f) || hero.Act("Cheer", 0.6f)) { sfx.Play("block", 0.6f); return 0.35f; }
                    break;
                default:
                    if (boss && hero.Act("Dodge_Backward", 0.6f)) return 0.3f;
                    break;
            }
            return 0f;
        }

        /// <summary>What the hero does in the room they're standing in. Returns extra seconds to wait.</summary>
        float RoomAct(Actor hero, string what)
        {
            if (hero == null || hero.rig == null) return 0f;
            string id = board.At(heroCell);
            if (id == null) return 0f;
            var room = Diorama.Cell(heroCell);
            switch (what)
            {
                case "heal":
                    if (id == "campfire" && hero.Sequence(("Sit_Floor_Down", 0.7f), ("Sit_Floor_Idle", 0.9f), ("Sit_Floor_StandUp", 0.7f)))
                    { hero.Face(room - hero.transform.position); return 1.4f; }
                    if (id == "fountain" && hero.Sequence(("Interact", 0.7f), ("Use_Item", 0.8f)))
                    { hero.Face(room - hero.transform.position); Fx.Burst(room + Vector3.up * 0.3f, "magic"); return 0.9f; }
                    if (id == "shrine" && hero.Act("Spellcast_Raise", 1f)) return 0.6f;
                    return hero.Act("Use_Item", 0.7f) ? 0.3f : 0f;
                case "buff":
                    hero.Face(room + Vector3.forward * 0.15f - hero.transform.position);
                    if (id == "blacksmith" && hero.Sequence(("1H_Melee_Attack_Chop", 0.5f), ("1H_Melee_Attack_Chop", 0.5f)))
                    { Fx.Burst(room + new Vector3(0.1f, 0.18f, 0f), "hit"); sfx.Play("upgrade", 0.7f); return 0.9f; }
                    if (id == "shrine" && hero.Act("Spellcast_Raise", 1f)) { Fx.Burst(Mid(hero), "heal"); return 0.6f; }
                    if (id == "library" && hero.Act("Use_Item", 0.9f)) return 0.5f;
                    return hero.Act("Interact", 0.7f) ? 0.3f : 0f;
                case "gold":
                case "gear":
                    if (id == "coin_cache" || id == "vault" || id == "gem_vein" || id == "armory" || id == "relic_altar" || id == "mimic_hall" || id == "merchant" || id == "cursed_chest" || id == "gambler" || id == "wishing_well" || id == "lost_adventurer")
                    {
                        hero.Face(room + Vector3.forward * 0.2f - hero.transform.position);
                        if (id == "vault" || id == "armory" || id == "cursed_chest") dio.RoomAnim(heroCell, "chest", room);
                        if (hero.rig.personality == "rogue" && what == "gold" && hero.Sequence(("PickUp", 0.7f), ("Interact", 0.6f))) return 0.8f;
                        if (hero.Act(what == "gold" ? "PickUp" : "Interact", 0.8f)) return 0.45f;
                    }
                    return 0f;
                case "hurt":
                    switch (id)
                    {
                        case "spike_hall": dio.RoomAnim(heroCell, "spikes", hero.transform.position); return hero.Act("Dodge_Forward", 0.6f) ? 0.2f : 0f;
                        case "collapsing_bridge": dio.RoomAnim(heroCell, "bridge", hero.transform.position); return hero.Act("Jump_Full_Short", 0.8f) ? 0.35f : 0f;
                        case "pit": return hero.Act("Hit_B", 0.6f) ? 0.15f : 0f;
                        case "gas_vent": dio.RoomAnim(heroCell, "gas", hero.transform.position); return hero.Act("Hit_B", 0.6f) ? 0.15f : 0f;
                        case "vault":
                        case "relic_altar": return hero.Act("Block_Hit", 0.5f) ? 0.1f : 0f;
                    }
                    return 0f;
            }
            return 0f;
        }

        static Vector3 Mid(Actor a) => a == null ? Vector3.zero : a.transform.position + Vector3.up * 0.22f;

        bool Caster()
        {
            if (run == null || (run.hero != "wizard" && run.hero != "cleric")) return false;
            var w = run.Worn(EqSlot.Main);
            return w != null && !w.Empty && (w.B.slot == ItemSlot.Staff || w.B.slot == ItemSlot.Book || w.B.slot == ItemSlot.OneHand && w.B.icon == "rod");
        }

        /// <summary>What flies off a monster when it is struck: bone, slime, ichor or blood.</summary>
        static string Impact(Actor f)
        {
            switch (f.art)
            {
                case 2: case 8: case 9: case 10: case 27: return "bone";
                case 0: case 3: case 12: case 14: case 15: case 32: case 35: return "slime";
                case 7: case 13: case 17: case 24: return "ichor";
                case 16: case 36: case 11: case 31: return "trap";
            }
            return "blood";
        }

        float hitStopT;
        /// <summary>A tiny freeze on heavy blows so they land with weight.</summary>
        void HitStop(float seconds)
        {
            if (hitStopT > 0f) return;
            hitStopT = seconds;
            hitStopScale = Time.timeScale;
            Time.timeScale = hitStopScale * 0.05f;
        }

        void TickHitStop()
        {
            if (hitStopT <= 0f) return;
            hitStopT -= Time.unscaledDeltaTime;
            if (hitStopT <= 0f) Time.timeScale = hitStopScale;
        }
        float hitStopScale = 1f;

        void FinishWalk()
        {
            evs = null;
            skipping = false;
            inFight = false;
            if (coop && cst != null && cst.Duel)
            {
                // duel: the watcher goes back to their own hero and waits; the walker goes to camp (or has lost)
                if (duelMine != null)
                {
                    run = duelMine; duelMine = null;
                    if (cst.phase == 4) { DuelEnd(); return; }
                    scr = Scr.Build;
                    board = new Board();
                    dio.ClearBoard(); dio.SyncBoard(board);
                    run.hand.Clear();
                    Toast(cst.players[cst.walker].name + " survived your floor. They're at camp.");
                    if (cst.phase == 1) DuelState(cst, MyIdx);
                    return;
                }
                if (res.died || cst.phase == 4) { DuelEnd(); return; }
                Feats.Record(meta, run, res, killsBefore);
                CheckFeats(); meta.Save();
                EnterReward(true);
                return;
            }
            Feats.Record(meta, run, res, killsBefore);
            if (res.died) { EndRun(false); return; }
            if (coop) CoopAfterWalk();
            if (dio.hero != null) dio.hero.Cheer();
            if (res.victory) { EndRun(true); return; }
            if (run.mode == "normal") meta.bestFloor = Mathf.Max(meta.bestFloor, run.floor);
            CheckFeats();
            meta.Save();
            EnterReward(true);
        }

        void EnterReward(bool fresh)
        {
            if (fresh) { run.phase = "reward"; run.MakeRewards(meta); run.Save(); }
            if (run.offer.Count == 0 && run.pendingPerks == 0) { EnterCamp(true); return; }
            if (run.pendingPerks > 0 && run.perkOffer.Count == 0) run.MakePerkOffer();
            rewardStep = run.offer.Count > 0 ? 0 : 1;
            scr = Scr.Reward;
            if (!fresh) { ShowCampScene(); }
            if (fresh) sfx.Play("win", 0.5f);
        }

        void RewardPicked(string cardId)
        {
            if (cardId != null) { run.deck.Add(cardId); sfx.Play("card"); }
            run.offer.Clear();
            if (run.pendingPerks > 0) { rewardStep = 1; if (run.perkOffer.Count == 0) run.MakePerkOffer(); run.Save(); }
            else EnterCamp(true);
        }

        void PerkPicked(string id)
        {
            run.ApplyPerk(id);
            run.pendingPerks--;
            sfx.Play("level", 0.6f);
            if (run.pendingPerks > 0) { run.MakePerkOffer(); run.Save(); }
            else EnterCamp(true);
        }

        void EnterCamp(bool fresh)
        {
            if (fresh) { run.phase = "camp"; run.MakeShop(meta); run.offer.Clear(); run.perkOffer.Clear(); run.Save(); }
            scr = Scr.Camp;
            scroll = Vector2.zero;
            ShowCampScene();
        }

        void ShowCampScene()
        {
            var b = new Board();
            b.Place(new Vector2Int(1, 1), "campfire");
            board = b;
            dio.ClearBoard();
            dio.SyncBoard(board);
            dio.SpawnHero(run.H, Db.Cos(meta.HeroLook(run.hero)), run);
            dio.hero.Place(Diorama.Cell(new Vector2Int(1, 1)) + new Vector3(-0.22f, 0.02f, -0.18f));
            dio.hero.Face(new Vector3(0.6f, 0, 0.5f));
            dio.BuildPortrait(run.H, Db.Cos(meta.HeroLook(run.hero)), run);
        }

        void Descend()
        {
            int oldAct = run.Act;
            run.floor = run.mode == "daily" ? Daily.Next(run) : run.floor + 1;
            if (run.Act != oldAct)
            {
                int n = run.EnterAct(run.Act);
                Banner(GameInfo.Acts[run.Act - 1].ToUpperInvariant(), (run.Cycle > 0 ? "Abyss lap " + (run.Cycle + 1) : "Act " + (run.Act == 2 ? "II" : run.Act == 3 ? "III" : "I")) + "  ·  the monsters change");
                Toast(GameInfo.Acts[run.Act - 1] + (n > 0 ? ": " + n + " monster rooms in your deck changed" : ""));
            }
            string curse = run.CurseForFloor();
            if (curse != null)
            {
                run.deck.Add(curse);
                Toast("A curse joins your deck: " + Db.Cards[curse].name);
            }
            run.hand.Clear();
            BeginFloor(true);
        }

        void EndRun(bool won)
        {
            if (run != null && run.mode == "daily") PostDaily(run, won);
            // the game is over for everyone: leave quietly (a "closed" message would cut short a slower phone's walk)
            if (coop) LeaveCoop(cst == null || cst.phase != 4);
            bool wasCoop = run != null && run.mode == "coop";
            endWon = won;
            endMode = run.mode;
            endFloor = run.ShownFloor;
            endKiller = res != null ? res.killer : null;
            endSouls = run.souls;
            meta.souls += run.souls;
            meta.totalSouls += run.souls;
            if (run.mode == "normal")
            {
                if (won) { meta.wins++; meta.ascWon = Mathf.Max(meta.ascWon, run.asc); if (!meta.winsAs.Contains(run.hero)) meta.winsAs.Add(run.hero); }
                meta.bestFloor = Mathf.Max(meta.bestFloor, won ? GameInfo.Floors : run.floor);
            }
            else if (run.mode == "endless")
            {
                meta.endlessBest.Add(run.floor);
                meta.endlessBest.Sort((a, b) => b.CompareTo(a));
                if (meta.endlessBest.Count > 5) meta.endlessBest.RemoveRange(5, meta.endlessBest.Count - 5);
            }
            else if (run.mode == "daily" && Feats.DailyEntry(meta, run.daily) == null)
            {
                meta.dailyLog.Add(run.daily + " " + run.hero + " " + run.ShownFloor + " " + run.souls + (won ? " won" : ""));
                if (meta.dailyLog.Count > 60) meta.dailyLog.RemoveAt(0);
            }
            endFeats = Feats.Check(meta, run);
            meta.Save();
            if (!wasCoop) RunState.Clear();
            scr = Scr.End;
            sfx.Play(won ? "win" : "lose");
        }

        /// <summary>Applies a new tile style: re-renders the card pictures and rebuilds the visible dungeon.</summary>
        /// <summary>Mid and high-end phones get the full look; small ones start on Low (changeable in the menu).</summary>
        static bool AutoHigh() => SystemInfo.systemMemorySize >= 3500 && SystemInfo.processorCount >= 6;

        public void SetGraphics(bool high)
        {
            meta.gfx = high ? 2 : 1;
            meta.Save();
            if (Fx.High == high) return;
            Fx.High = high;
            dio.ApplyQuality();
            dio.RebuildEnvironment();
            dio.ClearBoard();
            dio.SyncBoard(board);
            if (scr == Scr.Title || scr == Scr.Unlocks || scr == Scr.Heroes) dio.SetCombos(board.Combos());
        }

        void ApplyTiles()
        {
            if (!Art.SetTileStyle(meta.tiles)) return;
            dio.RebuildArt();
            dio.ClearBoard();
            dio.SyncBoard(board);
            if (scr == Scr.Title || scr == Scr.Unlocks || scr == Scr.Heroes) dio.SetCombos(board.Combos());
        }

        void RefreshTitleHero()
        {
            if (run != null) return;
            dio.SpawnHero(Db.Heroes[0], Db.Cos(meta.HeroLook(Db.Heroes[0].id)));
            dio.hero.Place(Diorama.Cell(new Vector2Int(1, 1)) + new Vector3(0.1f, 0.02f, -0.1f));
            dio.hero.Face(Vector3.forward);
        }

        void AbandonRun()
        {
            bool wasCoop = coop || (run != null && run.mode == "coop");
            if (coop) LeaveCoop();
            if (run != null)
            {
                endWon = false;
                endFloor = run.ShownFloor;
                endKiller = "Abandoned";
                endSouls = run.souls;
                meta.souls += run.souls;
                meta.totalSouls += run.souls;
                meta.Save();
            }
            if (!wasCoop) RunState.Clear();
            run = null;
            confirmQuit = false;
            ShowTitle();
        }

        // ---------------------------------------------------------------- camp actions
        int killsBefore;
        string endMode = "normal";
        List<FeatDef> endFeats = new List<FeatDef>();

        void CheckFeats()
        {
            foreach (var f in Feats.Check(meta, run)) { Toast("Feat: " + f.name + "  +" + f.souls + " souls"); sfx.Play("level", 0.7f); }
        }

        void Rest()
        {
            if (run.gold < run.HealPrice || run.hp >= run.MaxHp || Daily.Has(run, "norest")) return;
            run.gold -= run.HealPrice;
            run.hp = Mathf.Min(run.MaxHp, run.hp + Mathf.CeilToInt(run.MaxHp * 0.25f));
            sfx.Play("heal");
            run.Save();
        }

        /// <summary>Rebuilds the hero model after gear changes, keeping where it stands.</summary>
        void RefreshHeroLook()
        {
            if (run == null || dio.hero == null) return;
            var pos = dio.hero.transform.localPosition;
            var rot = dio.hero.transform.localRotation;
            dio.SpawnHero(run.H, Db.Cos(meta.HeroLook(run.hero)), run);
            dio.BuildPortrait(run.H, Db.Cos(meta.HeroLook(run.hero)), run);
            dio.hero.Place(pos);
            dio.hero.transform.localRotation = rot;
            dio.hero.Face(rot * Vector3.forward);
        }

        void BuyGear(int i)
        {
            var it = run.shopItems[i];
            if (it.Empty) return;
            if (run.gold < run.GearPrice(it)) { Toast("Not enough gold"); return; }
            if (run.bag.Count >= run.PackSize) { Toast("Your backpack is full"); return; }
            run.gold -= run.GearPrice(it);
            run.bag.Add(it);
            run.shopItems[i] = new Item();
            sfx.Play("coin");
            run.Save();
        }

        void BuyCard(int i)
        {
            var c = Db.Cards[run.shopCards[i]];
            int price = run.CardPrice(c);
            if (run.gold < price) { Toast("Not enough gold"); return; }
            run.gold -= price;
            run.deck.Add(c.id);
            run.shopCards.RemoveAt(i);
            sfx.Play("card");
            run.Save();
        }

        void RemoveCard(int deckIdx)
        {
            if (run.removedCard || run.gold < run.RemovePrice || run.deck.Count <= 8) return;
            run.gold -= run.RemovePrice;
            run.deck.RemoveAt(deckIdx);
            run.removedCard = true;
            deckView = deckRemove = false;
            sfx.Play("undo");
            run.Save();
        }

        // ---------------------------------------------------------------- feedback
        void Float(Vector3 world, string text, Color c, float size = 1f, bool big = false)
        {
            if (string.IsNullOrEmpty(text)) return;
            // stack floaters that start at the same place
            foreach (var f in floaters) if (f.t < 0.25f && (f.world - world).sqrMagnitude < 0.01f) world += Vector3.up * 0.12f;
            floaters.Add(new Floater { world = world, text = text, col = c, size = size, big = big, life = big ? 1.8f : 1.2f });
        }

        void Toast(string s) { toast = s; toastT = 2.6f; }
        void Banner(string a, string b) { banner = a; bannerSub = b; bannerT = 2.2f; }

        Color flashCol; float flashT;
        /// <summary>A brief full-screen colour flash (crits, boss phases).</summary>
        public void Flash(Color c) { flashCol = c; flashT = 1f; }
    }
}
