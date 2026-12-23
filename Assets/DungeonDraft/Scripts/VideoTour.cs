using System.Collections;
using System.IO;
using UnityEngine;

namespace DungeonDraft
{
    /// <summary>
    /// Video mode for CI: started with "-ddvideo &lt;folder&gt;", the game plays a staged run (title, heroes, building a
    /// floor card by card, the hero's walk and fights, reward, camp, the Lich King) and saves every frame as a JPEG at a
    /// fixed 30 frames per game second (Time.captureFramerate, so slow software rendering doesn't change the timing).
    /// It also writes sfx.txt (every sound and music change with its frame) and marks.txt (scene starts), used to put the
    /// real game sound back and to cut the trailer. Never active in normal play.
    /// </summary>
    public partial class Game
    {
        public static StreamWriter VideoSfxLog;
        public static int VideoFrame;
        string videoDir;
        StreamWriter videoMarks;
        bool videoRecording;

        bool VideoStart()
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-ddvideo") videoDir = args[i + 1];
            if (videoDir == null) return false;
            shotDir = videoDir;   // Place() and Fail() report through the screenshot tour's log
            Directory.CreateDirectory(Path.Combine(videoDir, "frames"));
            Application.logMessageReceived += (msg, stack, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                    shotLog.Add(type + ": " + msg + "\n" + stack);
            };
            Time.captureFramerate = 30;
            SetGraphics(true);
            VideoSfxLog = new StreamWriter(Path.Combine(videoDir, "sfx.txt")) { AutoFlush = true };
            videoMarks = new StreamWriter(Path.Combine(videoDir, "marks.txt")) { AutoFlush = true };
            StartCoroutine(VideoCapture());
            StartCoroutine(VideoTour());
            return true;
        }

        void Mark(string name) { videoMarks.WriteLine(VideoFrame + " " + name); Debug.Log("[DungeonDraft] video mark " + name + " at " + VideoFrame); }

        IEnumerator VideoCapture()
        {
            var tex = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            string dir = Path.Combine(videoDir, "frames");
            videoRecording = true;
            while (videoRecording)
            {
                yield return new WaitForEndOfFrame();
                if (tex.width != Screen.width || tex.height != Screen.height) tex.Reinitialize(Screen.width, Screen.height);
                tex.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
                tex.Apply(false);
                File.WriteAllBytes(Path.Combine(dir, "f" + VideoFrame.ToString("00000") + ".jpg"), tex.EncodeToJPG(90));
                VideoFrame++;
            }
            Destroy(tex);
        }

        static WaitForSeconds Wait(float s) => new WaitForSeconds(s);

        /// <summary>Lays cards one at a time, with the card picked in the hand first, so the build reads on video.</summary>
        IEnumerator BuildSlowly((string id, int x, int y)[] rooms)
        {
            foreach (var r in rooms)
            {
                sel = run.hand.IndexOf(r.id);
                yield return Wait(0.45f);
                sel = -1;
                Place(r.id, r.x, r.y);
                yield return Wait(0.55f);
            }
        }

        /// <summary>Lets the walk play, marking the first fight, until the floor ends or the time runs out.</summary>
        IEnumerator WatchWalk(float maxSeconds, string tag)
        {
            float t = 0f;
            bool fought = false, boss = false;
            while (scr == Scr.Walk && t < maxSeconds)
            {
                if (inFight && !fought) { fought = true; Mark(tag + "_fight"); }
                if (inFight && heroCell == GameInfo.Exit && !boss) { boss = true; Mark(tag + "_exit_fight"); }
                t += Time.deltaTime;
                yield return null;
            }
            Mark(tag + "_end");
        }

