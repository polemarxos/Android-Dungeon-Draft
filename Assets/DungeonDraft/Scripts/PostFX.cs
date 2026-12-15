using UnityEngine;

namespace DungeonDraft
{
    /// <summary>Bloom + filmic tone mapping + colour grade + vignette (High graphics only).</summary>
    [RequireComponent(typeof(Camera))]
    public class PostFX : MonoBehaviour
    {
        Material m;
        bool failed;

        void OnRenderImage(RenderTexture src, RenderTexture dst)
        {
            if (m == null && !failed)
            {
                var sh = Shader.Find("Hidden/DungeonDraft/Post");
                if (sh == null || !sh.isSupported) failed = true;
                else m = new Material(sh);
            }
            if (m == null) { Graphics.Blit(src, dst); return; }
            int w = Mathf.Max(4, src.width / 4), h = Mathf.Max(4, src.height / 4);
            var fmt = src.format;
            var a = RenderTexture.GetTemporary(w, h, 0, fmt);
            var b = RenderTexture.GetTemporary(w / 2, h / 2, 0, fmt);
            var c = RenderTexture.GetTemporary(w, h, 0, fmt);
            m.SetFloat("_Threshold", 0.72f);
            Graphics.Blit(src, a, m, 0);
            Graphics.Blit(a, b, m, 1);
            Graphics.Blit(b, c, m, 1);
            m.SetTexture("_Bloom", c);
            m.SetFloat("_BloomAmt", 0.75f);
            m.SetFloat("_Exposure", 1.12f);
            m.SetFloat("_Sat", 1.12f);
            m.SetFloat("_Contrast", 1.08f);
            m.SetFloat("_Vig", 0.75f);
            m.SetColor("_Tint", new Color(1.02f, 0.98f, 0.97f));
            Graphics.Blit(src, dst, m, 2);
            RenderTexture.ReleaseTemporary(a);
            RenderTexture.ReleaseTemporary(b);
            RenderTexture.ReleaseTemporary(c);
        }
    }
}
