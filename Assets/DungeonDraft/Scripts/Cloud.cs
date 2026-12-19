using System;
using UnityEngine;

namespace DungeonDraft
{
    /// <summary>
    /// Cloud save (like Endless Highway Dodge): everything the game keeps — progress, the run in progress,
    /// name and settings — is posted retained to bg/dungeondraft/v1/save/&lt;CODE&gt; on the board-games server,
    /// a few seconds after a change and when the app goes to the background. Another phone restores it by
    /// typing the 10-character code. Only game data and the player name are in it.
    /// </summary>
    public partial class Game
    {
        [Serializable]
        class CloudData
        {
            public int v = 1;
            public long t;
            public string ver;
            public string meta, run;                 // dd_meta_v1, dd_run_v1 ("" = no run in progress)
            public string pid, name, coopHero, voice;
            public float music = -1f, sfx = -1f;
            public int souls, runs, best, wins;       // shown before a restore
        }

        const string CloudAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";   // no 0/O, 1/I
        static bool cloudDirty;
        /// <summary>Called whenever the progress or the run is saved.</summary>
        public static void CloudDirty() => cloudDirty = true;

        void CloudInit() { SaveHook.Changed = CloudDirty; }

        float cloudDirtyAt;
        string cloudLastBody;
        bool cloudOpen, cloudSaving;
        string cloudInput = "", cloudStatus;
        string cloudWant;          // code being looked up
        float cloudWantUntil;
        CloudData cloudFound;      // waiting for "Replace?"
        bool CloudOff => shotDir != null || coopLoop;

        static string CloudCode
        {
            get
            {
                string c = PlayerPrefs.GetString("dd_cloud_code", "");
                if (c.Length != 10)
                {
                    var rnd = new System.Random(Guid.NewGuid().GetHashCode());
                    var ch = new char[10];
                    for (int i = 0; i < 10; i++) ch[i] = CloudAlphabet[rnd.Next(CloudAlphabet.Length)];
                    c = new string(ch);
                    PlayerPrefs.SetString("dd_cloud_code", c); PlayerPrefs.Save();
                }
                return c;
            }
        }

        static string ShowCode(string c) => c.Length == 10 ? c.Substring(0, 4) + "-" + c.Substring(4) : c;
        /// <summary>Keeps only the code's letters and digits (spaces, dashes and lowercase are fine to type).</summary>
        static string CleanCode(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char ch in (s ?? "").ToUpperInvariant()) if (CloudAlphabet.IndexOf(ch) >= 0 && sb.Length < 10) sb.Append(ch);
            return sb.ToString();
        }
        static string CloudTopic(string code) => CoopNet.Root + "save/" + code;

        CloudData CloudBuild()
        {
            var d = new CloudData
            {
                ver = Application.version,
                meta = PlayerPrefs.GetString("dd_meta_v1", ""),
                run = PlayerPrefs.GetString("dd_run_v1", ""),
                pid = MyPid,
                name = PlayerPrefs.GetString("dd_name", ""),
                coopHero = PlayerPrefs.GetString("dd_coop_hero", ""),
                voice = PlayerPrefs.GetString("dd_voice", ""),
                music = sfx != null ? sfx.MusicVol : -1f,
                sfx = sfx != null ? sfx.SfxVol : -1f,
            };
            if (meta != null) { d.souls = meta.souls; d.runs = meta.runs; d.best = meta.maxFloor > 0 ? meta.maxFloor : meta.bestFloor; d.wins = meta.wins; }
            return d;
        }

        void CloudUpdate()
        {
            if (CloudOff) return;
            float now = Time.unscaledTime;
            if (cloudDirty) { cloudDirty = false; cloudDirtyAt = now; }
            if (cloudDirtyAt > 0f && now - cloudDirtyAt > 8f) { cloudDirtyAt = 0f; CloudUpload(false); }
            if (cloudWant != null && now > cloudWantUntil)
            {
                net?.Unsubscribe(CloudTopic(cloudWant));
                cloudStatus = "No save found for " + ShowCode(cloudWant) + ". Check the code.";
                cloudWant = null;
            }
        }

        /// <summary>Posts the save if it changed. During online play it waits, so it never gets in the way of the game's connection.</summary>
        void CloudUpload(bool force)
        {
            if (CloudOff) return;
            var d = CloudBuild();
            string body = d.meta + "|" + d.run + "|" + d.name + "|" + d.music + "|" + d.sfx + "|" + d.voice + "|" + d.coopHero;
            if (!force && body == cloudLastBody) return;
            d.t = CoopNet.Now;
            string json = JsonUtility.ToJson(d);
            string topic = CloudTopic(CloudCode);
            void Send()
            {
                net.Publish(topic, json, true);
                cloudLastBody = body;
                cloudSaving = false;
                PlayerPrefs.SetString("dd_cloud_at", d.t.ToString()); PlayerPrefs.Save();
            }
            if (net != null && net.Connected) { Send(); return; }
            if (netBusy || coop || scr == Scr.Lobby || scr == Scr.Room) { cloudDirtyAt = Time.unscaledTime; return; }   // try again in a moment
            cloudSaving = true;
            EnsureNet(() => { if (net != null && net.Connected) Send(); else cloudSaving = false; });
        }