        IEnumerator VideoTour()
        {
            meta = new Meta { seenHelp = true, souls = 120, runs = 4, bestFloor = 7, tutorialDone = true };
            foreach (var u in Db.Unlocks) meta.unlocks.Add(u.id);
            help = false; helpPage = 0;   // a fresh CI machine has no save, so Start() opened "How to play"
            yield return null;

            Mark("title");
            ShowTitle();
            yield return Wait(2.5f);

            Mark("heroes");
            scr = Scr.Heroes;
            yield return Wait(2.0f);

            // a floor built card by card, with combos, then the hero's walk
            run = RunState.New(Db.Heroes[0], meta, 2024);
            run.floor = 3;
            run.gold = 34;
            run.baseMaxHp = 60; run.hp = 60; run.baseAtk = 8; run.baseDef = 3; run.level = 4;   // strong enough to clear the floor on camera
            BeginFloor(true);
            run.hand.Clear();
            run.hand.AddRange(new[] { "goblin_den", "goblin_den", "vault", "library", "skeleton_crypt", "spike_hall", "campfire", "gem_vein", "orc_barracks" });
            Mark("build");
            yield return Wait(1.2f);
            yield return BuildSlowly(new[] { ("campfire", 1, 1), ("goblin_den", 1, 2), ("goblin_den", 0, 2), ("skeleton_crypt", 1, 3),
                                             ("library", 0, 3), ("spike_hall", 2, 2), ("vault", 2, 3) });
            yield return Wait(1.0f);
            Mark("go");
            Go();
            yield return WatchWalk(50f, "walk");

            // reward and camp
            if (scr == Scr.Reward)
            {
                Mark("reward");
                yield return Wait(2.2f);
                if (rewardStep == 0 && run.offer.Count > 0) RewardPicked(run.offer[0]);
                yield return Wait(0.8f);
                while (scr == Scr.Reward && run.perkOffer.Count > 0) { PerkPicked(run.perkOffer[0]); yield return Wait(0.8f); }
            }
            if (scr == Scr.Camp)
            {
                run.Fix();
                Wear(EqSlot.Head, Mk("light_head_5", Rarity.Magic, 4)); Wear(EqSlot.Chest, Mk("light_chest_4", Rarity.Rare, 4));
                Wear(EqSlot.Boots, Mk("light_boots_7", Rarity.Epic, 5)); Wear(EqSlot.Ring1, Mk("silver_ruby_ring", Rarity.Rare, 5));
                run.bag.Clear();
                run.bag.AddRange(new[] { Mk("vampire_fang", Rarity.Legendary, 5), Mk("toadstone_ring", Rarity.Rare, 4), Mk("saint_head", Rarity.Set, 5) });
                run.gold = 85;
                RefreshHeroLook();
                Mark("camp");
                yield return Wait(2.2f);
                gearPopPack = 0;
                yield return Wait(1.6f);
                gearPopPack = -1;
                yield return Wait(0.6f);
            }

            // the Lich King at the exit of floor 10
            run = RunState.New(Db.Heroes[1], meta, 31);
            run.floor = 10;
            run.baseMaxHp = 90; run.hp = 84; run.baseAtk = 9; run.baseDef = 3; run.level = 7; run.gold = 140;
            Wear(EqSlot.Main, Mk("holy_codex", Rarity.Rare, 8)); Wear(EqSlot.Head, Mk("warden_crown", Rarity.Legendary, 8)); Wear(EqSlot.Ring1, Mk("bloodstone", Rarity.Magic, 8));
            Wear(EqSlot.Chest, Mk("saint_chest", Rarity.Set, 8)); Wear(EqSlot.Off, Mk("icon_8", Rarity.Epic, 8));
            BeginFloor(true);
            run.hand.Clear();
            run.hand.AddRange(new[] { "campfire", "shrine", "wraith_gate", "fountain" });
            Mark("boss_build");
            yield return Wait(1.2f);
            yield return BuildSlowly(new[] { ("shrine", 1, 1), ("wraith_gate", 1, 2), ("campfire", 1, 3), ("fountain", 0, 3) });
            yield return Wait(0.8f);
            Mark("boss_go");
            Go();
            yield return WatchWalk(70f, "boss");
            yield return Wait(2.0f);
            Mark("done");

            videoRecording = false;
            yield return null;
            VideoSfxLog.Close(); VideoSfxLog = null;
            videoMarks.Close();
            WriteReport();
            RunState.Clear();
            Application.Quit();
        }
    }
}
