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
                StartCoroutine(ShotTour());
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
            scr = Scr.Heroes;
            yield return Shot("heroes");
            scr = Scr.Unlocks;
            yield return Shot("unlocks");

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
            run.pack.Add("chainmail");
            run.pack.Add("bloodstone");
            yield return Shot("camp", 1.0f);
            gearPopPack = 0;
            yield return Shot("camp_gear");
            gearPopPack = -1;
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

            var report = new List<string> { "screens: " + shotN, "errors: " + shotLog.Count };
            report.AddRange(shotLog);
            File.WriteAllLines(Path.Combine(shotDir, "log.txt"), report);
            RunState.Clear();
            Application.Quit();
        }
    }
}
