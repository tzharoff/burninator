using UnityEngine;

/// <summary>
/// Additive noise offset on the camera. Lives on the Camera itself, which is a child of the
/// look pivot, so it never fights the mouse-look code.
/// Two channels: a sustained "rumble" (flamethrower held down) and one-shot "kicks" (damage, ignition).
/// </summary>
public class SimpleCameraShake : MonoBehaviour
{
    [Header("Shake")]
    [Tooltip("Metres of positional shake at full intensity.")]
    public float positionAmount = 0.035f;

    [Tooltip("Degrees of rotational shake at full intensity.")]
    public float rotationAmount = 0.55f;

    [Tooltip("Noise speed. Higher = buzzier, lower = wobblier.")]
    public float frequency = 22f;

    [Tooltip("How fast one-shot kicks decay away.")]
    public float kickDecay = 4.5f;

    float rumble;     // set every frame by whoever wants sustained shake
    float kick;       // decays on its own
    float seed;

    Vector3 baseLocalPos;

    void Awake()
    {
        baseLocalPos = transform.localPosition;
        seed = Random.value * 500f;
    }

    /// <summary>Call every frame while a sustained shake should be active (0..1).</summary>
    public void SetRumble(float intensity01) => rumble = Mathf.Max(rumble, Mathf.Clamp01(intensity01));

    /// <summary>One-shot punch (0..1).</summary>
    public void Kick(float intensity01) => kick = Mathf.Max(kick, Mathf.Clamp01(intensity01));

    void LateUpdate()
    {
        kick = Mathf.MoveTowards(kick, 0f, kickDecay * Time.deltaTime);
        float amp = Mathf.Clamp01(rumble + kick);
        rumble = 0f; // must be re-asserted each frame

        if (amp <= 0.0001f)
        {
            transform.localPosition = baseLocalPos;
            transform.localRotation = Quaternion.identity;
            return;
        }

        float t = Time.time * frequency + seed;
        float nx = Mathf.PerlinNoise(t, 0f) * 2f - 1f;
        float ny = Mathf.PerlinNoise(0f, t) * 2f - 1f;
        float nz = Mathf.PerlinNoise(t, t) * 2f - 1f;

        transform.localPosition = baseLocalPos + new Vector3(nx, ny, 0f) * positionAmount * amp;
        transform.localRotation = Quaternion.Euler(ny * rotationAmount * amp,
                                                   nx * rotationAmount * amp,
                                                   nz * rotationAmount * amp * 1.6f);
    }
}
