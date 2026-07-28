using UnityEngine;

/// <summary>
/// Placeholder art helpers. Everything here is generated in code so the prototype
/// has zero asset dependencies. Built-in Render Pipeline only.
/// </summary>
public static class ProtoArt
{
    /// <summary>
    /// Default parent for "detached" runtime junk (charred shells, husks, one-shot bursts).
    /// ArenaBootstrap points this at a root object it owns, so a restart can wipe everything
    /// in one Destroy call. Kept at identity so local == world.
    /// </summary>
    public static Transform DetachedRoot;

    static Shader _lit, _unlit, _particle;
    static Texture2D _softDot, _white;
    static Material _particleMat;

    public static Shader LitShader
    {
        get
        {
            if (_lit == null) _lit = Shader.Find("Standard");
            if (_lit == null) _lit = Shader.Find("Diffuse");
            return _lit;
        }
    }

    public static Shader UnlitShader
    {
        get
        {
            if (_unlit == null) _unlit = Shader.Find("Unlit/Color");
            if (_unlit == null) _unlit = Shader.Find("Sprites/Default");
            return _unlit;
        }
    }

    public static Shader ParticleShader
    {
        get
        {
            if (_particle == null) _particle = Shader.Find("Legacy Shaders/Particles/Additive");
            if (_particle == null) _particle = Shader.Find("Particles/Standard Unlit");
            if (_particle == null) _particle = Shader.Find("Sprites/Default");
            return _particle;
        }
    }

    /// <summary>Soft radial falloff sprite used for every particle and glow.</summary>
    public static Texture2D SoftDot
    {
        get
        {
            if (_softDot != null) return _softDot;
            const int S = 64;
            _softDot = new Texture2D(S, S, TextureFormat.RGBA32, false) { name = "ProtoSoftDot" };
            _softDot.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float dx = (x + 0.5f) / S * 2f - 1f;
                    float dy = (y + 0.5f) / S * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a; // soften edge
                    _softDot.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            _softDot.Apply();
            return _softDot;
        }
    }

    public static Texture2D White
    {
        get
        {
            if (_white != null) return _white;
            _white = new Texture2D(1, 1, TextureFormat.RGBA32, false) { name = "ProtoWhite" };
            _white.SetPixel(0, 0, Color.white);
            _white.Apply();
            return _white;
        }
    }

    public static Material ParticleMaterial
    {
        get
        {
            if (_particleMat != null) return _particleMat;
            _particleMat = new Material(ParticleShader) { name = "ProtoParticle" };
            _particleMat.mainTexture = SoftDot;
            if (_particleMat.HasProperty("_TintColor")) _particleMat.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
            if (_particleMat.HasProperty("_Color")) _particleMat.SetColor("_Color", Color.white);
            return _particleMat;
        }
    }

    public static Material Lit(Color c, float smoothness = 0.15f, float metallic = 0f)
    {
        var m = new Material(LitShader);
        m.color = c;
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        return m;
    }

    public static Material Emissive(Color albedo, Color emission, float smoothness = 0.2f)
    {
        var m = Lit(albedo, smoothness);
        SetEmission(m, emission);
        return m;
    }

    public static void SetEmission(Material m, Color emission)
    {
        if (m == null || !m.HasProperty("_EmissionColor")) return;
        m.EnableKeyword("_EMISSION");

        // NOT EmissiveIsBlack. That flag is an assertion that this material emits nothing, and the
        // build pipeline believes it: emission is skipped for GI and the _EMISSION shader variant
        // is stripped, so every glowing thing here renders unlit in a player while looking correct
        // in the editor - where nothing is stripped. None keeps the emission rendering and simply
        // declines to contribute to global illumination, which is what a runtime-lit prototype with
        // no baked GI actually wants.
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        m.SetColor("_EmissionColor", emission);
    }

    public static Material Unlit(Color c)
    {
        var m = new Material(UnlitShader);
        m.color = c;
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        return m;
    }

