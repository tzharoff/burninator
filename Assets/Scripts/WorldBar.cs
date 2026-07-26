using UnityEngine;

/// <summary>
/// Tiny billboarded progress bar built from two unlit quads. Used above eggs to show
/// incubation progress, and it changes colour as the egg approaches hatching.
/// </summary>
public class WorldBar : MonoBehaviour
{
    public float width = 0.85f;
    public float height = 0.11f;

    Transform fill;
    Material fillMat;
    Material bgMat;
    Camera cam;

    public static WorldBar Create(Transform parent, Vector3 localOffset, float width = 0.85f, float height = 0.11f)
    {
        var root = new GameObject("WorldBar");
        root.transform.SetParent(parent, false);
        root.transform.localPosition = localOffset;

        var bar = root.AddComponent<WorldBar>();
        bar.width = width;
        bar.height = height;

        bar.bgMat = ProtoArt.Unlit(new Color(0.04f, 0.04f, 0.05f, 1f));
        bar.fillMat = ProtoArt.Unlit(new Color(0.55f, 0.9f, 0.35f, 1f));

        var bg = ProtoArt.Prim(PrimitiveType.Quad, "BG", root.transform, Vector3.zero,
                               new Vector3(width, height, 1f), bar.bgMat, false, false);

        var fl = ProtoArt.Prim(PrimitiveType.Quad, "Fill", root.transform, new Vector3(0f, 0f, -0.006f),
                               new Vector3(width * 0.92f, height * 0.62f, 1f), bar.fillMat, false, false);
        bar.fill = fl.transform;

        bar.SetValue(0f);
        return bar;
    }

    public void SetColor(Color c)
    {
        if (fillMat != null) fillMat.color = c;
    }

    public void SetValue(float t01)
    {
        t01 = Mathf.Clamp01(t01);
        float w = width * 0.92f;
        var s = fill.localScale;
        fill.localScale = new Vector3(w * t01, s.y, 1f);
        fill.localPosition = new Vector3(-w * 0.5f + w * t01 * 0.5f, 0f, -0.006f);
    }

    void LateUpdate()
    {
        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        // Quads face -Z toward the viewer when rotated this way.
        transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position, Vector3.up);
    }

    void OnDestroy()
    {
        if (fillMat != null) Destroy(fillMat);
        if (bgMat != null) Destroy(bgMat);
    }
}
