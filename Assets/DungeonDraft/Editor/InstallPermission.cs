using System.IO;
using UnityEditor.Android;

namespace DungeonDraft.EditorTools
{
    /// <summary>
    /// Adds REQUEST_INSTALL_PACKAGES to the Android manifest, so the in-game updater can hand the downloaded
    /// APK to the package installer (Android asks the player once to allow installs from Dungeon Draft).
    /// </summary>
    public class InstallPermission : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 10;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string manifest = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            if (!File.Exists(manifest)) return;
            string xml = File.ReadAllText(manifest);
            const string perm = "android.permission.REQUEST_INSTALL_PACKAGES";
            if (xml.Contains(perm)) return;
            int at = xml.IndexOf("<application");
            if (at < 0) return;
            xml = xml.Insert(at, "<uses-permission android:name=\"" + perm + "\" />\n  ");
            File.WriteAllText(manifest, xml);
            UnityEngine.Debug.Log("[DungeonDraft] added " + perm + " to " + manifest);
        }
    }
}