    /// <summary>Create a primitive with optional collider, parented and placed.</summary>
    public static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 localPos,
                                  Vector3 localScale, Material mat, bool collider = true, bool shadows = true)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        if (parent == null) parent = DetachedRoot;
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;

        var col = go.GetComponent<Collider>();
        if (!collider && col != null) Object.Destroy(col);

        var r = go.GetComponent<Renderer>();
        if (r != null)
        {
            if (mat != null) r.sharedMaterial = mat;
            r.shadowCastingMode = shadows
                ? UnityEngine.Rendering.ShadowCastingMode.On
                : UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        return go;
    }

    /// <summary>Cone-shaped looping flame jet. Returns the ParticleSystem (starts stopped).</summary>
    public static ParticleSystem MakeFlameJet(Transform parent, float range, float coneAngleDeg)
    {
        var go = new GameObject("FlameJet");
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        float life = 0.28f;
        float speed = range / life;

        var main = ps.main;
        main.duration = 1f;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.75f, speed * 1.15f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.4f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.75f, 0.25f, 1f), new Color(1f, 0.42f, 0.05f, 1f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 700;
        main.gravityModifier = -0.12f;
        main.playOnAwake = false;

        var emission = ps.emission;
        emission.rateOverTime = 220f;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = Mathf.Max(1f, coneAngleDeg * 0.55f);
        shape.radius = 0.05f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 1f, 0.85f), 0f),
                new GradientColorKey(new Color(1f, 0.72f, 0.18f), 0.25f),
                new GradientColorKey(new Color(0.95f, 0.28f, 0.03f), 0.62f),
                new GradientColorKey(new Color(0.18f, 0.14f, 0.13f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(1f, 0.12f),
                new GradientAlphaKey(0.65f, 0.6f),
                new GradientAlphaKey(0f, 1f)
            });
        col.color = new ParticleSystem.MinMaxGradient(grad);

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        var sizeCurve = new AnimationCurve(
            new Keyframe(0f, 0.35f),
            new Keyframe(0.35f, 1f),
            new Keyframe(1f, 1.5f));
        sol.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

        var vol = ps.velocityOverLifetime;
        vol.enabled = true;
        vol.space = ParticleSystemSimulationSpace.Local;
        vol.x = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
        vol.y = new ParticleSystem.MinMaxCurve(-0.3f, 0.9f);
        vol.z = new ParticleSystem.MinMaxCurve(0f, 0f);

        var limit = ps.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.dampen = 0.14f;
        limit.limit = new ParticleSystem.MinMaxCurve(speed * 0.9f);

        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.material = ParticleMaterial;
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sortMode = ParticleSystemSortMode.YoungestInFront;

        return ps;
    }

    /// <summary>Small one-shot burst emitter (embers, sparks, pops). Emit manually.</summary>
    public static ParticleSystem MakeBurst(Transform parent, Color a, Color b, float size, float speed,
                                           float lifetime, bool gravity)
    {
        var go = new GameObject("Burst");
        if (parent == null) parent = DetachedRoot;
        if (parent != null) go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.5f, lifetime);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.3f, speed);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
        main.startColor = new ParticleSystem.MinMaxGradient(a, b);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = gravity ? 0.7f : 0f;
        main.maxParticles = 400;

        var emission = ps.emission;
        emission.enabled = false; // emit manually via ps.Emit()

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.12f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.4f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(grad);

        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.material = ParticleMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;

        return ps;
    }

    /// <summary>Continuous small flame used for "this thing is on fire" state.</summary>
    public static ParticleSystem MakeBodyFire(Transform parent, float radius)
    {
        var go = new GameObject("BodyFire");
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(radius * 0.6f, radius * 1.3f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.8f, 0.3f), new Color(1f, 0.35f, 0.05f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = -0.35f;
        main.maxParticles = 200;

        var emission = ps.emission;
        emission.rateOverTime = 45f;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = radius * 0.7f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.9f, 0.5f), 0f),
                new GradientColorKey(new Color(1f, 0.4f, 0.05f), 0.5f),
                new GradientColorKey(new Color(0.15f, 0.13f, 0.13f), 1f)
            },
            new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.6f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(grad);

        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.material = ParticleMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;

        return ps;
    }
}
