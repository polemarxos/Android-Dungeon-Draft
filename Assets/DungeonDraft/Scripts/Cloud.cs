using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace DungeonDraft
{
    /// <summary>
    /// Cloud save with an account (username + password, recovery key shown once). Everything the game keeps —
    /// progress, the run in progress, name and settings — is sealed with the account's data key and posted
    /// retained to bg/dungeondraft/v1/save/&lt;id&gt; a few seconds after a change and when the app goes to the
    /// background. The password never leaves the phone. See CloudCrypto for the account record.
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

        [Serializable] class CloudBlob { public int v = 1; public long t; public string s; }

        static bool cloudDirty;
        /// <summary>Called whenever the progress or the run is saved.</summary>
        public static void CloudDirty() => cloudDirty = true;
        void CloudInit() { SaveHook.Changed = CloudDirty; }

        float cloudDirtyAt;
        string cloudLastBody;
        bool cloudOpen, cloudSaving, cloudBusy;
        string cloudUi = "";           // "", create, signin, recover, key
        string cloudUser = "", cloudPass = "", cloudPass2 = "", cloudRec = "", cloudStatus, cloudRecoveryShown;
        CloudData cloudFound;          // waiting for "Replace?" after signing in
        string cloudPendUser; byte[] cloudPendKey;
        bool CloudOff => shotDir != null || coopLoop;

        // signed-in account (kept on this phone)
        static string AcctUser => PlayerPrefs.GetString("dd_acct_user", "");
        static byte[] AcctKey { get { try { var s = PlayerPrefs.GetString("dd_acct_key", ""); return s.Length > 0 ? Convert.FromBase64String(s) : null; } catch { return null; } } }
        static bool SignedIn => AcctUser.Length > 0 && AcctKey != null;
        static string AcctTopic(string user) => CoopNet.Root + "acct/" + CloudCrypto.UserId(user);
        static string SaveTopic(string user) => CoopNet.Root + "save/" + CloudCrypto.UserId(user);

        void SetAccount(string user, byte[] key)
        {
            if (user == null) { PlayerPrefs.DeleteKey("dd_acct_user"); PlayerPrefs.DeleteKey("dd_acct_key"); PlayerPrefs.DeleteKey("dd_cloud_at"); }
            else { PlayerPrefs.SetString("dd_acct_user", user); PlayerPrefs.SetString("dd_acct_key", Convert.ToBase64String(key)); }
            PlayerPrefs.Save();
            cloudLastBody = null;
        }

        // ---------------------------------------------------------------- background work and lookups
        readonly System.Collections.Concurrent.ConcurrentQueue<Action> cloudMain = new System.Collections.Concurrent.ConcurrentQueue<Action>();

        /// <summary>Runs slow key stretching off the main thread; the returned action runs back on the main thread.</summary>
        void CloudWork(Func<Action> work)
        {
            cloudBusy = true;
            new Thread(() =>
            {
                Action done;
                try { done = work(); }
                catch (Exception e) { string m = e.Message; done = () => cloudStatus = "Something went wrong: " + m; }
                cloudMain.Enqueue(() => { cloudBusy = false; done?.Invoke(); });
            }) { IsBackground = true }.Start();
        }

        class CloudFetchReq { public string topic; public float until; public Action<string> done; }
        readonly List<CloudFetchReq> cloudFetches = new List<CloudFetchReq>();

        /// <summary>Reads one retained message; done(null) if there is none. fail() if the server can't be reached.</summary>
        void CloudFetch(string topic, float seconds, Action<string> done, Action fail)
        {
            cloudBusy = true;
            void Go()
            {
                cloudFetches.Add(new CloudFetchReq { topic = topic, until = Time.unscaledTime + seconds, done = p => { cloudBusy = false; done(p); } });
                net.Subscribe(topic);
            }
            if (net != null && net.Connected) { Go(); return; }
            EnsureNet(() => { if (net != null && net.Connected) Go(); else { cloudBusy = false; fail(); } });
        }

        void CloudUpdate()
        {
            while (cloudMain.TryDequeue(out var a)) a();
            if (CloudOff) return;
            float now = Time.unscaledTime;
            if (cloudDirty) { cloudDirty = false; cloudDirtyAt = now; }
            if (cloudDirtyAt > 0f && now - cloudDirtyAt > 8f) { cloudDirtyAt = 0f; CloudUpload(false); }
            for (int i = cloudFetches.Count - 1; i >= 0; i--)
                if (now > cloudFetches[i].until)
                {
                    var f = cloudFetches[i]; cloudFetches.RemoveAt(i);
                    net?.Unsubscribe(f.topic);
                    f.done(null);
                }
        }

        /// <summary>From OnNet: a retained account or save arrived for a lookup.</summary>
        bool CloudOnNet(string topic, string payload)
        {
            if (!topic.StartsWith(CoopNet.Root + "save/") && !topic.StartsWith(CoopNet.Root + "acct/")) return false;
            for (int i = 0; i < cloudFetches.Count; i++)
                if (cloudFetches[i].topic == topic)
                {
                    var f = cloudFetches[i]; cloudFetches.RemoveAt(i);
                    net.Unsubscribe(topic);
                    f.done(string.IsNullOrEmpty(payload) ? null : payload);
                    break;
                }
            return true;
        }

        // ---------------------------------------------------------------- saving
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
            if (meta != null) { d.souls = meta.souls; d.runs = meta.runs; d.best = Mathf.Max(meta.maxFloor, meta.bestFloor); d.wins = meta.wins; }
            return d;
        }

        /// <summary>Posts the sealed save if it changed. During online play it waits, so it never gets in the way of the game's connection.</summary>
        void CloudUpload(bool force)
        {
            if (CloudOff || !SignedIn) return;
            var d = CloudBuild();
            string body = d.meta + "|" + d.run + "|" + d.name + "|" + d.music + "|" + d.sfx + "|" + d.voice + "|" + d.coopHero;
            if (!force && body == cloudLastBody) return;
            d.t = CoopNet.Now;
            var blob = new CloudBlob { t = d.t, s = CloudCrypto.SealText(AcctKey, JsonUtility.ToJson(d)) };
            string json = JsonUtility.ToJson(blob);
            string topic = SaveTopic(AcctUser);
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

        // ---------------------------------------------------------------- account actions
        void CloudCreate()
        {
            string user = CloudCrypto.CleanUser(cloudUser), pass = cloudPass;
            if (!CloudCrypto.ValidUser(user)) { cloudStatus = "Usernames have 3 to 16 letters, digits or _"; return; }
            if (pass.Length < 6) { cloudStatus = "Use a password of at least 6 characters"; return; }
            if (pass != cloudPass2) { cloudStatus = "The two passwords don't match"; return; }
            cloudStatus = "Checking the name…";
            CloudFetch(AcctTopic(user), 4f, existing =>
            {
                if (existing != null) { cloudStatus = "That username is taken. Try another, or sign in."; return; }
                cloudStatus = "Creating your account…";
                CloudWork(() =>
                {
                    var acct = CloudCrypto.Create(pass, out var key, out var rec);
                    return () =>
                    {
                        net.Publish(AcctTopic(user), JsonUtility.ToJson(acct), true);
                        SetAccount(user, key);
                        cloudRecoveryShown = rec;
                        cloudUi = "key";
                        cloudPass = cloudPass2 = ""; cloudStatus = null;
                        meta.Save();
                        CloudUpload(true);
                        sfx.Play("confirm");
                    };
                });
            }, () => cloudStatus = "Can't reach the server. Check your internet.");
        }

        void CloudSignIn()
        {
            string user = CloudCrypto.CleanUser(cloudUser), pass = cloudPass;
            if (!CloudCrypto.ValidUser(user) || pass.Length == 0) { cloudStatus = "Type your username and password"; return; }
            cloudStatus = "Signing in…";
            CloudFetch(AcctTopic(user), 6f, rec =>
            {
                CloudCrypto.Account acct = null;
                try { if (rec != null) acct = JsonUtility.FromJson<CloudCrypto.Account>(rec); } catch { }
                if (acct == null) { cloudStatus = "No account called " + user + "."; return; }
                CloudWork(() =>
                {
                    var key = CloudCrypto.SignIn(acct, pass);
                    return () => { if (key == null) cloudStatus = "Wrong password."; else CloudAfterKey(user, key); };
                });
            }, () => cloudStatus = "Can't reach the server. Check your internet.");
        }

        void CloudRecover()
        {
            string user = CloudCrypto.CleanUser(cloudUser), rk = cloudRec, pass = cloudPass;
            if (!CloudCrypto.ValidUser(user)) { cloudStatus = "Type your username"; return; }
            if (CloudCrypto.CleanRecovery(rk).Length != 16) { cloudStatus = "The recovery key has 16 letters and digits"; return; }
            if (pass.Length < 6) { cloudStatus = "Use a new password of at least 6 characters"; return; }
            if (pass != cloudPass2) { cloudStatus = "The two passwords don't match"; return; }
            cloudStatus = "Checking the recovery key…";
            CloudFetch(AcctTopic(user), 6f, rec =>
            {
                CloudCrypto.Account acct = null;
                try { if (rec != null) acct = JsonUtility.FromJson<CloudCrypto.Account>(rec); } catch { }
                if (acct == null) { cloudStatus = "No account called " + user + "."; return; }
                CloudWork(() =>
                {
                    var n = CloudCrypto.Recover(acct, rk, pass, out var key);
                    return () =>
                    {
                        if (n == null) { cloudStatus = "That recovery key doesn't match this account."; return; }
                        net.Publish(AcctTopic(user), JsonUtility.ToJson(n), true);
                        Toast("New password set");
                        CloudAfterKey(user, key);
                    };
                });
            }, () => cloudStatus = "Can't reach the server. Check your internet.");
        }

        /// <summary>Signed in: if the account has a save, ask whether it replaces this phone's progress.</summary>
        void CloudAfterKey(string user, byte[] key)
        {
            cloudStatus = "Looking for your save…";
            CloudFetch(SaveTopic(user), 6f, payload =>
            {
                CloudData d = null;
                try
                {
                    var blob = payload != null ? JsonUtility.FromJson<CloudBlob>(payload) : null;
                    var text = blob != null ? CloudCrypto.OpenText(key, blob.s) : null;
                    if (text != null) d = JsonUtility.FromJson<CloudData>(text);
                }
                catch { }
                cloudPass = cloudPass2 = cloudRec = ""; cloudStatus = null;
                if (d == null || string.IsNullOrEmpty(d.meta))
                {
                    SetAccount(user, key);
                    cloudUi = "";
                    meta.Save();
                    CloudUpload(true);
                    Toast("Signed in as " + user);
                    return;
                }
                cloudPendUser = user; cloudPendKey = key;
                cloudFound = d;
            }, () => cloudStatus = "Can't reach the server. Check your internet.");
        }

        void CloudApply(CloudData d)
        {
            PlayerPrefs.SetString("dd_meta_v1", d.meta);
            if (string.IsNullOrEmpty(d.run)) PlayerPrefs.DeleteKey("dd_run_v1"); else PlayerPrefs.SetString("dd_run_v1", d.run);
            if (!string.IsNullOrEmpty(d.pid)) PlayerPrefs.SetString("dd_pid", d.pid);
            if (!string.IsNullOrEmpty(d.name)) PlayerPrefs.SetString("dd_name", d.name);
            if (!string.IsNullOrEmpty(d.coopHero)) PlayerPrefs.SetString("dd_coop_hero", d.coopHero);
            if (!string.IsNullOrEmpty(d.voice)) PlayerPrefs.SetString("dd_voice", d.voice);
            PlayerPrefs.Save();
            if (d.music >= 0f && d.sfx >= 0f) sfx.SetVolumes(d.music, d.sfx);
            meta = Meta.Load();
            run = null;
            cloudLastBody = null;
            cloudFound = null; cloudOpen = false; settings = false; cloudUi = "";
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

        // ---------------------------------------------------------------- the window
        string CloudField(Rect r, string label, string value, bool password, int max)
        {
            Txt(new Rect(r.x, r.y, r.width, 4f * U), label, 2.5f, Dim, TextAnchor.MiddleLeft, fTitle, false);
            Rect fr = new Rect(r.x, r.y + 4.5f * U, r.width, r.height - 4.5f * U);
            RR(fr, new Color(0, 0, 0, 0.35f), 1.4f);
            RRLine(fr, new Color(1, 1, 1, 0.3f), 1f, 1.4f);
            var ts = St(fBold, 3.4f, TextAnchor.MiddleLeft, false);
            ts.normal.textColor = Ink;
            Rect tr = new Rect(fr.x + 2.5f * U, fr.y, fr.width - 4f * U, fr.height);
            return password ? GUI.PasswordField(tr, value, '•', max, ts) : GUI.TextField(tr, value, max, ts);
        }

        void DrawCloud()
        {
            float h = cloudFound != null ? 64f : cloudUi == "create" ? 86f : cloudUi == "recover" ? 99f : cloudUi == "signin" ? 82f : cloudUi == "key" ? 62f : SignedIn ? 72f : 66f;
            Rect m = Modal(h);
            float y = m.y + 3f * U;
            float x = m.x + 5f * U, w = m.width - 10f * U;
            string title = cloudFound != null ? "YOUR CLOUD SAVE" : cloudUi == "create" ? "CREATE ACCOUNT" : cloudUi == "signin" ? "SIGN IN" : cloudUi == "recover" ? "NEW PASSWORD" : cloudUi == "key" ? "YOUR RECOVERY KEY" : "CLOUD SAVE";
            Txt(new Rect(m.x, y, m.width, 7f * U), title, 4.6f, GoldC, TextAnchor.MiddleCenter, fTitle);
            y += 10f * U;
            bool busy = cloudBusy;

            if (cloudFound != null)
            {
                var d = cloudFound;
                Txt(new Rect(x, y, w, 10f * U), "Your account has a save. Replace this phone's progress with it?", 3f, Ink, TextAnchor.MiddleCenter, fBold);
                y += 11f * U;
                Rect pr = new Rect(x, y, w, 14f * U);
                RR(pr, new Color(0.3f, 0.12f, 0.05f, 0.55f), 1.6f);
                RRLine(pr, Pal.H("FF9A3C"), Mathf.Max(1f, U * 0.3f), 1.6f);
                Txt(new Rect(pr.x, pr.y + 1.5f * U, pr.width, 6f * U), d.souls + " souls  ·  " + d.runs + " runs  ·  best floor " + d.best, 3.4f, GoldC, TextAnchor.MiddleCenter, fTitle);
                Txt(new Rect(pr.x, pr.y + 7.5f * U, pr.width, 5f * U), (string.IsNullOrEmpty(d.name) ? "" : d.name + "  ·  ") + Ago(d.t).ToLowerInvariant(), 2.6f, Dim, TextAnchor.MiddleCenter, fBody);
                y += 16f * U;
                Txt(new Rect(x, y, w, 5f * U), "This phone: " + meta.souls + " souls  ·  " + meta.runs + " runs  ·  best floor " + Mathf.Max(meta.maxFloor, meta.bestFloor), 2.7f, Ink, TextAnchor.MiddleCenter, fBody);
                y += 7f * U;
                float bw = (w - 3f * U) / 2f;
                if (Button(new Rect(x, y, bw, 8.5f * U), "Replace", Btn.Danger, true, 3f)) { SetAccount(cloudPendUser, cloudPendKey); CloudApply(d); return; }
                if (Button(new Rect(x + bw + 3f * U, y, bw, 8.5f * U), "Keep this phone's", Btn.Normal, true, 2.8f))
                {
                    SetAccount(cloudPendUser, cloudPendKey);
                    cloudFound = null; cloudUi = "";
                    meta.Save(); CloudUpload(true);
                    Toast("Signed in as " + cloudPendUser + ". This phone's progress is now your cloud save.");
                }
                return;
            }

            if (cloudUi == "key")
            {
                Txt(new Rect(x, y, w, 10f * U), "Write this down. It's the only way to set a new password if you forget yours, and it's shown only now.", 2.8f, Ink, TextAnchor.UpperCenter, fBody);
                y += 12f * U;
                Rect kr = new Rect(x, y, w, 11f * U);
                RR(kr, new Color(0, 0, 0, 0.35f), 1.6f);
                RRLine(kr, Pal.H("B8741E"), Mathf.Max(1f, U * 0.3f), 1.6f);
                FitTxt(kr, cloudRecoveryShown ?? "", 4.4f, GoldC, fTitle);
                y += 13f * U;
                if (Button(new Rect(x, y, w, 8.5f * U), "Copy", Btn.Normal)) { GUIUtility.systemCopyBuffer = cloudRecoveryShown; Toast("Recovery key copied"); }
                y += 10f * U;
                if (Button(new Rect(x, y, w, 8.5f * U), "I've saved it", Btn.Primary)) { cloudRecoveryShown = null; cloudUi = ""; }
                return;
            }

            if (cloudUi == "create" || cloudUi == "signin" || cloudUi == "recover")
            {
                string u2 = CloudField(new Rect(x, y, w, 12f * U), "USERNAME", cloudUser, false, 16);
                if (u2 != cloudUser) { cloudUser = u2; cloudStatus = null; }
                y += 13.5f * U;
                if (cloudUi == "recover")
                {
                    string r2 = CloudField(new Rect(x, y, w, 12f * U), "RECOVERY KEY", cloudRec, false, 19);
                    if (r2 != cloudRec) { cloudRec = r2.ToUpperInvariant(); cloudStatus = null; }
                    y += 13.5f * U;
                }
                string p1 = CloudField(new Rect(x, y, w, 12f * U), cloudUi == "recover" ? "NEW PASSWORD" : "PASSWORD", cloudPass, true, 40);
                if (p1 != cloudPass) { cloudPass = p1; cloudStatus = null; }
                y += 13.5f * U;
                if (cloudUi != "signin")
                {
                    string p2 = CloudField(new Rect(x, y, w, 12f * U), "PASSWORD AGAIN", cloudPass2, true, 40);
                    if (p2 != cloudPass2) { cloudPass2 = p2; cloudStatus = null; }
                    y += 13.5f * U;
                }
                string act = cloudUi == "create" ? "Create account" : cloudUi == "signin" ? "Sign in" : "Set new password";
                if (Button(new Rect(x, y, w, 8.5f * U), busy ? "Please wait…" : act, Btn.Primary, !busy))
                {
                    if (cloudUi == "create") CloudCreate(); else if (cloudUi == "signin") CloudSignIn(); else CloudRecover();
                    sfx.Play("click");
                }
                y += 10f * U;
                if (cloudStatus != null) { Txt(new Rect(x, y, w, 6f * U), cloudStatus, 2.6f, busy ? Ink : Pal.H("FFB0A6"), TextAnchor.UpperCenter, fBody); }
                if (cloudUi == "signin" && Button(new Rect(x, m.yMax - 21f * U, w, 7f * U), "Forgot password?", Btn.Ghost, !busy, 2.7f)) { cloudUi = "recover"; cloudPass = cloudPass2 = ""; cloudStatus = null; }
                if (Button(new Rect(x, m.yMax - 11f * U, w, 8.5f * U), "Back", Btn.Ghost, !busy)) { cloudUi = ""; cloudPass = cloudPass2 = cloudRec = ""; cloudStatus = null; }
                return;
            }

            if (SignedIn)
            {
                Txt(new Rect(x, y, w, 6f * U), "Signed in as " + AcctUser, 3.4f, GoldC, TextAnchor.MiddleCenter, fTitle);
                y += 7f * U;
                long at = long.TryParse(PlayerPrefs.GetString("dd_cloud_at", "0"), out var tt) ? tt : 0;
                Txt(new Rect(x, y, w, 5f * U), cloudSaving ? "Saving…" : Ago(at), 2.8f, Ink, TextAnchor.MiddleCenter, fBody);
                y += 6f * U;
                Txt(new Rect(x, y, w, 8f * U), "Your progress saves by itself after every change.", 2.5f, Dim, TextAnchor.UpperCenter, fBody);
                y += 7f * U;
                if (Button(new Rect(x, y, w, 8.5f * U), "Save now", Btn.Normal, !cloudSaving)) { meta.Save(); if (run != null && scr != Scr.Walk) run.Save(); CloudUpload(true); sfx.Play("click"); }
                y += 10f * U;
                if (Button(new Rect(x, y, w, 8.5f * U), "Sign out", Btn.Normal)) { SetAccount(null, null); Toast("Signed out. Your progress stays on this phone."); }
            }
            else
            {
                Txt(new Rect(x, y, w, 14f * U), "Create an account to keep your progress safe online and play it on another phone. You can play without one.", 2.8f, Ink, TextAnchor.UpperCenter, fBody);
                y += 15f * U;
                if (Button(new Rect(x, y, w, 8.5f * U), "Create account", Btn.Primary)) { cloudUi = "create"; cloudStatus = null; cloudUser = ""; }
                y += 10f * U;
                if (Button(new Rect(x, y, w, 8.5f * U), "Sign in", Btn.Normal)) { cloudUi = "signin"; cloudStatus = null; }
            }
            if (Button(new Rect(x, m.yMax - 11f * U, w, 8.5f * U), "Close", Btn.Ghost)) { cloudOpen = false; cloudFound = null; cloudUi = ""; }
        }
    }
}
