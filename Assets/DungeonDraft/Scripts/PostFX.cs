using UnityEngine;

namespace DungeonDraft
{
    /// <summary>Depth of field (follow camera) + bloom + filmic tone mapping + colour grade + vignette (High graphics only).</summary>
    [RequireComponent(typeof(Camera))]
    public class PostFX : MonoBehaviour
    {
        Material m;
        bool failed;
        Camera cam;
        public float dof;          // 0 = off, 1 = full; set by the camera director
        public float focus = 1.5f; // metres to the subject

        void OnRenderImage(RenderTexture src, RenderTexture dst)
        {
            if (m == null && !failed)
            {
                var sh = Shader.Find("Hidden/DungeonDraft/Post");
                if (sh == null || !sh.isSupported) failed = true;
                else m = new Material(sh);
            }
            if (m == null) { Graphics.Blit(src, dst); return; }
            if (cam == null) cam = GetComponent<Camera>();
            var fmt = src.format;
            RenderTexture dofRT = null;
            bool useDof = dof > 0.02f && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.Depth);
            if (useDof) cam.depthTextureMode |= DepthTextureMode.Depth;
            else if ((cam.depthTextureMode & DepthTextureMode.Depth) != 0) cam.depthTextureMode &= ~DepthTextureMode.Depth;
            if (useDof)
            {
                int hw = Mathf.Max(4, src.width / 2), hh = Mathf.Max(4, src.height / 2);
                var d1 = RenderTexture.GetTemporary(hw, hh, 0, fmt);
                var d2 = RenderTexture.GetTemporary(hw / 2, hh / 2, 0, fmt);
                var d3 = RenderTexture.GetTemporary(hw / 2, hh / 2, 0, fmt);
                Graphics.Blit(src, d1, m, 3);
                Graphics.Blit(d1, d2, m, 3);
                Graphics.Blit(d2, d3, m, 1);
                dofRT = RenderTexture.GetTemporary(src.width, src.height, 0, fmt);
                m.SetTexture("_Blur", d3);
                m.SetFloat("_Focus", focus);
                m.SetFloat("_FocusRange", 0.35f);
                m.SetFloat("_FocusFall", 1.6f);
                m.SetFloat("_DofAmt", dof);
                Graphics.Blit(src, dofRT, m, 4);
                RenderTexture.ReleaseTemporary(d1);
                RenderTexture.ReleaseTemporary(d2);
                RenderTexture.ReleaseTemporary(d3);
                src = dofRT;
            }
            int w = Mathf.Max(4, src.width / 4), h = Mathf.Max(4, src.height / 4);
            var a = RenderTexture.GetTemporary(w, h, 0, fmt);
            var b = RenderTexture.GetTemporary(w / 2, h / 2, 0, fmt);
            var c = RenderTexture.GetTemporary(w, h, 0, fmt);
            m.SetFloat("_Threshold", 0.85f);
            Graphics.Blit(src, a, m, 0);
            Graphics.Blit(a, b, m, 1);
            Graphics.Blit(b, c, m, 1);
            m.SetTexture("_Bloom", c);
            m.SetFloat("_BloomAmt", 0.6f);
            m.SetFloat("_Exposure", 1.0f);
            m.SetFloat("_Sat", 1.12f);
            m.SetFloat("_Contrast", 1.12f);
            m.SetFloat("_Vig", 0.75f + dof * 0.35f);
            m.SetColor("_Tint", new Color(1.02f, 0.98f, 0.97f));
            Graphics.Blit(src, dst, m, 2);
            RenderTexture.ReleaseTemporary(a);
            RenderTexture.ReleaseTemporary(b);
            RenderTexture.ReleaseTemporary(c);
            if (dofRT != null) RenderTexture.ReleaseTemporary(dofRT);
        }
    }
}
