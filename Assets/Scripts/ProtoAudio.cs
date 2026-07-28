using UnityEngine;

/// <summary>
/// All prototype audio is synthesised at runtime so there are zero asset dependencies.
/// It is deliberately crude - it exists to give the flamethrower weight, not to sound good.
/// </summary>
public static class ProtoAudio
{
    const int SR = 44100;

    static AudioClip _flameLoop, _ignite, _sputter, _refill, _eggPop, _hatch, _hurt, _creatureDie, _stingerWin, _stingerLose;
    static AudioClip _explosion, _grenadeThrow, _grenadeBeep;

    public static AudioClip FlameLoop => _flameLoop != null ? _flameLoop : (_flameLoop = BuildFlameLoop());
    public static AudioClip Ignite => _ignite != null ? _ignite : (_ignite = BuildIgnite());
    public static AudioClip Sputter => _sputter != null ? _sputter : (_sputter = BuildSputter());
    public static AudioClip Refill => _refill != null ? _refill : (_refill = BuildRefill());
    public static AudioClip EggPop => _eggPop != null ? _eggPop : (_eggPop = BuildEggPop());
    public static AudioClip Hatch => _hatch != null ? _hatch : (_hatch = BuildHatch());
    public static AudioClip Hurt => _hurt != null ? _hurt : (_hurt = BuildHurt());
    public static AudioClip CreatureDie => _creatureDie != null ? _creatureDie : (_creatureDie = BuildCreatureDie());
    public static AudioClip StingerWin => _stingerWin != null ? _stingerWin : (_stingerWin = BuildStinger(true));
    public static AudioClip StingerLose => _stingerLose != null ? _stingerLose : (_stingerLose = BuildStinger(false));
    public static AudioClip Explosion => _explosion != null ? _explosion : (_explosion = BuildExplosion());
    public static AudioClip GrenadeThrow => _grenadeThrow != null ? _grenadeThrow : (_grenadeThrow = BuildGrenadeThrow());
    public static AudioClip GrenadeBeep => _grenadeBeep != null ? _grenadeBeep : (_grenadeBeep = BuildGrenadeBeep());

    static System.Random _rng = new System.Random(1337);
    static float Noise() => (float)(_rng.NextDouble() * 2.0 - 1.0);

    static AudioClip Make(string name, float[] data)
    {
        // Normalise so nothing clips or is inaudible.
        float peak = 0f;
        for (int i = 0; i < data.Length; i++) peak = Mathf.Max(peak, Mathf.Abs(data[i]));
        if (peak > 0.0001f)
        {
            float g = 0.85f / peak;
            for (int i = 0; i < data.Length; i++) data[i] *= g;
        }
        var clip = AudioClip.Create(name, data.Length, 1, SR, false);
        clip.SetData(data, 0);
        return clip;
    }

    /// <summary>Roaring gas jet: layered low rumble + band-limited hiss, crossfaded to loop.</summary>
    static AudioClip BuildFlameLoop()
    {
        int n = SR * 2;
        int fade = SR / 6;
        float[] src = new float[n + fade];

        float lp1 = 0f, lp2 = 0f, hp = 0f, prev = 0f;
        for (int i = 0; i < src.Length; i++)
        {
            float w = Noise();

            // hiss: high-passed noise
            hp = 0.86f * (hp + w - prev);
            prev = w;

            // rumble: heavily low-passed noise
            lp1 += (w - lp1) * 0.006f;
            lp2 += (lp1 - lp2) * 0.02f;

            // slow amplitude wobble so the loop breathes
            float t = i / (float)SR;
            float wobble = 1f + 0.22f * Mathf.Sin(t * 7.3f) + 0.14f * Mathf.Sin(t * 17.9f + 1.1f);

            src[i] = (hp * 0.35f + lp2 * 7.5f + lp1 * 1.2f) * wobble;
        }

        float[] outp = new float[n];
        for (int i = 0; i < n; i++)
        {
            if (i < fade)
            {
                float t = i / (float)fade;
                outp[i] = Mathf.Lerp(src[n + i], src[i], t);
            }
            else outp[i] = src[i];
        }
        return Make("FlameLoop", outp);
    }

