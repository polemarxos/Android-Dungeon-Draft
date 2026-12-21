using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

namespace DungeonDraft
{
    /// <summary>
    /// Auto update (Android). On start the game reads its update file (hub/feed.json on GitHub, the same file
    /// Agora reads) and the newest changelog entry. If a newer versionCode is out, the update is required:
    /// a window on the title screen offers "Download &amp; install", and online play (Play together, the Daily
    /// leaderboard) stays locked until the player updates. Solo play still works. Offline: no check, nothing locked.
    /// The APK is fetched with Android's DownloadManager and handed to the package installer.
    /// </summary>
    public partial class Game
    {
        const string FeedUrl = "https://raw.githubusercontent.com/polemarxos/Android-Dungeon-Draft/main/hub/feed.json";
        const string ChangelogUrl = "https://raw.githubusercontent.com/polemarxos/Android-Dungeon-Draft/main/changelog.json";

        [Serializable] class Feed { public int versionCode; public string versionName, apk; }
        [Serializable] class ChangeEntry { public string version; public string[] changes; }

        Feed update;                 // a newer version than this one, or null
        string[] updateNotes;
        bool updateOpen;             // the window is showing
        long updateDl = -1;          // DownloadManager id
        float updateProgress = -1f;  // 0..1 while downloading
        string updateStatus;
        float updateNextCheck;

        /// <summary>True when a newer version is out: online play waits for the update.</summary>
        bool UpdateRequired => update != null;

        static int MyVersionCode()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var act = up.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var pm = act.Call<AndroidJavaObject>("getPackageManager"))
                using (var info = pm.Call<AndroidJavaObject>("getPackageInfo", act.Call<string>("getPackageName"), 0))
                    return info.Get<int>("versionCode");
            }
            catch { return 0; }
#else
            return 0;
#endif
        }

        void UpdateTick()
        {
            if (shotDir != null || coopLoop) return;
            if (Application.platform != RuntimePlatform.Android) return;
            // check at start, then every 30 minutes (players who leave the game open still hear about it)
            if (Time.unscaledTime >= updateNextCheck && updateDl < 0)
            {
                updateNextCheck = Time.unscaledTime + 1800f;
                StartCoroutine(CheckUpdate());
            }
            if (updateDl >= 0) PollDownload();
            // the window shows on the title screen, never in a run or an online game
            if (update != null && scr == Scr.Title && !updateShownThisTitle) { updateOpen = true; updateShownThisTitle = true; }
            if (scr != Scr.Title) updateShownThisTitle = false;
        }
        bool updateShownThisTitle;

        IEnumerator CheckUpdate()
        {
            int mine = MyVersionCode();
            if (mine <= 0) yield break;
            using (var req = UnityWebRequest.Get(FeedUrl + "?t=" + DateTimeOffset.UtcNow.ToUnixTimeSeconds()))
            {
                req.timeout = 10;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) yield break;   // offline: play on
                Feed f = null;
                try { f = JsonUtility.FromJson<Feed>(req.downloadHandler.text); } catch { }
                if (f == null || f.versionCode <= mine || string.IsNullOrEmpty(f.apk)) { update = null; yield break; }
                bool fresh = update == null || update.versionCode != f.versionCode;
                update = f;
                if (fresh && scr == Scr.Title) updateShownThisTitle = false;
            }
            using (var req = UnityWebRequest.Get(ChangelogUrl + "?t=" + DateTimeOffset.UtcNow.ToUnixTimeSeconds()))
            {
                req.timeout = 10;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    try
                    {
                        // the file is a JSON array; JsonUtility needs an object around it
                        var w = JsonUtility.FromJson<ChangeWrap>("{\"list\":" + req.downloadHandler.text + "}");
                        if (w?.list != null && w.list.Length > 0) updateNotes = w.list[0].changes;
                    }
                    catch { }
                }
            }
        }
        [Serializable] class ChangeWrap { public ChangeEntry[] list; }

        // ---------------------------------------------------------------- download and install
        void StartDownload()
        {
            if (update == null) return;
            updateStatus = null;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var act = up.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var dm = act.Call<AndroidJavaObject>("getSystemService", "download"))
                using (var uriC = new AndroidJavaClass("android.net.Uri"))
                using (var env = new AndroidJavaClass("android.os.Environment"))
                {
                    string file = "DungeonDraft-" + update.versionName + "-" + update.versionCode + ".apk";
                    using (var r = new AndroidJavaObject("android.app.DownloadManager$Request", uriC.CallStatic<AndroidJavaObject>("parse", update.apk)))
                    {
                        r.Call<AndroidJavaObject>("setTitle", "Dungeon Draft " + update.versionName);
                        r.Call<AndroidJavaObject>("setMimeType", "application/vnd.android.package-archive");
                        r.Call<AndroidJavaObject>("setDestinationInExternalFilesDir", act, env.GetStatic<string>("DIRECTORY_DOWNLOADS"), file);
                        r.Call<AndroidJavaObject>("setNotificationVisibility", 1);
                        updateDl = dm.Call<long>("enqueue", r);
                        updateProgress = 0f;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DungeonDraft] update download: " + e.Message);
                updateStatus = "The download couldn't start. Opening it in your browser instead.";
                Application.OpenURL(update.apk);
            }
