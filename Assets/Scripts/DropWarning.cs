using UnityEngine;

/// <summary>Short-lived projected landing marker used before the Queen drops an egg.</summary>
public class DropWarning : MonoBehaviour
{
    Material mat;
    float life = 1.6f;

    public static void Create(Vector3 position)
    {
        var go = new GameObject("Ceiling Drop Warning");
        go.transform.position = position;
        go.AddComponent<DropWarning>();
    }

    void Awake()
    {
        mat = ProtoArt.Emissive(new Color(0.25f, 0.03f, 0.03f), new Color(2.5f, 0.08f, 0.03f), 0.2f);
        ProtoArt.Prim(PrimitiveType.Cylinder, "ImpactRing", transform, Vector3.zero,
                      new Vector3(1.15f, 0.025f, 1.15f), mat, false, false);
    }

    void Update()
    {
        life -= Time.deltaTime;
        float t = Mathf.Clamp01(life / 1.6f);
        float pulse = 0.75f + Mathf.Sin(Time.time * 22f) * 0.25f;
        transform.localScale = Vector3.one * Mathf.Lerp(0.25f, 1.2f, t);
        ProtoArt.SetEmission(mat, new Color(1f, 0.03f, 0.01f) * pulse * 3f);
        if (life <= 0f) Destroy(gameObject);
    }

    void OnDestroy() { if (mat != null) Destroy(mat); }
}