    /// <summary>Whoomph: pitch-swept noise with a fast attack.</summary>
    static AudioClip BuildIgnite()
    {
        int n = (int)(SR * 0.55f);
        float[] d = new float[n];
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n;
            float cutoff = Mathf.Lerp(0.35f, 0.02f, t);
            lp += (Noise() - lp) * cutoff;
            float env = Mathf.Pow(1f - t, 1.6f) * Mathf.Min(1f, t * 40f);
            float thump = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(120f, 45f, t) * (i / (float)SR)) * Mathf.Pow(1f - t, 5f);
            d[i] = lp * env * 3f + thump * 0.5f;
        }
        return Make("Ignite", d);
    }

    /// <summary>Empty-tank click and gas cough.</summary>
    static AudioClip BuildSputter()
    {
        int n = (int)(SR * 0.22f);
        float[] d = new float[n];
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n;
            lp += (Noise() - lp) * 0.25f;
            // three quick coughs
            float env = 0f;
            env += Mathf.Exp(-Mathf.Abs(t - 0.02f) * 260f);
            env += Mathf.Exp(-Mathf.Abs(t - 0.30f) * 190f) * 0.7f;
            env += Mathf.Exp(-Mathf.Abs(t - 0.62f) * 150f) * 0.45f;
            d[i] = lp * env * 2.5f;
        }
        return Make("Sputter", d);
    }

    /// <summary>Pressurised fill: rising hiss + tone.</summary>
    static AudioClip BuildRefill()
    {
        int n = (int)(SR * 2.0f);
        float[] d = new float[n];
        float lp = 0f, phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n;
            lp += (Noise() - lp) * 0.10f;
            phase += 2f * Mathf.PI * Mathf.Lerp(160f, 420f, t * t) / SR;
            float env = Mathf.Min(1f, t * 12f) * Mathf.Min(1f, (1f - t) * 12f);
            d[i] = (lp * 2.2f + Mathf.Sin(phase) * 0.18f) * env;
        }
        return Make("Refill", d);
    }

    /// <summary>Wet burst as an egg collapses.</summary>
    static AudioClip BuildEggPop()
    {
        int n = (int)(SR * 0.45f);
        float[] d = new float[n];
        float lp = 0f, phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n;
            lp += (Noise() - lp) * Mathf.Lerp(0.5f, 0.05f, t);
            phase += 2f * Mathf.PI * Mathf.Lerp(220f, 60f, Mathf.Sqrt(t)) / SR;
            float env = Mathf.Pow(1f - t, 2.2f) * Mathf.Min(1f, t * 90f);
            d[i] = (lp * 1.8f + Mathf.Sin(phase) * 0.9f) * env;
        }
        return Make("EggPop", d);
    }

    /// <summary>Shell cracking then a rising screech - the "oh no" sound.</summary>
    static AudioClip BuildHatch()
    {
        int n = (int)(SR * 0.9f);
        float[] d = new float[n];
        float phase = 0f, lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n;

            // cracking in the first third
            lp += (Noise() - lp) * 0.6f;
            float crackEnv = 0f;
            crackEnv += Mathf.Exp(-Mathf.Abs(t - 0.01f) * 400f);
            crackEnv += Mathf.Exp(-Mathf.Abs(t - 0.11f) * 350f) * 0.8f;
            crackEnv += Mathf.Exp(-Mathf.Abs(t - 0.21f) * 300f) * 0.6f;

            // screech afterwards
            float f = Mathf.Lerp(300f, 1150f, Mathf.Clamp01((t - 0.25f) / 0.55f));
            phase += 2f * Mathf.PI * f / SR;
            float saw = Mathf.Repeat(phase / (2f * Mathf.PI), 1f) * 2f - 1f;
            float screechEnv = Mathf.Clamp01((t - 0.25f) * 6f) * Mathf.Pow(1f - t, 1.2f);

            d[i] = lp * crackEnv * 1.4f + saw * screechEnv * 0.5f;
        }
        return Make("Hatch", d);
    }

    static AudioClip BuildHurt()
    {
        int n = (int)(SR * 0.3f);
        float[] d = new float[n];
        float phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n;
            phase += 2f * Mathf.PI * Mathf.Lerp(180f, 55f, t) / SR;
            float env = Mathf.Pow(1f - t, 3f);
            d[i] = (Mathf.Sin(phase) + Noise() * 0.4f) * env;
        }
        return Make("Hurt", d);
    }

    static AudioClip BuildCreatureDie()
    {
        int n = (int)(SR * 0.6f);
        float[] d = new float[n];
        float phase = 0f, lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n;
            phase += 2f * Mathf.PI * Mathf.Lerp(700f, 90f, t * t) / SR;
            lp += (Noise() - lp) * 0.2f;
            float env = Mathf.Pow(1f - t, 1.8f);
            d[i] = (Mathf.Sin(phase) * 0.7f + lp * 1.4f) * env;
        }
        return Make("CreatureDie", d);
    }

    static AudioClip BuildStinger(bool win)
    {
        int n = (int)(SR * 1.4f);
        float[] d = new float[n];
        float[] notes = win ? new[] { 196f, 261.6f, 329.6f, 392f } : new[] { 220f, 174.6f, 146.8f, 110f };
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n;
            float v = 0f;
            for (int k = 0; k < notes.Length; k++)
            {
                float start = k * 0.16f;
                if (t < start) continue;
                float lt = (t - start) / (1f - start);
                float env = Mathf.Pow(1f - lt, 2.5f);
                v += Mathf.Sin(2f * Mathf.PI * notes[k] * (i / (float)SR)) * env * 0.4f;
            }
            d[i] = v;
        }
        return Make(win ? "StingerWin" : "StingerLose", d);
    }

    /// <summary>Hard crack, low body, long rumbling tail.</summary>
    static AudioClip BuildExplosion()
    {
        int n = (int)(SR * 1.6f);
        float[] d = new float[n];
        float lp = 0f, lp2 = 0f, phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n;

            // Crack: brief broadband transient.
            float crack = Noise() * Mathf.Exp(-t * 90f);

            // Body: low sine sweeping down fast.
            phase += 2f * Mathf.PI * Mathf.Lerp(90f, 28f, Mathf.Sqrt(t)) / SR;
            float body = Mathf.Sin(phase) * Mathf.Exp(-t * 7f);

            // Tail: heavily low-passed noise that decays slowly.
            lp += (Noise() - lp) * Mathf.Lerp(0.35f, 0.03f, t);
            lp2 += (lp - lp2) * 0.25f;
            float tail = lp2 * Mathf.Exp(-t * 3.2f) * 3.5f;

            d[i] = crack * 1.2f + body * 1.1f + tail;
        }
        return Make("Explosion", d);
    }

    /// <summary>Soft underhand thunk plus a bit of air.</summary>
    static AudioClip BuildGrenadeThrow()
    {
        int n = (int)(SR * 0.28f);
        float[] d = new float[n];
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n;
            lp += (Noise() - lp) * 0.12f;
            float env = Mathf.Pow(1f - t, 2.4f) * Mathf.Min(1f, t * 30f);
            float thunk = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(220f, 120f, t) * (i / (float)SR)) * Mathf.Exp(-t * 22f);
            d[i] = lp * env * 1.6f + thunk * 0.5f;
        }
        return Make("GrenadeThrow", d);
    }

    /// <summary>Short high blip for the fuse. Pitch it up as the fuse runs out.</summary>
    static AudioClip BuildGrenadeBeep()
    {
        int n = (int)(SR * 0.07f);
        float[] d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n;
            float env = Mathf.Min(1f, t * 25f) * Mathf.Pow(1f - t, 1.5f);
            d[i] = Mathf.Sin(2f * Mathf.PI * 1750f * (i / (float)SR)) * env;
        }
        return Make("GrenadeBeep", d);
    }

    /// <summary>One-shot at a world position without needing a pooled source.</summary>
    public static void PlayAt(AudioClip clip, Vector3 pos, float volume = 1f, float pitch = 1f)
    {
        if (clip == null || NetState.Headless) return;
        var go = new GameObject("OneShot_" + clip.name);
        if (ProtoArt.DetachedRoot != null) go.transform.SetParent(ProtoArt.DetachedRoot, false);
        go.transform.position = pos;
        var src = go.AddComponent<AudioSource>();
        src.clip = clip;
        src.volume = volume;
        src.pitch = pitch;
        src.spatialBlend = 1f;
        src.minDistance = 3f;
        src.maxDistance = 45f;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.Play();
        Object.Destroy(go, clip.length / Mathf.Max(0.05f, pitch) + 0.15f);
    }

    /// <summary>
    /// Cut every sound currently playing. Call this when the match ends, before any end-screen
    /// stinger - that stinger builds its own source and is unaffected.
    ///
    /// The end screen sets Time.timeScale = 0, and that is exactly what makes this necessary. The
    /// flame loop and the refill hiss fade out by lerping their volume with Time.deltaTime, which
    /// is zero on a stopped clock, so a tank that was firing when you died stays firing forever.
    /// One-shots are just as stuck: Object.Destroy(go, delay) is on scaled time too, so they never
    /// reach their own cleanup.
    ///
    /// Looping sources are muted rather than stopped, so they resume by themselves once the clock
    /// runs again - stopping them would leave the flamethrower silent after an online soft reset,
    /// which does not rebuild the player rig.
    /// </summary>
    public static void SilenceAll()
    {
        var sources = Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude);
        for (int i = 0; i < sources.Length; i++)
        {
            var src = sources[i];
            if (src == null) continue;

            src.volume = 0f;
            if (!src.loop) src.Stop();
        }
    }

    public static void Play2D(AudioClip clip, float volume = 1f, float pitch = 1f)
    {
        if (clip == null || NetState.Headless) return;
        var go = new GameObject("OneShot2D_" + clip.name);
        if (ProtoArt.DetachedRoot != null) go.transform.SetParent(ProtoArt.DetachedRoot, false);
        var src = go.AddComponent<AudioSource>();
        src.clip = clip;
        src.volume = volume;
        src.pitch = pitch;
        src.spatialBlend = 0f;
        src.Play();
        Object.Destroy(go, clip.length / Mathf.Max(0.05f, pitch) + 0.15f);
    }
}