#else
            Application.OpenURL(update.apk);
#endif
        }

        void PollDownload()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var act = up.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var dm = act.Call<AndroidJavaObject>("getSystemService", "download"))
                using (var q = new AndroidJavaObject("android.app.DownloadManager$Query"))
                {
                    q.Call<AndroidJavaObject>("setFilterById", new long[] { updateDl });
                    using (var c = dm.Call<AndroidJavaObject>("query", q))
                    {
                        if (c == null || !c.Call<bool>("moveToFirst")) { updateDl = -1; updateProgress = -1f; updateStatus = "The download was cancelled."; return; }
                        int status = c.Call<int>("getInt", c.Call<int>("getColumnIndex", "status"));
                        long done = c.Call<long>("getLong", c.Call<int>("getColumnIndex", "bytes_so_far"));
                        long total = c.Call<long>("getLong", c.Call<int>("getColumnIndex", "total_size"));
                        c.Call("close");
                        if (total > 0) updateProgress = Mathf.Clamp01(done / (float)total);
                        if (status == 8)        // STATUS_SUCCESSFUL
                        {
                            long id = updateDl;
                            updateDl = -1; updateProgress = 1f;
                            using (var uri = dm.Call<AndroidJavaObject>("getUriForDownloadedFile", id))
                            using (var intent = new AndroidJavaObject("android.content.Intent", "android.intent.action.VIEW"))
                            {
                                intent.Call<AndroidJavaObject>("setDataAndType", uri, "application/vnd.android.package-archive");
                                intent.Call<AndroidJavaObject>("addFlags", 0x10000000 | 0x00000001);   // NEW_TASK | GRANT_READ_URI_PERMISSION
                                act.Call("startActivity", intent);
                            }
                            updateStatus = "Tap Install in the window Android opened. If it asks, allow installs from Dungeon Draft.";
                        }
                        else if (status == 16)  // STATUS_FAILED
                        {
                            updateDl = -1; updateProgress = -1f;
                            updateStatus = "The download failed. Check your internet and try again.";
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DungeonDraft] update poll: " + e.Message);
                updateDl = -1; updateProgress = -1f;
                updateStatus = "Opening the download in your browser instead.";
                if (update != null) Application.OpenURL(update.apk);
            }
#endif
        }

        // ---------------------------------------------------------------- the window
        void DrawUpdate()
        {
            if (update == null) { updateOpen = false; return; }
            int lines = updateNotes != null ? Mathf.Min(4, updateNotes.Length) : 0;
            Rect m = Modal(58f + lines * 9f);
            float x = m.x + 5f * U, w = m.width - 10f * U, y = m.y + 3f * U;
            Txt(new Rect(m.x, y, m.width, 7f * U), "UPDATE AVAILABLE", 4.6f, GoldC, TextAnchor.MiddleCenter, fTitle);
            y += 8f * U;
            Txt(new Rect(m.x, y, m.width, 5f * U), "Dungeon Draft " + update.versionName, 3.4f, Ink, TextAnchor.MiddleCenter, fBold);
            y += 7f * U;
            for (int i = 0; i < lines; i++)
            {
                Txt(new Rect(x, y, w, 8.5f * U), "•  " + updateNotes[i], 2.4f, Ink, TextAnchor.UpperLeft, fBody, false);
                y += 9f * U;
            }
            Txt(new Rect(x, y, w, 8f * U), "Play together and the Daily leaderboard open again after you update. Your progress stays.", 2.5f, Dim, TextAnchor.UpperCenter, fBody);
            y += 9f * U;
            Rect br = new Rect(x, y, w, 9f * U);
            if (updateProgress >= 0f && updateProgress < 1f)
            {
                RR(br, new Color(0, 0, 0, 0.4f), 1.6f);
                RR(new Rect(br.x, br.y, Mathf.Max(br.height, br.width * updateProgress), br.height), Pal.H("B8741E"), 1.6f);
                FitTxt(br, "Downloading…  " + Mathf.RoundToInt(updateProgress * 100f) + "%", 3f, Ink, fBold);
            }
            else if (Button(br, updateProgress >= 1f ? "Install again" : "Download & install", Btn.Primary)) { StartDownload(); sfx.Play("click"); }
            y += 10.5f * U;
            if (updateStatus != null) Txt(new Rect(x, y, w, 7f * U), updateStatus, 2.4f, Ink, TextAnchor.UpperCenter, fBody);
            if (Button(new Rect(x, m.yMax - 10f * U, w, 7.5f * U), "Play solo for now", Btn.Ghost, true, 2.8f)) updateOpen = false;
        }
    }
}