        void CloudLookup(string code)
        {
            cloudFound = null;
            if (code.Length != 10) { cloudStatus = "A code has 10 letters and digits."; return; }
            if (code == CloudCode) { cloudStatus = "That's this phone's own code."; return; }
            cloudWant = code;
            cloudWantUntil = Time.unscaledTime + 9f;
            cloudStatus = "Looking for the save…";
            EnsureNet(() => { if (net != null && net.Connected) net.Subscribe(CloudTopic(code)); else { cloudStatus = "Can't reach the server. Check your internet."; cloudWant = null; } });
        }

        /// <summary>From OnNet: a retained save arrived for the code being looked up.</summary>
        bool CloudOnNet(string topic, string payload)
        {
            if (!topic.StartsWith(CoopNet.Root + "save/")) return false;
            string code = topic.Substring((CoopNet.Root + "save/").Length);
            if (code != cloudWant) return true;
            net.Unsubscribe(topic);
            cloudWant = null;
            CloudData d = null;
            try { d = JsonUtility.FromJson<CloudData>(payload ?? ""); } catch { }
            if (d == null || string.IsNullOrEmpty(d.meta)) { cloudStatus = "No save found for " + ShowCode(code) + "."; return true; }
            cloudFound = d;
            cloudInput = code;
            cloudStatus = null;
            return true;
        }

        void CloudApply(CloudData d, string code)
        {
            PlayerPrefs.SetString("dd_meta_v1", d.meta);
            if (string.IsNullOrEmpty(d.run)) PlayerPrefs.DeleteKey("dd_run_v1"); else PlayerPrefs.SetString("dd_run_v1", d.run);
            if (!string.IsNullOrEmpty(d.pid)) PlayerPrefs.SetString("dd_pid", d.pid);
            if (!string.IsNullOrEmpty(d.name)) PlayerPrefs.SetString("dd_name", d.name);
            if (!string.IsNullOrEmpty(d.coopHero)) PlayerPrefs.SetString("dd_coop_hero", d.coopHero);
            if (!string.IsNullOrEmpty(d.voice)) PlayerPrefs.SetString("dd_voice", d.voice);
            // this phone now shares the restored code, so both keep the same cloud save
            PlayerPrefs.SetString("dd_cloud_code", code);
            PlayerPrefs.Save();
            if (d.music >= 0f && d.sfx >= 0f) sfx.SetVolumes(d.music, d.sfx);
            meta = Meta.Load();
            run = null;
            cloudLastBody = null;
            cloudFound = null; cloudOpen = false; settings = false;
            if (meta.gfx != 0 && Fx.High != (meta.gfx == 2)) SetGraphics(meta.gfx == 2);
            ShowTitle();
            Toast("Progress restored: " + meta.souls + " souls, " + meta.runs + " runs");
            sfx.Play("confirm");
        }

        static string Ago(long t)
        {
            long s = CoopNet.Now - t;
            if (t <= 0) return "Not saved yet";
            if (s < 60) return "Saved just now";
            if (s < 3600) return "Saved " + (s / 60) + " min ago";
            if (s < 86400) return "Saved " + (s / 3600) + " h ago";
            return "Saved " + DateTimeOffset.FromUnixTimeSeconds(t).ToLocalTime().ToString("d MMM");
        }

