using UnityEngine;

// Built-in-pipeline post chain (no URP/PostProcessing package offline):
// bright-pass bloom (2 downsample blur levels) + exposure/saturation/
// contrast/vignette grade. Shader lives in Resources so it is always
// included in player builds.
[RequireComponent(typeof(Camera))]
public class PostFx : MonoBehaviour
{
    public float threshold = 0.68f;
    public float bloom = 0.65f;
    public float saturation = 1.0f;
    public float contrast = 1.0f;
    public float exposure = 1.0f;
    public float vignette = 0.4f;
    public bool fxaa = true;
    public float sharpen = 0.15f;
    public float aoStrength = 0.5f;
    Material mat;
    void OnEnable()
    {
        var sh = Resources.Load<Shader>("Shaders/PostFX");
        if (sh == null) sh = Shader.Find("Hidden/ArenaPostFX");
        if (sh != null) mat = new Material(sh);
        else Debug.LogWarning("ARENA_POSTFX_SHADER_MISSING");
    }
    void OnRenderImage(RenderTexture src, RenderTexture dst)
    {
        if (mat == null) { Graphics.Blit(src, dst); return; }
        var cam = GetComponent<Camera>();
        if (cam != null) cam.depthTextureMode |= DepthTextureMode.Depth;
        int w = Mathf.Max(64, src.width / 4), h = Mathf.Max(64, src.height / 4);
        var bright = RenderTexture.GetTemporary(w, h, 0, src.format);
        var blurA = RenderTexture.GetTemporary(w, h, 0, src.format);
        var blurB = RenderTexture.GetTemporary(w, h, 0, src.format);
        mat.SetFloat("_Threshold", threshold);
        Graphics.Blit(src, bright, mat, 0);
        for (int i = 0; i < 2; i++)
        {
            mat.SetVector("_Dir", new Vector2(1.6f + i, 0));
            Graphics.Blit(bright, blurA, mat, 1);
            mat.SetVector("_Dir", new Vector2(0, 1.6f + i));
            Graphics.Blit(blurA, blurB, mat, 1);
            var tmp = bright; bright = blurB; blurB = tmp;
        }
        // SSAO contact darkening from depth (pass 4), half res
        var ao = RenderTexture.GetTemporary(Mathf.Max(64, src.width / 2), Mathf.Max(64, src.height / 2), 0, RenderTextureFormat.R8);
        mat.SetFloat("_AOStrength", aoStrength);
        Graphics.Blit(src, ao, mat, 4);
        mat.SetTexture("_AOTex", ao);
        mat.SetTexture("_BloomTex", bright);
        mat.SetFloat("_Bloom", bloom);
        mat.SetFloat("_Saturation", saturation);
        mat.SetFloat("_Contrast", contrast);
        mat.SetFloat("_Exposure", exposure);
        mat.SetFloat("_Vignette", vignette);
        mat.SetFloat("_Sharpen", sharpen);
        if (fxaa)
        {
            var graded = RenderTexture.GetTemporary(src.width, src.height, 0, src.format);
            Graphics.Blit(src, graded, mat, 2);
            Graphics.Blit(graded, dst, mat, 3); // FXAA quality pass
            RenderTexture.ReleaseTemporary(graded);
        }
        else Graphics.Blit(src, dst, mat, 2);
        RenderTexture.ReleaseTemporary(ao);
        RenderTexture.ReleaseTemporary(bright);
        RenderTexture.ReleaseTemporary(blurA);
        RenderTexture.ReleaseTemporary(blurB);
    }
}
