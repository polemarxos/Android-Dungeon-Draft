using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DungeonDraft
{
    /// <summary>
    /// Test mode for CI: started with "-ddshots &lt;folder&gt;", the game plays itself through every screen and saves
    /// screenshots, then quits. Used to check layout and graphics without a phone. Never active in normal play.
    /// </summary>
    public partial class Game
    {
        string shotDir;
        int shotN;
        readonly List<string> shotLog = new List<string>();

        void Start()
        {
            if (VideoStart()) return;   // "-ddvideo <folder>": the trailer recording (VideoTour.cs)
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-ddshots") shotDir = args[i + 1];
            if (shotDir != null)
            {
                Directory.CreateDirectory(shotDir);
                Application.logMessageReceived += (msg, stack, type) =>
                {
                    if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                        shotLog.Add(type + ": " + msg + "\n" + stack);
                };
                SetGraphics(true);   // the tour (and the store pictures) show the High look
                StartCoroutine(ShotTour());
            }
        }

        static Item Mk(string id, Rarity r, int lv) => Items.Make(Items.Base(id), r, lv, new System.Random(id.Length * 31 + lv));

        /// <summary>Puts an item straight into a slot (for staged screenshots; skips class checks for the hero the scene sets).</summary>
        void Wear(EqSlot s, Item it)
        {
            run.Fix();
            if (it.B == null || !Items.CanUse(it.B, run.hero)) return;
            if (System.Array.IndexOf(Items.SlotsFor(it.B, run.hero), s) < 0) s = Items.SlotsFor(it.B, run.hero)[0];
            run.eq[(int)s] = it;
            if (Items.TwoHanded(it.B)) run.eq[(int)EqSlot.Off] = new Item();
        }

        /// <summary>Dresses the hero in random gear for every slot (for the class showcase shots).</summary>
        void GearUp(System.Random rng, int lv, bool dual = false)
        {
            run.Fix();
            foreach (EqSlot slot in System.Enum.GetValues(typeof(EqSlot)))
            {
                var pool = new List<ItemBase>();
                foreach (var b in Items.List)
                {
                    if (!Items.CanUse(b, run.hero) || System.Array.IndexOf(Items.SlotsFor(b, run.hero), slot) < 0) continue;
                    if (slot == EqSlot.Main && run.hero == "barbarian" && Items.TwoHanded(b) == dual) continue;
                    if (slot == EqSlot.Main && run.hero == "wizard" && !Items.TwoHanded(b) && rng.Next(2) == 0) continue;
                    pool.Add(b);
                }
                if (pool.Count == 0) continue;
                if (slot == EqSlot.Off && run.Worn(EqSlot.Main) != null && Items.TwoHanded(run.Worn(EqSlot.Main).B)) continue;
                var pick = pool[rng.Next(pool.Count)];
                run.eq[(int)slot] = Items.Make(pick, (Rarity)rng.Next(1, 5), lv, rng);
            }
            run.ClampHp();
        }

        IEnumerator ClassShots()
        {
            var rng = new System.Random(5);
            foreach (var h in Db.Heroes)
            {
                foreach (bool dual in h.id == "barbarian" ? new[] { false, true } : new[] { false })
                {
                    run = RunState.New(h, meta, 40 + h.id.Length);
                    run.floor = 6;
                    GearUp(rng, 8, dual);
                    run.hp = run.MaxHp;
                    run.MakeShop(meta);
                    for (int i = 0; i < 3; i++) run.bag.Add(Items.Roll(run, meta, rng, 1, 4));
                    EnterCamp(true);
                    RefreshHeroLook();
                    yield return Shot("class_" + h.id + (dual ? "_dual" : ""), 1.2f);
                    gearPopSlot = (int)EqSlot.Main;
                    yield return Shot("class_" + h.id + (dual ? "_dual" : "") + "_card", 0.6f);
                    gearPopSlot = -1;
                }
            }
        }


        IEnumerator Shot(string name, float wait = 0.6f)
        {
            yield return new WaitForSeconds(wait);
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(shotDir, (++shotN).ToString("00") + "_" + name + ".png");
            var tex = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Destroy(tex);
            Debug.Log("[DungeonDraft] shot " + path);
        }

        /// <summary>Places the hand: a straight path up the middle first, then the rest beside it.</summary>
        void AutoBuild()
        {
            var path = new[] { new Vector2Int(1, 1), new Vector2Int(1, 2), new Vector2Int(1, 3), new Vector2Int(0, 2), new Vector2Int(2, 2), new Vector2Int(0, 1), new Vector2Int(2, 3), new Vector2Int(0, 3), new Vector2Int(2, 1) };
            int guard = 0;
            while (run.hand.Count > 0 && guard++ < 20)
            {
                bool placed = false;
                foreach (var p in path)
                    if (board.CanPlace(p)) { PlaceCard(0, p); placed = true; break; }
                if (!placed) break;
            }
        }

        IEnumerator WaitWalk(float maxSeconds, string shotPrefix, float every)
        {
            float t = 0f, next = every;
            int k = 0;
            while (scr == Scr.Walk && t < maxSeconds)
            {
                t += Time.deltaTime;
                if (shotPrefix != null && t >= next && k < 4) { next += every; k++; yield return Shot(shotPrefix + k, 0f); }
                yield return null;
            }
        }

        IEnumerator ShotTour()
        {
            meta = new Meta { seenHelp = true, souls = 37, runs = 3, bestFloor = 6 };
            meta.unlocks.Add("card:gem_vein");
            meta.unlocks.Add("card:wraith_gate");
            yield return Shot("title", 1.5f);
            help = true; helpPage = 0;
            yield return Shot("help");
            help = false;
            // a newer version is out: the update window, and the title with online play locked
            update = new Feed { versionCode = 999, versionName = "0.9.1", apk = "https://example.invalid/DungeonDraft.apk" };
            updateNotes = new[] { "New: example of a change in the next version.", "Fixed: example of a fix." };
            updateOpen = true;
            yield return Shot("update", 0.4f);
            updateOpen = false;
            yield return Shot("title_update_locked", 0.4f);
            update = null; updateNotes = null;
            // the menu on the title screen, and the cloud save (account) screens
            settings = true;
            yield return Shot("menu_title", 0.4f);
            cloudOpen = true;
            yield return Shot("cloud", 0.4f);
            cloudUi = "create"; cloudUser = "nikos"; cloudPass = cloudPass2 = "secret1";
            yield return Shot("cloud_create", 0.4f);
            cloudUi = "key"; cloudRecoveryShown = CloudCrypto.NewRecoveryKey();
            yield return Shot("cloud_key", 0.4f);
            cloudUi = ""; cloudRecoveryShown = null; cloudPass = cloudPass2 = "";
            PlayerPrefs.SetString("dd_acct_user", "nikos"); PlayerPrefs.SetString("dd_acct_key", System.Convert.ToBase64String(new byte[32]));
            PlayerPrefs.SetString("dd_cloud_at", (CoopNet.Now - 120).ToString());
            yield return Shot("cloud_signed_in", 0.4f);
            cloudFound = new CloudData { souls = 240, runs = 17, best = 30, name = "Nikos", t = CoopNet.Now - 7200, meta = "{}" };
            yield return Shot("cloud_restore", 0.4f);
            cloudFound = null; cloudOpen = false; settings = false;
            SetAccount(null, null);
            // account crypto on this runtime: create, sign in, wrong password, recovery
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var acct = CloudCrypto.Create("secret1", out var k1, out var rk);
                long tCreate = sw.ElapsedMilliseconds; sw.Restart();
                var k2 = CloudCrypto.SignIn(acct, "secret1");
                long tSign = sw.ElapsedMilliseconds;
                var bad = CloudCrypto.SignIn(acct, "secret2");
                var acct2 = CloudCrypto.Recover(acct, rk.ToLowerInvariant(), "newpass", out var k3);
                var k4 = acct2 != null ? CloudCrypto.SignIn(acct2, "newpass") : null;
                string sealedText = CloudCrypto.SealText(k1, "hello");
                bool ok = k2 != null && System.Convert.ToBase64String(k2) == System.Convert.ToBase64String(k1) && bad == null && k3 != null && k4 != null
                    && System.Convert.ToBase64String(k4) == System.Convert.ToBase64String(k1) && CloudCrypto.OpenText(k1, sealedText) == "hello" && CloudCrypto.OpenText(new byte[32], sealedText) == null;
                Debug.Log("[DungeonDraft] cloud crypto: create " + tCreate + " ms, sign in " + tSign + " ms, ok " + ok);
                if (!ok) Fail("cloud account crypto");
            }
            scr = Scr.Heroes;
            yield return Shot("heroes");
            scr = Scr.Unlocks;
            unlockTab = 0;
            yield return Shot("sanctum_upgrades");
            unlockTab = 1;
            yield return Shot("sanctum_unlocks");
            unlockTab = 2;
            yield return Shot("sanctum_style");
            unlockTab = 0;
            meta.ascWon = 4; meta.asc = 3;
            scr = Scr.Heroes;
            yield return Shot("heroes_ascension");
            meta.ascWon = -1; meta.asc = 0;

            // combo book (a few found) and the guided first floor
            meta.discovered.AddRange(new[] { "Nest", "Spikes", "Scroll" });
            scr = Scr.Book;
            listScroll = 0f;
            yield return Shot("combo_book");
            meta.tutorialDone = false;
            StartRun(Db.Heroes[0]);
            yield return Shot("guide_1", 1.5f);
            sel = 0;
            yield return Shot("guide_card_selected", 0.4f);
            PlaceCard(run.hand.IndexOf("goblin_den"), new Vector2Int(1, 1));
            yield return Shot("guide_2", 0.5f);
            PlaceCard(run.hand.IndexOf("goblin_den"), new Vector2Int(1, 2));
            PlaceCard(run.hand.IndexOf("spike_hall"), new Vector2Int(2, 2));
            PlaceCard(run.hand.IndexOf("campfire"), new Vector2Int(1, 3));
            if (run.tutStep != 4) Fail("guide did not advance to the last step (" + run.tutStep + ")");
            yield return Shot("guide_done", 0.5f);
            run.hand.Add("rat_nest");
            sel = run.hand.IndexOf("rat_nest");
            yield return Shot("hints_selected", 0.4f);
            run.hand.Remove("rat_nest");
            sel = -1;
            SkipTutorial();
            ShowTitle();

            // a run with a fixed seed
            RunState.Clear();
            run = RunState.New(Db.Heroes[0], meta, 4242);
            run.deck.Add("library");
            run.deck.Add("armory");
            BeginFloor(true);
            yield return Shot("floor1_empty", 1.2f);
            sel = 0;
            yield return Shot("floor1_selected");
            sel = -1;
            AutoBuild();
            yield return Shot("floor1_built", 0.8f);
            Go();
            yield return WaitWalk(40f, "floor1_walk", 2.2f);
            yield return Shot("reward", 1.0f);
            if (scr == Scr.Reward && rewardStep == 0 && run.offer.Count > 0) RewardPicked(run.offer[0]);
            if (scr == Scr.Reward) { yield return Shot("perk"); if (run.perkOffer.Count > 0) PerkPicked(run.perkOffer[0]); }
            run.gold += 80;
            run.bag.Add(Mk("light_chest_4", Rarity.Rare, 3));
            run.bag.Add(Mk("bloodstone", Rarity.Magic, 3));
            run.bag.Add(Mk("light_head_8", Rarity.Epic, 4));
            yield return Shot("camp", 1.0f);
            gearPopPack = 0;
            yield return Shot("camp_gear");
            gearPopPack = -1;
            // the Blacksmith: shards buy upgrades, and every stat on the item grows
            var wornW = run.Worn(EqSlot.Main);
            if (wornW != null)
            {
                run.shards = 9;
                var before = Items.StatsOf(wornW);
                gearPopSlot = (int)EqSlot.Main;
                yield return Shot("camp_upgrade", 0.5f);
                int sh = run.shards;
                if (!run.Upgrade(wornW)) Fail("upgrade with " + sh + " shards failed");
                else
                {
                    if (run.shards != sh - 2) Fail("first upgrade should cost 2 shards, cost " + (sh - run.shards));
                    var after = Items.StatsOf(wornW);
                    foreach (var k in Stats.Keys)
                        if (before.Get(k) > 0 && k != "spd" && after.Get(k) <= before.Get(k)) Fail("upgrade didn't raise " + k);
                }
                yield return Shot("camp_upgraded", 0.5f);
                gearPopSlot = -1;
            }
            shopPop = 0;
            yield return Shot("camp_shop");
            shopPop = -1;
            deckView = true;
            yield return Shot("deck");
            deckView = false;
            settings = true;
            yield return Shot("menu");
            settings = false;

            // boss floor
            run.floor = 4;
            run.baseMaxHp += 20; run.hp = run.MaxHp; run.baseAtk += 4; run.baseDef += 2;
            Descend();
            yield return Shot("floor5_boss_empty", 1.5f);
            AutoBuild();
            yield return Shot("floor5_built", 0.8f);
            Go();
            yield return WaitWalk(80f, "floor5_walk", 3.5f);
            yield return Shot("after_boss", 1.0f);

            // death screen
            if (run != null)
            {
                res = new FloorResult { killer = "Orc" };
                EndRun(false);
                yield return Shot("end", 1.0f);
            }

            yield return StoreShots();
            yield return ExtraShots();
            yield return ActShots();
            yield return CoopShots();
            yield return DuelShots();
            yield return ClassShots();
            yield return Soak(5);

            WriteReport();
            RunState.Clear();
            Application.Quit();
        }

        readonly List<string> soakLog = new List<string>();
        bool soakFast;

        /// <summary>Written after every soak run too, so results survive if the job runs out of time.</summary>
        void WriteReport()
        {
            var report = new List<string> { "screens: " + shotN, "errors: " + shotLog.Count };
            report.AddRange(soakLog);
            report.AddRange(shotLog);
            File.WriteAllLines(Path.Combine(shotDir, "log.txt"), report);
        }

        void Fail(string what) { shotLog.Add("CHECK FAILED: " + what); }

        /// <summary>Screens the first tour misses: every card picture, legendary gear, all heroes, combos, mimic, nest and the Lich King.</summary>
        IEnumerator ExtraShots()
        {
            meta = new Meta { seenHelp = true, souls = 200 };
            foreach (var u in Db.Unlocks) meta.unlocks.Add(u.id);
            ShowTitle();
            scr = Scr.Heroes;
            yield return Shot("heroes_unlocked");

            run = RunState.New(Db.Heroes[1], meta, 777);
            run.deck.Clear();
            foreach (var c in Db.CardList) run.deck.Add(c.id);
            EnterCamp(true);
            deckView = true;
            yield return Shot("gallery_all_cards");
            deckView = false;
            run.deck.Clear();
            run.deck.AddRange(Db.Hero("cleric").deck);
            run.hero = "cleric";
            run.Fix();
            Wear(EqSlot.Main, Mk("tome_of_dawn", Rarity.Legendary, 6)); Wear(EqSlot.Off, Mk("phoenix_feather", Rarity.Legendary, 6));
            Wear(EqSlot.Head, Mk("saint_head", Rarity.Set, 5)); Wear(EqSlot.Chest, Mk("saint_chest", Rarity.Set, 5));
            Wear(EqSlot.Gloves, Mk("robe_gloves_5", Rarity.Rare, 5)); Wear(EqSlot.Boots, Mk("light_boots_5", Rarity.Magic, 4));
            Wear(EqSlot.Ring1, Mk("vampire_fang", Rarity.Legendary, 6)); Wear(EqSlot.Ring2, Mk("silver_ruby_ring", Rarity.Epic, 6));
            run.bag.Clear();
            run.bag.AddRange(new[] { Mk("holy_codex", Rarity.Rare, 5), Mk("toadstone_ring", Rarity.Magic, 4), Mk("greedy_ring", Rarity.Epic, 6), Mk("saint_boots", Rarity.Set, 5) });
            run.hp = run.MaxHp / 2; run.gold = 60; run.shards = 14;
            yield return Shot("camp_legendary");
            gearPopSlot = 2;
            yield return Shot("gear_legendary");
            gearPopSlot = -1;

            // combos, a mimic and a nest
            run.floor = 3;
            BeginFloor(true);
            run.hand.Clear();
            run.hand.AddRange(new[] { "goblin_den", "goblin_den", "skeleton_crypt", "library", "gas_vent", "mimic_hall", "gem_vein" });
            Place("goblin_den", 1, 1); Place("goblin_den", 1, 2); Place("skeleton_crypt", 1, 3); Place("library", 0, 3);
            Place("gas_vent", 2, 1); Place("mimic_hall", 0, 2); Place("gem_vein", 2, 2);
            yield return Shot("combos_built", 1.0f);
            if (board.Combos().Count < 4) Fail("expected at least 4 combos, got " + board.Combos().Count);
            Go();
            yield return WaitWalk(60f, "combos_walk", 1.6f);
            if (scr == Scr.Reward) { yield return Shot("combos_reward"); }

            // cosmetics: obsidian tiles, gilded frames, crimson rogue
            meta.tiles = "tiles_obsidian"; meta.frame = "frame_gilded"; meta.SetHeroLook("rogue", "rogue_crimson");
            run = RunState.New(Db.Heroes[0], meta, 4321);
            ApplyTiles();
            BeginFloor(true);
            AutoBuild();
            yield return Shot("style_obsidian_gilded", 1.5f);
            meta.tiles = "tiles_moss"; meta.frame = "frame_arcane";
            ApplyTiles();
            BeginFloor(true);
            yield return Shot("style_moss_arcane", 1.5f);
            meta.tiles = "tiles_crypt"; meta.frame = "frame_plain";
            ApplyTiles();

            // the Lich King
            run = RunState.New(Db.Heroes[2], meta, 99);
            run.floor = 10;
            run.baseMaxHp = 120; run.hp = 120; run.baseAtk = 14; run.baseDef = 5; run.level = 8;
            Wear(EqSlot.Main, Mk("greatsword_9", Rarity.Epic, 9)); Wear(EqSlot.Chest, Mk("light_chest_8", Rarity.Rare, 8)); Wear(EqSlot.Ring1, Mk("bloodstone", Rarity.Magic, 7));
            Wear(EqSlot.Head, Mk("light_head_9", Rarity.Rare, 8));
            BeginFloor(true);
            yield return Shot("lich_floor", 1.5f);
            AutoBuild();
            Go();
            yield return WaitWalk(120f, "lich_walk", 3f);
            yield return Shot("after_lich", 1.5f);
            // the Low graphics setting must still look right
            SetGraphics(false);
            yield return Shot("graphics_low", 1.5f);
            SetGraphics(true);
            yield return Shot("graphics_high_again", 1.5f);
        }

        /// <summary>The 30-floor content: modes, feats, act themes, new monsters, elites, events, boss intros and phases.</summary>
        IEnumerator ActShots()
        {
            // modes and feats
            meta = new Meta { seenHelp = true, souls = 300, wins = 1, maxFloor = 14 };
            foreach (var u in Db.Unlocks) meta.unlocks.Add(u.id);
            meta.feats.AddRange(new[] { "first_blood", "warden", "sewers" });
            meta.endlessBest.AddRange(new[] { 17, 12 });
            meta.dailyLog.AddRange(new[] { "20261214 rogue 9 31", "20261215 paladin 30 210 won" });
            ShowTitle();
            scr = Scr.Heroes; heroMode = "endless";
            yield return Shot("mode_endless");
            heroMode = "daily";
            yield return Shot("mode_daily");
            heroMode = "normal";
            scr = Scr.Unlocks; unlockTab = 3; listScroll = 0f;
            yield return Shot("sanctum_feats");
            unlockTab = 0;

            // a daily run: 5 floors, today's rules, deep start
            run = RunState.New(Daily.HeroFor(Feats.Today), meta, 0, "daily");
            if (run.ShownFloor != 1 || run.MaxFloor <= run.floor) Fail("daily: bad floors " + run.floor + "/" + run.MaxFloor);
            BeginFloor(true);
            AutoBuild();
            yield return Shot("daily_floor1", 1.0f);

            // combo badges on the hand
            run = RunState.New(Db.Hero("rogue"), meta, 77);
            run.floor = 2;
            BeginFloor(true);
            run.hand.Clear();
            run.hand.AddRange(new[] { "goblin_den", "goblin_den", "skeleton_crypt", "library", "campfire", "gem_vein" });
            Place("goblin_den", 1, 1);
            sel = -1;
            yield return Shot("hand_combos", 0.6f);
            roomInfo = new Vector2Int(1, 1);
            yield return Shot("room_info", 0.5f);
            roomInfo = null;
            zoomPinned = true;
            zoomCard = "goblin_den";
            yield return Shot("card_zoom", 0.4f);
            zoomCard = "library";
            yield return Shot("card_zoom2", 0.3f);
            zoomCard = null;
            zoomPinned = false;
            // route preview: a loved side room gets a reason tag, an unloved one says "skips", the ghost walks it
            run.hand.AddRange(new[] { "coin_cache", "rat_nest", "campfire" });
            Place("campfire", 1, 2); Place("coin_cache", 1, 3); Place("rat_nest", 0, 2);
            if (board.Skipped.Count == 0) Fail("route: the Rogue should skip the side Slime Nest");
            yield return Shot("route_ghost_a", 1.0f);
            yield return Shot("route_ghost_b", 1.2f);
            sel = run.hand.IndexOf("library");
            RefreshHints();
            yield return Shot("hand_combo_held", 0.6f);
            sel = -1;
            // drag a card over a placed room: it glows orange and says the old room goes back to the hand
            {
                int si = run.hand.IndexOf("library");
                var target = new Vector2Int(1, 2);
                if (si >= 0 && board.Placed(target))
                {
                    var gp = dio.WorldToGui(Diorama.Cell(target), out _);
                    sel = si; pressIdx = si; dragging = true; hoverCell = target; dragShotPos = gp;
                    dio.SetPulse(target, new Color(1f, 0.5f, 0.15f, 0.9f));
                    yield return Shot("drag_swap", 0.5f);
                    string old = board.At(target);
                    int handBefore = run.hand.Count;
                    sel = -1; pressIdx = -1; dragging = false; hoverCell = null; dragShotPos = null;
                    dio.SetPulse(null, Color.clear);
                    SwapCard(si, target);
                    if (board.At(target) != "library" || !run.hand.Contains(old) || run.hand.Count != handBefore) Fail("swap: board " + board.At(target) + ", old " + old + " in hand " + run.hand.Contains(old));
                    if (!board.ReachesExit()) Fail("swap broke the path");
                    yield return Shot("swapped", 0.6f);
                    // drag a placed room down into the hand: it goes back
                    Vector2Int? back = null;
                    for (int i = board.order.Count - 1; i >= 0; i--) if (board.CanRemove(board.order[i])) { back = board.order[i]; break; }
                    if (back != null)
                    {
                        roomPress = back; roomDragging = true;
                        dragShotPos = new Vector2(Screen.width * 0.5f, handZoneTop + 9f * U);
                        dio.SetPulse(back, new Color(0.45f, 0.75f, 1f, 0.9f));
                        yield return Shot("drag_back", 0.5f);
                        string id = board.At(back.Value);
                        int hc = run.hand.Count;
                        roomPress = null; roomDragging = false; dragShotPos = null;
                        dio.SetPulse(null, Color.clear);
                        TakeBackDrag(back.Value);
                        if (board.Placed(back.Value) || run.hand.Count != hc + 1 || !run.hand.Contains(id)) Fail("drag back: " + id);
                        yield return Shot("dragged_back", 0.6f);
                    }
                    else Fail("drag back: no removable room");
                }
                else Fail("drag_swap setup");
            }

            // event rooms on an Act I floor
            run = RunState.New(Db.Hero("rogue"), meta, 2024);
            run.floor = 4;
            run.baseMaxHp = 60; run.hp = 60; run.baseAtk = 8;
            BeginFloor(true);
            run.hand.Clear();
            run.hand.AddRange(new[] { "gambler", "wishing_well", "cursed_chest", "blood_altar", "lost_adventurer", "ambush" });
            Place("gambler", 1, 1); Place("wishing_well", 1, 2); Place("cursed_chest", 1, 3); Place("blood_altar", 0, 2); Place("lost_adventurer", 2, 2); Place("ambush", 0, 3);
            yield return Shot("events_built", 1.0f);
            Go();
            yield return WaitWalk(70f, "events_walk", 2f);

            // Act II and Act III, every room an elite
            Elites.Force = true;
            foreach (var (fl, hero, tag) in new[] { (13, "paladin", "act2"), (24, "wizard", "act3") })
            {
                run = RunState.New(Db.Hero(hero), meta, 500 + fl);
                run.floor = fl;
                run.EnterAct(run.Act);
                run.baseMaxHp = 40 + fl * 8; run.hp = run.baseMaxHp; run.baseAtk = 6 + fl; run.baseDef = 2 + fl / 4; run.level = fl;
                GearUp(new System.Random(fl), fl);
                run.ClampHp(); run.hp = run.MaxHp;
                BeginFloor(true);
                if (dio.Act != run.Act) Fail(tag + ": theme act " + dio.Act + " != " + run.Act);
                yield return Shot(tag + "_empty", 1.2f);
                AutoBuild();
                yield return Shot(tag + "_built", 0.8f);
                Go();
                yield return WaitWalk(90f, tag + "_walk", 2.2f);
            }
            Elites.Force = false;

            // act bosses: the Sewer Demon (floor 20) and the Elder Dragon (floor 30), with phases
            foreach (var (fl, hero, tag) in new[] { (20, "barbarian", "boss_demon"), (30, "paladin", "boss_dragon") })
            {
                run = RunState.New(Db.Hero(hero), meta, 900 + fl);
                run.floor = fl;
                run.EnterAct(run.Act);
                run.baseMaxHp = 60 + fl * 12; run.baseAtk = 8 + fl; run.baseDef = 3 + fl / 3; run.level = fl;
                GearUp(new System.Random(fl * 3), fl);
                run.ClampHp(); run.hp = run.MaxHp;
                BeginFloor(true);
                yield return Shot(tag + "_floor", 1.4f);
                AutoBuild();
                Go();
                float bt = 0f;
                while (scr == Scr.Walk && !(inFight && heroCell == GameInfo.Exit) && bt < 90f) { bt += Time.deltaTime; yield return null; }
                yield return Shot(tag + "_intro", 0.9f);
                yield return WaitWalk(150f, tag + "_fight", 2.5f);
                if (scr == Scr.End) yield return Shot(tag + "_end", 1.0f);
            }
        }

        /// <summary>Co-op without a network: this app hosts, two fake players join and play by simple rules.</summary>
        IEnumerator CoopShots()
        {
            meta = new Meta { seenHelp = true, souls = 300, tutorialDone = true };
            foreach (var u in Db.Unlocks) meta.unlocks.Add(u.id);
            ShowTitle();
            scr = Scr.Lobby;
            yield return Shot("coop_lobby", 0.8f);

            coopLoop = true;
            PlayerPrefs.SetString("dd_coop_hero", "paladin");
            coopCode = "SHOT"; coop = true; coopHosting = true;
            ResetCoop();
            coopHost = new CoopHost(coopCode, new CoopPlayer { pid = MyPid, name = "You", hero = "paladin" }, 777, meta);
            coopHost.send = m => loopDown.Enqueue(m);
            coopHost.NoDrops = true;
            var fakes = new List<(string pid, string name, string hero)> { ("FAKE1", "Maria", "wizard"), ("FAKE2", "Nikos", "rogue") };
            var fakeRuns = new Dictionary<string, RunState>();
            int fakeSentRun = 0, fakeSentCamp = 0;
            onLoopWalk = w =>
            {
                foreach (var f in fakes)
                {
                    int i = w.pids.IndexOf(f.pid);
                    if (i < 0 || string.IsNullOrEmpty(w.runs[i])) continue;
                    var r = JsonUtility.FromJson<RunState>(w.runs[i]); r.Fix();
                    if (r.hp <= 0) r.hp = Mathf.Max(1, r.MaxHp * 3 / 10);
                    fakeRuns[f.pid] = r;
                }
            };
            foreach (var f in fakes) loopUp.Enqueue(new CoopUp { t = "join", pid = f.pid, name = f.name, hero = f.hero });
            scr = Scr.Room;
            yield return Shot("coop_room", 0.8f);
            if (cst == null || cst.players.Count != 3) Fail("coop: room has " + (cst == null ? 0 : cst.players.Count) + " players");
            SendUp(new CoopUp { t = "start" });
            yield return new WaitForSeconds(0.5f);
            if (scr != Scr.Build) Fail("coop: start did not open the build screen (" + scr + ")");
            yield return Shot("coop_build_start", 0.8f);

            var spots = new[] { new Vector2Int(1, 1), new Vector2Int(0, 1), new Vector2Int(0, 2), new Vector2Int(0, 3), new Vector2Int(1, 3), new Vector2Int(2, 1), new Vector2Int(2, 2), new Vector2Int(2, 3), new Vector2Int(1, 2) };
            int floorsDone = 0, shotsMid = 0;
            float guard = 0f;
            float fakeHb = 0f;
            while (floorsDone < 2 && guard < 240f && coop)
            {
                guard += Time.unscaledDeltaTime;
                if (Time.unscaledTime - fakeHb > 4f) { fakeHb = Time.unscaledTime; foreach (var f in fakes) loopUp.Enqueue(new CoopUp { t = "hb", pid = f.pid }); }
                if (cst != null && cst.phase == 1 && scr == Scr.Build)
                {
                    var t = cst.players[cst.turn];
                    var b = cst.MakeBoard(null);
                    if (t.pid == MyPid && !t.done && coopPending == null && cst.floor == coopMyFloor)
                    {
                        if (run.hand.Count == 0 || (b.ReachesExit() && !CursesLeft() && b.Count >= 5)) CoopDone();
                        else
                        {
                            int ci = run.hand.FindIndex(c => Db.Cards[c].type == CardType.Curse);
                            if (ci < 0) ci = 0;
                            foreach (var p in spots) if (b.CanPlace(p)) { PlaceCard(ci, p); break; }
                        }
                        if (shotsMid++ == 1) yield return Shot("coop_build_myturn", 0.3f);
                    }
                    else if (t.pid != MyPid && !t.done)
                    {
                        var f = fakes.Find(x => x.pid == t.pid);
                        if (!fakeRuns.TryGetValue(f.pid, out var fr)) { fr = RunState.New(Db.Hero(f.hero), meta, cst.seed); fr.mode = "coop"; fakeRuns[f.pid] = fr; }
                        if (fr.floor != cst.floor || fr.hand.Count == 0 && fr.phase != "built" + cst.floor)
                        {
                            if (fr.floor != cst.floor) { int oa = fr.Act; fr.floor = cst.floor; if (fr.Act != oa) fr.EnterAct(fr.Act); }
                            fr.partySize = cst.Active; fr.DrawHand(meta); fr.phase = "built" + cst.floor;
                        }
                        bool placed = false;
                        if (fr.hand.Count > 0 && !(b.ReachesExit() && b.Count >= 6))
                            foreach (var p in spots) if (b.CanPlace(p)) { loopUp.Enqueue(new CoopUp { t = "place", pid = f.pid, card = fr.hand[0], x = p.x, y = p.y }); fr.hand.RemoveAt(0); placed = true; break; }
                        if (!placed) loopUp.Enqueue(new CoopUp { t = "done", pid = f.pid });
                        yield return new WaitForSeconds(0.35f);
                        if (shotsMid == 3) { shotsMid++; yield return Shot("coop_build_others", 0.2f); }
                    }
                }
                if (cst != null && cst.phase == 2 && fakeSentRun != cst.floor)
                {
                    fakeSentRun = cst.floor;
                    foreach (var f in fakes) if (fakeRuns.TryGetValue(f.pid, out var fr)) { fr.hand.Clear(); loopUp.Enqueue(new CoopUp { t = "run", pid = f.pid, floor = cst.floor, run = JsonUtility.ToJson(fr) }); }
                }
                if (scr == Scr.Walk)
                {
                    yield return WaitWalk(120f, "coop_walk" + floorsDone + "_", 2.5f);
                    foreach (var f in fakes) loopUp.Enqueue(new CoopUp { t = "hb", pid = f.pid });
                    if (cst != null && cst.players.Exists(p => p.gone)) Fail("coop: a player was dropped during the walk");
                    if (scr == Scr.Reward) { yield return Shot("coop_reward", 0.5f); if (run.offer.Count > 0) RewardPicked(run.offer[0]); while (scr == Scr.Reward && run.pendingPerks > 0 && run.perkOffer.Count > 0) PerkPicked(run.perkOffer[0]); }
                    if (scr == Scr.Reward) EnterCamp(true);
                    if (scr == Scr.Camp)
                    {
                        CoopCampDone();
                        yield return Shot("coop_camp_waiting", 0.4f);
                        if (fakeSentCamp != cst.floor) { fakeSentCamp = cst.floor; foreach (var f in fakes) loopUp.Enqueue(new CoopUp { t = "camp", pid = f.pid, floor = cst.floor }); }
                        yield return new WaitForSeconds(0.6f);
                        if (scr != Scr.Build) Fail("coop: next floor didn't start (" + scr + ", phase " + cst.phase + ")");
                        else yield return Shot("coop_floor" + (cst.floor), 0.8f);
                    }
                    floorsDone++;
                    shotsMid = 0;
                }
                yield return null;
            }
            if (floorsDone < 2) Fail("coop: only " + floorsDone + " floors played (phase " + (cst != null ? cst.phase : -1) + ", screen " + scr + ")");
            LeaveCoop(false);
            coopLoop = false;
            onLoopWalk = null;
            run = null;
            ShowTitle();
        }

        /// <summary>Duel without a network: this app against one fake rival, two half-rounds (I build, then I walk).</summary>
        IEnumerator DuelShots()
        {
            meta = new Meta { seenHelp = true, souls = 300, tutorialDone = true };
            foreach (var u in Db.Unlocks) meta.unlocks.Add(u.id);
            ShowTitle();
            coopLoop = true;
            PlayerPrefs.SetString("dd_coop_hero", "barbarian");
            coopCode = "DUEL"; coop = true; coopHosting = true;
            ResetCoop();
            run = null;
            coopHost = new CoopHost(coopCode, new CoopPlayer { pid = MyPid, name = "You", hero = "barbarian" }, 4321, meta);
            coopHost.st.mode = "duel";
            coopHost.NoDrops = true;
            coopHost.send = m => loopDown.Enqueue(m);
            const string fpid = "RIVAL";
            RunState rival = null;
            int rivalHand = -1, rivalRun = -1, rivalCamp = -1;
            onLoopWalk = w => { int i = w.pids.IndexOf(fpid); if (i >= 0 && !string.IsNullOrEmpty(w.runs[i])) { rival = JsonUtility.FromJson<RunState>(w.runs[i]); rival.Fix(); } };
            loopUp.Enqueue(new CoopUp { t = "join", pid = fpid, name = "Maria", hero = "cleric" });
            scr = Scr.Room;
            yield return Shot("duel_room", 0.8f);
            SendUp(new CoopUp { t = "start" });
            var path = new[] { new Vector2Int(1, 1), new Vector2Int(0, 1), new Vector2Int(0, 2), new Vector2Int(0, 3), new Vector2Int(1, 3) };
            var side = new[] { new Vector2Int(2, 1), new Vector2Int(2, 2), new Vector2Int(2, 3), new Vector2Int(1, 2), new Vector2Int(0, 0), new Vector2Int(2, 0), new Vector2Int(0, 4), new Vector2Int(2, 4) };
            float guard = 0f; int halves = 0, buildShots = 0;
            while (guard < 200f && coop && halves < 2)
            {
                guard += Time.unscaledDeltaTime;
                if (cst != null && cst.Duel && cst.phase >= 1 && cst.phase <= 3)
                {
                    int me = MyIdx;
                    var fi = cst.Index(fpid);
                    // the rival's side
                    if (cst.phase == 1 && cst.walker == fi && !cst.handIn && rivalHand != cst.half)
                    {
                        rivalHand = cst.half;
                        if (rival == null) { rival = RunState.New(Db.Hero("cleric"), meta, cst.seed); rival.mode = "coop"; }
                        rival.floor = cst.floor; rival.DrawHand(meta);
                        loopUp.Enqueue(new CoopUp { t = "hand", pid = fpid, card = string.Join(",", rival.hand) });
                    }
                    if (cst.phase == 1 && cst.builder == fi && cst.handIn)
                    {
                        var b = cst.MakeBoard(null);
                        if (cst.duelHand.Count == 0 || cst.GridFull) loopUp.Enqueue(new CoopUp { t = b.ReachesExit() ? "done" : "undo", pid = fpid });
                        else
                        {
                            int need = 0; foreach (var p in path) if (!b.Placed(p)) need++;
                            var card = cst.duelHand.Find(c => Db.Cards[c].type == CardType.Monster) ?? cst.duelHand[0];
                            bool pf = Db.Cards[card].type == CardType.Monster || cst.duelHand.Count <= need;
                            foreach (var p in pf ? path : side) if (b.CanPlace(p)) { loopUp.Enqueue(new CoopUp { t = "place", pid = fpid, card = card, x = p.x, y = p.y }); break; }
                        }
                        yield return new WaitForSeconds(0.3f);
                        if (buildShots == 2) { buildShots++; yield return Shot("duel_rival_builds", 0.2f); }
                    }
                    if (cst.phase == 2 && cst.walker == fi && rivalRun != cst.half) { rivalRun = cst.half; rival.hand.Clear(); loopUp.Enqueue(new CoopUp { t = "run", pid = fpid, floor = cst.floor, run = JsonUtility.ToJson(rival) }); }
                    if (cst.phase == 3 && cst.walker == fi && rivalCamp != cst.half && scr != Scr.Walk) { rivalCamp = cst.half; loopUp.Enqueue(new CoopUp { t = "camp", pid = fpid, floor = cst.floor }); halves++; }
                    // my side: build the rival's floor
                    if (cst.phase == 1 && cst.builder == me && cst.handIn && scr == Scr.Build && coopPending == null)
                    {
                        var b = cst.MakeBoard(null);
                        if (buildShots == 0) { buildShots++; yield return Shot("duel_i_build", 0.5f); }
                        if ((cst.duelHand.Count == 0 || cst.GridFull) && b.ReachesExit()) { if (buildShots == 1) { buildShots++; yield return Shot("duel_i_built", 0.4f); } SendUp(new CoopUp { t = "done" }); }
                        else if (run.hand.Count > 0)
                        {
                            int need = 0; foreach (var p in path) if (!b.Placed(p)) need++;
                            int ci = run.hand.FindIndex(c => Db.Cards[c].type == CardType.Monster);
                            bool pf = ci >= 0 || run.hand.Count <= need;
                            if (ci < 0) ci = 0;
                            bool placed = false;
                            foreach (var p in pf ? path : side) if (b.CanPlace(p)) { PlaceCard(ci, p); placed = true; break; }
                            if (!placed) foreach (var p in path) if (b.CanPlace(p)) { PlaceCard(ci, p); break; }
                            coopPending = null;
                            yield return new WaitForSeconds(0.25f);
                        }
                    }
                }
                if (scr == Scr.Walk)
                {
                    bool mine = duelMine == null;
                    yield return WaitWalk(120f, mine ? "duel_mywalk_" : "duel_watch_", 3f);
                    if (scr == Scr.Reward) { if (run.offer.Count > 0) RewardPicked(run.offer[0]); while (scr == Scr.Reward && run.pendingPerks > 0 && run.perkOffer.Count > 0) PerkPicked(run.perkOffer[0]); }
                    if (scr == Scr.Reward) EnterCamp(true);
                    if (scr == Scr.Camp) { yield return Shot("duel_camp", 0.4f); CoopCampDone(); halves++; }
                    if (scr == Scr.End) { yield return Shot("duel_end", 0.8f); break; }
                }
                yield return null;
            }
            if (halves < 2 && scr != Scr.End) Fail("duel: only " + halves + " half-rounds played (screen " + scr + ", phase " + (cst != null ? cst.phase : -1) + ")");
            if (coop) LeaveCoop(false);
            coopLoop = false;
            onLoopWalk = null;
            run = null;
            duelMine = null;
            ShowTitle();
        }

        void Place(string id, int x, int y)
        {
            int i = run.hand.IndexOf(id);
            var p = new Vector2Int(x, y);
            if (i < 0 || !board.CanPlace(p)) { Fail("could not place " + id + " at " + p); return; }
            PlaceCard(i, p);
        }

        /// <summary>Plays whole runs on its own, fast, with random choices, checking the game's state after every step.</summary>
        IEnumerator Soak(int runs)
        {
            meta = new Meta { seenHelp = true, souls = 500, ascWon = 10 };
            foreach (var u in Db.Unlocks) meta.unlocks.Add(u.id);
            while (meta.sanctum.Count < Db.Sanctum.Count) meta.sanctum.Add(0);
            Time.timeScale = 4f;
            // nothing needs drawing while it plays: the cloud machine renders in software and would take far too long
            soakFast = true;
            dio.cam.enabled = false;
            var rnd = new System.Random(12345);
            int wins = 0, floors = 0;
            for (int k = 0; k < runs; k++)
            {
                RunState.Clear();
                // mix difficulty and upgrades: normal, Ascension 5, Ascension 10; every second run with all upgrades
                meta.asc = (k % 3) * 5;
                foreach (var sd in Db.Sanctum) meta.SetLevel(sd.id, k % 2 == 1 ? sd.maxLevel : 0);
                run = RunState.New(Db.Heroes[k % Db.Heroes.Count], meta, 1000 + k * 17);
                BeginFloor(true);
                int guardFloors = 0;
                while (scr != Scr.End && guardFloors++ < 32)
                {
                    // ---- build: random rooms, sometimes take one back, sometimes save, quit and continue ----
                    if (scr != Scr.Build) { Fail("expected build screen, got " + scr); break; }
                    int tries = 0;
                    while (run.hand.Count > 0 && tries++ < 40)
                    {
                        var spots = new List<Vector2Int>();
                        for (int x = 0; x < GameInfo.GridW; x++) for (int y = 0; y < GameInfo.GridH; y++) if (board.CanPlace(new Vector2Int(x, y))) spots.Add(new Vector2Int(x, y));
                        if (spots.Count == 0) break;
                        // place curses first, otherwise a random card; leave some cards out at random
                        int ci = run.hand.FindIndex(id => Db.Cards[id].type == CardType.Curse);
                        if (ci < 0) { if (board.ReachesExit() && rnd.NextDouble() < 0.3) break; ci = rnd.Next(run.hand.Count); }
                        PlaceCard(ci, spots[rnd.Next(spots.Count)]);
                        if (rnd.NextDouble() < 0.1 && board.Count > 0) Undo();
                    }
                    if (rnd.NextDouble() < 0.3)
                    {
                        int before = board.Count, handBefore = run.hand.Count;
                        run.Save();
                        ShowTitle();
                        ContinueRun();
                        if (board.Count != before || run.hand.Count != handBefore) Fail("save/continue mid-build changed the floor: rooms " + before + "->" + board.Count + ", hand " + handBefore + "->" + run.hand.Count);
                    }
                    if (!board.ReachesExit())
                    {
                        // the random layout missed the exit: take rooms back and build a straight path
                        int ug = 0;
                        while (board.Count > 0 && ug++ < 30) Undo();
                        if (board.Count > 0) Fail("undo could not clear the floor (" + board.Count + " rooms left)");
                        foreach (var p in new[] { new Vector2Int(1, 1), new Vector2Int(1, 2), new Vector2Int(1, 3) })
                            if (run.hand.Count > 0 && board.CanPlace(p)) PlaceCard(0, p);
                    }
                    while (CursesLeft())
                    {
                        int ci = run.hand.FindIndex(id => Db.Cards[id].type == CardType.Curse);
                        bool ok = false;
                        for (int x = 0; x < GameInfo.GridW && !ok; x++) for (int y = 0; y < GameInfo.GridH && !ok; y++) if (board.CanPlace(new Vector2Int(x, y))) { PlaceCard(ci, new Vector2Int(x, y)); ok = true; }
                        if (!ok) { Fail("no room left for a curse"); break; }
                    }
                    if (!CanGo) { Fail("can't go on floor " + run.floor + " (exit " + board.ReachesExit() + ", hand " + run.hand.Count + ")"); break; }
                    int hpCheck = run.hp;
                    Go();
                    if (evs == null || evs.Count == 0) { Fail("no events after Go"); break; }
                    var last = evs[evs.Count - 1].kind;
                    if (!res.died && last != EvKind.Exit) Fail("hero didn't reach the exit, last event " + last);
                    if (res.died && last != EvKind.HeroDie) Fail("died but last event " + last);
                    skipping = true;
                    float t = 0f;
                    while (scr == Scr.Walk && t < 90f) { t += Time.unscaledDeltaTime; yield return null; }
                    if (scr == Scr.Walk) { Fail("walk stuck on floor " + run.floor); break; }
                    floors++;
                    if (scr == Scr.End) { if (endWon) wins++; soakLog.Add("soak run " + (k + 1) + " " + run.H.name + " A" + run.asc + (k % 2 == 1 ? " +upgrades" : "") + ": " + (endWon ? "won" : "died on floor " + endFloor + " to " + endKiller) + ", " + endSouls + " souls"); break; }
                    Check("after floor " + run.floor);
                    Debug.Log("[DungeonDraft] soak run " + (k + 1) + " cleared floor " + run.floor);

                    // ---- reward ----
                    if (scr == Scr.Reward && rewardStep == 0 && run.rerolls > 0 && rnd.NextDouble() < 0.5) { int before = run.offer.Count; run.Reroll(meta); if (run.offer.Count != before) Fail("reroll changed the number of choices"); }
                    if (scr == Scr.Reward && rewardStep == 0) RewardPicked(rnd.NextDouble() < 0.2 || run.offer.Count == 0 ? null : run.offer[rnd.Next(run.offer.Count)]);
                    int pg = 0;
                    while (scr == Scr.Reward && pg++ < 10) { if (run.perkOffer.Count == 0) { Fail("reward screen with no perk offer"); break; } PerkPicked(run.perkOffer[rnd.Next(run.perkOffer.Count)]); }
                    if (scr != Scr.Camp) { Fail("expected camp, got " + scr); break; }

                    // ---- camp: random shopping, gear, removal; save and continue ----
                    while (run.hp < run.MaxHp * 0.8f && run.gold >= run.HealPrice) Rest();
                    for (int i = run.bag.Count - 1; i >= 0; i--)
                    {
                        if (rnd.NextDouble() < 0.6 && run.CanWear(run.bag[i])) run.Equip(i, run.BestSlot(run.bag[i])); else if (rnd.NextDouble() < 0.5) run.Salvage(i);
                    }
                    if (run.shopItems.Count > 0 && rnd.NextDouble() < 0.6) { int si = rnd.Next(run.shopItems.Count); if (!run.shopItems[si].Empty) BuyGear(si); }
                    var wornNow = run.Worn(EqSlot.Main);
                    if (wornNow != null && rnd.NextDouble() < 0.4) run.Upgrade(wornNow);
                    if (run.shopCards.Count > 0 && rnd.NextDouble() < 0.4) BuyCard(rnd.Next(run.shopCards.Count));
                    if (rnd.NextDouble() < 0.4 && !run.removedCard && run.gold >= run.RemovePrice && run.deck.Count > 8) RemoveCard(rnd.Next(run.deck.Count));
                    if (rnd.NextDouble() < 0.4 && run.Worn(EqSlot.Ring1) != null && run.bag.Count < run.PackSize) run.Unequip(EqSlot.Ring1);
                    Check("camp floor " + run.floor);
                    run.Save();
                    var back = RunState.Load();
                    if (back == null || JsonUtility.ToJson(back) != JsonUtility.ToJson(run)) Fail("save/load changed the run");
                    if (rnd.NextDouble() < 0.5) { ShowTitle(); ContinueRun(); if (scr != Scr.Camp) Fail("continue from camp went to " + scr); }
                    yield return null;
                    Descend();
                    yield return null;
                }
                WriteReport();
            }
            Time.timeScale = 1f;
            soakFast = false;
            dio.cam.enabled = true;
            soakLog.Insert(0, "soak: " + runs + " runs, " + floors + " floors played, " + wins + " wins");
        }

        void Check(string where)
        {
            if (run == null) return;
            if (run.hp < 0 || run.hp > run.MaxHp) Fail(where + ": hp " + run.hp + "/" + run.MaxHp);
            if (run.gold < 0) Fail(where + ": gold " + run.gold);
            if (run.bag.Count > run.PackSize) Fail(where + ": pack " + run.bag.Count);
            if (run.eq.Count != 9) Fail(where + ": eq slots " + run.eq.Count);
            if (run.shards < 0) Fail(where + ": shards " + run.shards);
            if (run.revives < 0 || run.rerolls < 0) Fail(where + ": revives " + run.revives + ", rerolls " + run.rerolls);
            if (run.deck.Count < 8) Fail(where + ": deck " + run.deck.Count);
            foreach (var id in run.deck) if (!Db.Cards.ContainsKey(id)) Fail(where + ": unknown card " + id);
            foreach (var it in run.bag) if (it.Empty) Fail(where + ": empty item in pack");
            for (int i = 0; i < 8; i++)
            {
                var it = run.eq[i];
                if (it.Empty) continue;
                if (System.Array.IndexOf(Items.SlotsFor(it.B, run.hero), (EqSlot)i) < 0) Fail(where + ": " + it.b + " in wrong slot " + (EqSlot)i);
                if (!Items.CanUse(it.B, run.hero)) Fail(where + ": " + run.hero + " can't use " + it.b);
                if (it.up < 0 || it.up > Items.MaxUpgrade) Fail(where + ": upgrade " + it.up);
            }
            if (run.xp < 0 || run.xp >= run.XpNeed) Fail(where + ": xp " + run.xp + "/" + run.XpNeed);
        }

        /// <summary>Clean shots for the Agora store page: no banners, toasts or popups. Saved as store_1..store_5.</summary>
        IEnumerator StoreShot(int n, float wait = 0.6f)
        {
            yield return new WaitForSeconds(wait);
            bannerT = 0f; toastT = 0f;
            yield return null;
            yield return new WaitForEndOfFrame();
            var tex = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(shotDir, "store_" + n + ".png"), tex.EncodeToPNG());
            Destroy(tex);
        }

        IEnumerator WaitForFight(float maxSeconds)
        {
            float t = 0f;
            while (scr == Scr.Walk && !inFight && t < maxSeconds) { t += Time.deltaTime; yield return null; }
        }

        IEnumerator StoreShots()
        {
            meta = new Meta { seenHelp = true, souls = 120, runs = 4, bestFloor = 7 };
            foreach (var u in Db.Unlocks) meta.unlocks.Add(u.id);

            // 1: a floor being built, with combos and the hero's route
            run = RunState.New(Db.Heroes[0], meta, 2024);
            run.floor = 3;
            run.gold = 34;
            BeginFloor(true);
            run.hand.Clear();
            run.hand.AddRange(new[] { "goblin_den", "goblin_den", "vault", "library", "skeleton_crypt", "spike_hall", "campfire", "gem_vein", "orc_barracks" });
            Place("campfire", 1, 1); Place("goblin_den", 1, 2); Place("goblin_den", 0, 2); Place("skeleton_crypt", 1, 3);
            Place("library", 0, 3); Place("spike_hall", 2, 2); Place("vault", 2, 3);
            sel = run.hand.IndexOf("orc_barracks");
            yield return StoreShot(1, 1.2f);
            sel = -1;

            // 2: a fight on that floor
            Go();
            yield return WaitForFight(40f);
            yield return StoreShot(2, 0.9f);
            float t = 0f;
            while (scr == Scr.Walk && t < 60f) { t += Time.deltaTime; yield return null; }

            // 3: the Lich King
            run = RunState.New(Db.Heroes[1], meta, 31);
            run.floor = 10;
            run.baseMaxHp = 90; run.hp = 78; run.baseAtk = 9; run.baseDef = 3; run.level = 7; run.gold = 140;
            Wear(EqSlot.Main, Mk("holy_codex", Rarity.Rare, 8)); Wear(EqSlot.Head, Mk("warden_crown", Rarity.Legendary, 8)); Wear(EqSlot.Ring1, Mk("bloodstone", Rarity.Magic, 8));
            Wear(EqSlot.Chest, Mk("saint_chest", Rarity.Set, 8)); Wear(EqSlot.Off, Mk("icon_8", Rarity.Epic, 8));
            BeginFloor(true);
            run.hand.Clear();
            run.hand.AddRange(new[] { "campfire", "shrine", "wraith_gate", "fountain" });
            Place("shrine", 1, 1); Place("wraith_gate", 1, 2); Place("campfire", 1, 3); Place("fountain", 0, 3);
            Go();
            // wait for the boss fight at the exit
            t = 0f;
            while (scr == Scr.Walk && !(inFight && heroCell == GameInfo.Exit) && t < 90f) { t += Time.deltaTime; yield return null; }
            yield return StoreShot(3, 1.6f);
            t = 0f;
            while (scr == Scr.Walk && t < 90f) { t += Time.deltaTime; yield return null; }

            // 4: card reward after a floor
            run = RunState.New(Db.Heroes[0], meta, 555);
            run.floor = 4;
            run.baseMaxHp = 40; run.hp = 40; run.baseAtk = 7; run.baseDef = 2; run.level = 3;
            BeginFloor(true);
            AutoBuild();
            Go();
            t = 0f;
            while (scr == Scr.Walk && t < 60f) { t += Time.deltaTime; yield return null; }
            if (scr == Scr.Reward) yield return StoreShot(4, 1.0f);

            // 5: camp with gear and the trader
            if (scr == Scr.Reward && rewardStep == 0 && run.offer.Count > 0) RewardPicked(run.offer[0]);
            while (scr == Scr.Reward && run.perkOffer.Count > 0) PerkPicked(run.perkOffer[0]);
            run.Fix();
            Wear(EqSlot.Head, Mk("light_head_5", Rarity.Magic, 4)); Wear(EqSlot.Chest, Mk("light_chest_4", Rarity.Rare, 4)); Wear(EqSlot.Boots, Mk("light_boots_7", Rarity.Epic, 5));
            Wear(EqSlot.Ring1, Mk("silver_ruby_ring", Rarity.Rare, 5)); Wear(EqSlot.Gloves, Mk("light_gloves_7", Rarity.Magic, 5));
            run.bag.Clear();
            run.bag.AddRange(new[] { Mk("vampire_fang", Rarity.Legendary, 5), Mk("toadstone_ring", Rarity.Rare, 4), Mk("saint_head", Rarity.Set, 5) });
            run.gold = 85; run.hp = Mathf.Max(1, run.MaxHp - 9);
            if (scr == Scr.Camp) yield return StoreShot(5, 1.0f);
        }
    }
}