        void DrawCloud()
        {
            Rect m = Modal(cloudFound != null ? 96f : 92f);
            float y = m.y + 3f * U;
            float x = m.x + 5f * U, w = m.width - 10f * U;
            Txt(new Rect(m.x, y, m.width, 7f * U), "CLOUD SAVE", 4.6f, GoldC, TextAnchor.MiddleCenter, fTitle);
            y += 9f * U;
            Txt(new Rect(x, y, w, 4.5f * U), "YOUR CLOUD CODE", 2.6f, Dim, TextAnchor.MiddleLeft, fTitle, false);
            y += 5f * U;
            Rect cr = new Rect(x, y, w, 10f * U);
            RR(cr, new Color(0, 0, 0, 0.35f), 1.6f);
            RRLine(cr, Pal.H("B8741E"), Mathf.Max(1f, U * 0.3f), 1.6f);
            Txt(new Rect(cr.x + 3f * U, cr.y, cr.width - 24f * U, cr.height), ShowCode(CloudCode), 5f, GoldC, TextAnchor.MiddleLeft, fTitle, false);
            if (Button(new Rect(cr.xMax - 19f * U, cr.y + 1.5f * U, 17.5f * U, 7f * U), "Copy", Btn.Normal, true, 2.8f)) { GUIUtility.systemCopyBuffer = ShowCode(CloudCode); Toast("Code copied"); }
            y += 11.5f * U;
            long at = long.TryParse(PlayerPrefs.GetString("dd_cloud_at", "0"), out var tt) ? tt : 0;
            string state = cloudSaving ? "Saving…" : Ago(at);
            Txt(new Rect(x, y, w * 0.55f, 7f * U), state, 2.8f, Ink, TextAnchor.MiddleLeft, fBody, false);
            if (Button(new Rect(x + w * 0.55f, y, w * 0.45f, 7f * U), "Save now", Btn.Normal, !cloudSaving, 2.8f)) { meta.Save(); if (run != null && scr != Scr.Walk) run.Save(); CloudUpload(true); sfx.Play("click"); }
            y += 8.5f * U;
            Txt(new Rect(x, y, w, 8f * U), "Saves by itself after every change. Keep the code to yourself: anyone who has it can load your progress.", 2.4f, Dim, TextAnchor.UpperLeft, fBody, false);
            y += 9.5f * U;
            Fill(new Rect(x, y, w, Mathf.Max(1f, U * 0.15f)), new Color(1, 1, 1, 0.12f));
            y += 2.5f * U;

            if (cloudFound == null)
            {
                Txt(new Rect(x, y, w, 4.5f * U), "RESTORE FROM ANOTHER PHONE", 2.6f, Dim, TextAnchor.MiddleLeft, fTitle, false);
                y += 5.5f * U;
                var ts = St(fTitle, 4f, TextAnchor.MiddleLeft, false);
                ts.normal.textColor = Ink;
                Rect fr = new Rect(x, y, w - 25f * U, 8.5f * U);
                RR(fr, new Color(0, 0, 0, 0.35f), 1.4f);
                RRLine(fr, new Color(1, 1, 1, 0.3f), 1f, 1.4f);
                if (cloudInput.Length == 0) Txt(new Rect(fr.x + 2.5f * U, fr.y, fr.width, fr.height), "Type a code", 3f, new Color(1, 1, 1, 0.3f), TextAnchor.MiddleLeft, fBody, false);
                string typed = GUI.TextField(new Rect(fr.x + 2.5f * U, fr.y, fr.width - 3f * U, fr.height), cloudInput, 14, ts);
                if (typed != cloudInput) { cloudInput = CleanCode(typed); cloudStatus = null; }
                if (Button(new Rect(fr.xMax + 2f * U, y, 23f * U, 8.5f * U), "Restore", Btn.Primary, cloudInput.Length == 10 && cloudWant == null, 2.9f)) { CloudLookup(cloudInput); sfx.Play("click"); }
                y += 10f * U;
                if (cloudStatus != null) Txt(new Rect(x, y, w, 7f * U), cloudStatus, 2.6f, cloudWant != null ? Ink : Pal.H("FFB0A6"), TextAnchor.UpperLeft, fBody, false);
            }
            else
            {
                var d = cloudFound;
                Rect pr = new Rect(x, y, w, 23f * U);
                RR(pr, new Color(0.3f, 0.12f, 0.05f, 0.55f), 1.6f);
                RRLine(pr, Pal.H("FF9A3C"), Mathf.Max(1f, U * 0.3f), 1.6f);
                Txt(new Rect(pr.x + 3f * U, pr.y + 1.5f * U, pr.width - 6f * U, 5f * U), "Replace this phone's progress with:", 3f, Ink, TextAnchor.MiddleCenter, fBold);
                Txt(new Rect(pr.x + 3f * U, pr.y + 6.5f * U, pr.width - 6f * U, 6f * U), d.souls + " souls  ·  " + d.runs + " runs  ·  best floor " + d.best, 3.4f, GoldC, TextAnchor.MiddleCenter, fTitle);
                Txt(new Rect(pr.x + 3f * U, pr.y + 12.5f * U, pr.width - 6f * U, 4.5f * U), (string.IsNullOrEmpty(d.name) ? "" : d.name + "  ·  ") + (d.t > 0 ? Ago(d.t).ToLowerInvariant() : ""), 2.6f, Dim, TextAnchor.MiddleCenter, fBody);
                float bw = (pr.width - 9f * U) / 2f;
                if (Button(new Rect(pr.x + 3f * U, pr.yMax - 7.5f * U, bw, 6.5f * U), "Replace", Btn.Danger, true, 3f)) { CloudApply(d, cloudInput); return; }
                if (Button(new Rect(pr.x + 6f * U + bw, pr.yMax - 7.5f * U, bw, 6.5f * U), "Cancel", Btn.Normal, true, 3f)) cloudFound = null;
            }
            if (Button(new Rect(x, m.yMax - 11f * U, w, 8.5f * U), "Close", Btn.Ghost)) { cloudOpen = false; cloudFound = null; }
        }
    }
}
