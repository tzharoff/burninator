using UnityEngine;

/// <summary>
/// Stand inside the ring to refill. Uses a plain distance check rather than trigger colliders -
/// fewer physics gotchas, and it is trivially readable.
/// </summary>
public class FuelStation : MonoBehaviour
{
    [Header("Station")]
    [Tooltip("Radius of the refill pad, in metres.")]
    public float radius = 2.2f;

    [HideInInspector] public Transform player;
    [HideInInspector] public FlamethrowerController flamethrower;

    public bool PlayerInside { get; private set; }
    public bool Refilling { get; private set; }

    Material padMat;
    Material pillarMat;
    Light padLight;
    Transform pillar;
    AudioSource refillSource;
    float wasFull = 1f;

    public static FuelStation Instance { get; private set; }

    void Awake() => Instance = this;
    void OnDestroy() { if (Instance == this) Instance = null; }

    void Start() => BuildVisuals();

    void BuildVisuals()
    {
        padMat = ProtoArt.Emissive(new Color(0.12f, 0.14f, 0.16f), new Color(0.1f, 0.35f, 0.5f), 0.55f);
        pillarMat = ProtoArt.Emissive(new Color(0.2f, 0.22f, 0.24f), new Color(0.05f, 0.2f, 0.3f), 0.4f);

        ProtoArt.Prim(PrimitiveType.Cylinder, "Pad", transform, new Vector3(0f, 0.03f, 0f),
                      new Vector3(radius * 2f, 0.03f, radius * 2f), padMat, false, false);

        // Ring markers so the pad edge is legible from a distance.
        var ringMat = ProtoArt.Emissive(new Color(0.1f, 0.3f, 0.4f), new Color(0.15f, 0.6f, 0.9f), 0.5f);
        int posts = 8;
        for (int i = 0; i < posts; i++)
        {
            float a = i / (float)posts * Mathf.PI * 2f;
            ProtoArt.Prim(PrimitiveType.Cube, "RingPost", transform,
                          new Vector3(Mathf.Cos(a) * radius, 0.18f, Mathf.Sin(a) * radius),
                          new Vector3(0.14f, 0.36f, 0.14f), ringMat, false);
        }

        var p = ProtoArt.Prim(PrimitiveType.Cylinder, "Pillar", transform, new Vector3(0f, 0.9f, 0f),
                              new Vector3(0.5f, 0.9f, 0.5f), pillarMat);
        pillar = p.transform;

        ProtoArt.Prim(PrimitiveType.Sphere, "PillarCap", pillar, new Vector3(0f, 1.0f, 0f),
                      new Vector3(1.3f, 0.65f, 1.3f), ringMat, false);

        var lgo = new GameObject("PadLight");
        lgo.transform.SetParent(transform, false);
        lgo.transform.localPosition = new Vector3(0f, 2.2f, 0f);
        padLight = lgo.AddComponent<Light>();
        padLight.type = LightType.Point;
        padLight.range = 12f;
        padLight.intensity = 2.2f;
        padLight.color = new Color(0.35f, 0.7f, 1f);
        padLight.shadows = LightShadows.None;

        refillSource = gameObject.AddComponent<AudioSource>();
        refillSource.clip = ProtoAudio.Refill;
        refillSource.loop = true;
        refillSource.playOnAwake = false;
        refillSource.spatialBlend = 1f;
        refillSource.minDistance = 3f;
        refillSource.maxDistance = 30f;
        refillSource.rolloffMode = AudioRolloffMode.Linear;
        refillSource.volume = 0f;
        refillSource.Play();
    }

    void Update()
    {
        float dt = Time.deltaTime;

        PlayerInside = false;
        Refilling = false;

        if (player != null && flamethrower != null &&
            (GameManager.Instance == null || GameManager.Instance.AcceptsGameplayInput))
        {
            Vector3 flat = player.position - transform.position;
            flat.y = 0f;
            PlayerInside = flat.sqrMagnitude <= radius * radius;

            if (PlayerInside && flamethrower.FuelFraction < 1f && !flamethrower.IsFiring)
            {
                flamethrower.RefillTick(dt);
                Refilling = true;
            }

            if (flamethrower.FuelFraction >= 1f && wasFull < 1f)
                ProtoAudio.PlayAt(ProtoAudio.Ignite, transform.position, 0.3f, 1.6f);
            wasFull = flamethrower.FuelFraction;
        }

        // Feedback.
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * (Refilling ? 12f : 2f));
        Color c = Refilling ? new Color(0.4f, 1f, 0.6f) : new Color(0.25f, 0.6f, 1f);

        padLight.color = c;
        padLight.intensity = Mathf.Lerp(padLight.intensity, (Refilling ? 5.5f : 2.2f) * (0.7f + 0.3f * pulse),
                                        1f - Mathf.Exp(-10f * dt));

        ProtoArt.SetEmission(padMat, c * (Refilling ? 1.4f : 0.45f) * (0.6f + 0.4f * pulse));
        ProtoArt.SetEmission(pillarMat, c * (Refilling ? 1.1f : 0.3f));

        if (pillar != null)
            pillar.localScale = new Vector3(0.5f, 0.9f, 0.5f) * (Refilling ? 1f + 0.03f * pulse : 1f);

        if (refillSource != null)
            refillSource.volume = Mathf.Lerp(refillSource.volume, Refilling ? 0.55f : 0f, 1f - Mathf.Exp(-12f * dt));
    }

    void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.3f, 0.7f, 1f, 0.8f);
        int seg = 32;
        Vector3 prev = transform.position + new Vector3(radius, 0.05f, 0f);
        for (int i = 1; i <= seg; i++)
        {
            float a = i / (float)seg * Mathf.PI * 2f;
            Vector3 p = transform.position + new Vector3(Mathf.Cos(a) * radius, 0.05f, Mathf.Sin(a) * radius);
            Gizmos.DrawLine(prev, p);
            prev = p;
        }
    }
}
