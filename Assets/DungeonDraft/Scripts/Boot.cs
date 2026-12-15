using UnityEngine;

namespace DungeonDraft
{
    public static class GameInfo
    {
        public const string Name = "Dungeon Draft";
        public const string Tagline = "Build the dungeon. Hope your hero survives it.";
    }

    /// <summary>Starts the game automatically in any scene: no scene setup or prefabs needed.</summary>
    public static class Boot
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Start()
        {
            if (Object.FindAnyObjectByType<TitleScreen>() != null) return;
            new GameObject(GameInfo.Name).AddComponent<TitleScreen>();
        }
    }

    /// <summary>Placeholder title screen (0.0.1): proves the build pipeline. Replaced by the real game.</summary>
    public class TitleScreen : MonoBehaviour
    {
        GUIStyle title, sub;

        void Awake()
        {
            Application.targetFrameRate = 60;
            var cam = Camera.main;
            if (cam != null) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.06f, 0.05f, 0.08f); }
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) Application.Quit();
        }

        void OnGUI()
        {
            float u = Screen.height / 100f;
            if (title == null)
            {
                title = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                sub = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
            }
            title.fontSize = Mathf.RoundToInt(u * 6f);
            title.normal.textColor = new Color(1f, 0.78f, 0.35f);
            sub.fontSize = Mathf.RoundToInt(u * 2.2f);
            sub.normal.textColor = new Color(0.85f, 0.82f, 0.9f);

            float w = Screen.width;
            GUI.Label(new Rect(0, u * 32, w, u * 10), GameInfo.Name.ToUpperInvariant(), title);
            GUI.Label(new Rect(w * 0.1f, u * 44, w * 0.8f, u * 8), GameInfo.Tagline, sub);
            GUI.Label(new Rect(w * 0.1f, u * 80, w * 0.8f, u * 6), "Version " + Application.version + " - coming soon", sub);
        }
    }
}
