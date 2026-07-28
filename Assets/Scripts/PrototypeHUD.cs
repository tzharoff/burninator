using UnityEngine;

/// <summary>
/// IMGUI HUD. Ugly on purpose - it uses zero assets (no TextMeshPro font, no Canvas prefab)
/// so the prototype has no manual setup steps. Replace wholesale if this ever ships.
/// </summary>
public class PrototypeHUD : MonoBehaviour
{
    [Header("HUD")]
    [Tooltip("Show the debug key reminder in the corner.")]
    public bool showDebugHints = true;

    [Tooltip("Show the countdown to the next egg that will hatch.")]
    public bool showMostUrgentEgg = true;

    [HideInInspector] public PlayerHealth playerHealth;
    [HideInInspector] public FlamethrowerController flamethrower;
    [HideInInspector] public GrenadeThrower grenades;
    [HideInInspector] public GameManager game;

    Texture2D px;
    GUIStyle label, big, huge, small, center;
    bool stylesReady;
    bool scoreEntryPrepared;
    bool scoreSubmitted;
    string scoreInitials = "AAA";

    void Awake()
    {
        px = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        px.SetPixel(0, 0, Color.white);
        px.Apply();
    }

    void OnDestroy() { if (px != null) Destroy(px); }

    void EnsureStyles()
    {
        if (stylesReady) return;
        stylesReady = true;

        label = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold };
        label.normal.textColor = new Color(0.92f, 0.93f, 0.95f);

        small = new GUIStyle(GUI.skin.label) { fontSize = 12 };
        small.normal.textColor = new Color(0.65f, 0.67f, 0.7f);

        big = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter };
        big.normal.textColor = new Color(0.95f, 0.96f, 0.98f);

        huge = new GUIStyle(GUI.skin.label) { fontSize = 42, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter };
        huge.normal.textColor = new Color(1f, 0.55f, 0.2f);

        center = new GUIStyle(GUI.skin.label) { fontSize = 17, alignment = TextAnchor.UpperCenter };
        center.normal.textColor = new Color(0.9f, 0.91f, 0.94f);
    }

    void Rect_(float x, float y, float w, float h, Color c)
    {
        GUI.color = c;
        GUI.DrawTexture(new Rect(x, y, w, h), px);
        GUI.color = Color.white;
    }

    void Bar(float x, float y, float w, float h, float t01, Color fill, string caption, string value)
    {
        Rect_(x - 2, y - 2, w + 4, h + 4, new Color(0f, 0f, 0f, 0.55f));
        Rect_(x, y, w, h, new Color(0.13f, 0.13f, 0.15f, 0.9f));
        Rect_(x, y, w * Mathf.Clamp01(t01), h, fill);
        GUI.Label(new Rect(x + 6, y - 20, 300, 20), caption, label);
        GUI.Label(new Rect(x + w - 74, y - 20, 70, 20), value,
                  new GUIStyle(label) { alignment = TextAnchor.UpperRight });
    }

    void OnGUI()
    {
        EnsureStyles();

        float sw = Screen.width;
        float sh = Screen.height;

        DrawCrosshair(sw, sh);
        DrawDamageVignette(sw, sh);
        DrawBars(sw, sh);
        DrawTopInfo(sw, sh);
        DrawPrompts(sw, sh);

        if (showDebugHints)
            GUI.Label(new Rect(14, sh - 24, 900, 20),
                      "LMB flame   RMB grenade   |   DEBUG  F1 spawn egg   F2 hatch nearest   F3 refill   F4 kill creatures   F5 toggle spawning   Esc cursor",
                      small);

        if (game != null && game.IsOver) DrawEndPanel(sw, sh);
    }

    void DrawCrosshair(float sw, float sh)
    {
        if (game != null && game.IsOver) return;
        float cx = sw * 0.5f, cy = sh * 0.5f;
        bool firing = flamethrower != null && flamethrower.IsFiring;
        Color c = firing ? new Color(1f, 0.6f, 0.2f, 0.95f) : new Color(0.85f, 0.88f, 0.9f, 0.7f);
        float gap = firing ? 9f : 6f;
        float len = 7f, th = 2f;
        Rect_(cx - gap - len, cy - th * 0.5f, len, th, c);
        Rect_(cx + gap, cy - th * 0.5f, len, th, c);
        Rect_(cx - th * 0.5f, cy - gap - len, th, len, c);
        Rect_(cx - th * 0.5f, cy + gap, th, len, c);
        Rect_(cx - 1, cy - 1, 2, 2, c);
    }

    void DrawDamageVignette(float sw, float sh)
    {
        if (playerHealth == null) return;
        float f = playerHealth.DamageFlash;
        float lowHp = 1f - playerHealth.Health01;
        float a = f * 0.35f + Mathf.Max(0f, lowHp - 0.6f) * 0.4f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f));
        if (a <= 0.001f) return;
        Rect_(0, 0, sw, sh, new Color(0.7f, 0.05f, 0.03f, a));
    }

    void DrawBars(float sw, float sh)
    {
        float x = 24f, w = 260f, h = 18f;
        float y = sh - 140f;   // leaves room below for the fuel bar, grenade row and debug hint

        if (playerHealth != null)
        {
            Color hpCol = Color.Lerp(new Color(0.9f, 0.15f, 0.1f), new Color(0.35f, 0.85f, 0.4f), playerHealth.Health01);
            Bar(x, y, w, h, playerHealth.Health01, hpCol, "HEALTH", Mathf.CeilToInt(playerHealth.Health).ToString());
        }

        if (flamethrower != null)
        {
            float fy = y + 40f;
            float f = flamethrower.FuelFraction;
            bool low = f < 0.25f;
            Color fuelCol = low
                ? Color.Lerp(new Color(0.55f, 0.2f, 0.05f), new Color(1f, 0.55f, 0.1f), 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 9f))
                : new Color(1f, 0.62f, 0.15f);
            Bar(x, fy, w, h, f, fuelCol, "FUEL", Mathf.CeilToInt(flamethrower.Fuel).ToString());

            if (flamethrower.IsEmpty)
                GUI.Label(new Rect(x, fy + 22, 400, 20), "TANK DRY - GET TO THE REFILL STATION",
                          new GUIStyle(label) { normal = { textColor = new Color(1f, 0.4f, 0.2f) } });

            DrawGrenadeStatus(x, fy + 44f, w, h);
        }
    }

    /// <summary>
    /// Grenades share the fuel tank, so this renders as a marker ON the fuel bar's scale:
    /// it shows how much of the tank one throw costs and whether you can currently afford it.
    /// </summary>
    void DrawGrenadeStatus(float x, float y, float w, float h)
    {
        if (grenades == null || flamethrower == null) return;

        bool ready = grenades.CanThrow;
        bool broke = !grenades.HasFuelForThrow;
        float cd = grenades.CooldownFraction;

        Color c = broke ? new Color(0.75f, 0.28f, 0.22f)
                        : (ready ? new Color(0.55f, 0.8f, 1f) : new Color(0.45f, 0.5f, 0.58f));

        // Cost pip: a chunk the width of one grenade's fuel cost.
        float costFrac = Mathf.Clamp01(grenades.fuelCostPerThrow / Mathf.Max(1f, flamethrower.fuelCapacity));
        float pipW = w * costFrac;

        Rect_(x - 2, y - 2, pipW + 4, h * 0.5f + 4, new Color(0f, 0f, 0f, 0.5f));
        Rect_(x, y, pipW * (cd < 1f ? cd : 1f), h * 0.5f, c);

        string msg = broke ? "GRENADE - NOT ENOUGH FUEL"
                           : (ready ? "GRENADE  [RIGHT MOUSE]" : "GRENADE  RELOADING");
        GUI.Label(new Rect(x + pipW + 10f, y - 5f, 400f, 20f),
                  msg + "   -" + Mathf.RoundToInt(grenades.fuelCostPerThrow) + " fuel",
                  new GUIStyle(small) { normal = { textColor = c } });
    }

    void DrawTopInfo(float sw, float sh)
    {
        if (game == null) return;

        // Containment timer.
        string timerText;
        Color timerCol = new Color(0.9f, 0.92f, 0.95f);
        if (game.State == GameManager.MatchState.Cleanup)
        {
            timerText = "CLEAR THE REMAINING INFESTATION";
            timerCol = new Color(1f, 0.65f, 0.2f);
        }
        else if (game.State == GameManager.MatchState.Queen)
        {
            var queen = QueenEggController.Instance;
            if (queen == null)
            {
                timerText = "QUEEN SIGNATURE DETECTED";
            }
            else if (queen.HasHatched)
            {
                timerText = "QUEEN HATCHED — EXTERMINATE";
                timerCol = new Color(1f, 0.12f, 0.08f);
            }
            else
            {
                timerText = string.Format("QUEEN HATCHING  {0:0.0}s", queen.TimeToHatch);
                timerCol = queen.TimeToHatch < 15f
                    ? new Color(1f, 0.12f, 0.08f)
                    : new Color(1f, 0.25f, 0.72f);
            }
        }
        else if (game.State == GameManager.MatchState.Transition)
        {
            timerText = string.Format("ZONE CLEAN — DESCENDING IN {0:0}", Mathf.CeilToInt(game.TransitionRemaining));
            timerCol = new Color(0.35f, 1f, 0.65f);
        }
        else
        {
            int t = Mathf.CeilToInt(game.TimeRemaining);
            timerText = string.Format("CONTAINMENT  {0:0}:{1:00}", t / 60, t % 60);
            if (game.TimeRemaining < 30f) timerCol = new Color(1f, 0.75f, 0.25f);
        }

        var s = new GUIStyle(big) { normal = { textColor = timerCol } };
        GUI.Label(new Rect(sw * 0.5f - 300f, 16f, 600f, 40f), timerText, s);

        if (game.State == GameManager.MatchState.Transition) DrawDescentBanner(sw, sh);

        // Right-hand counters.
        float x = sw - 250f, y = 18f;
        Rect_(x - 12, y - 8, 244, 112, new Color(0f, 0f, 0f, 0.4f));
        GUI.Label(new Rect(x, y, 240, 20), "ZONE             " + game.CurrentZone + " / " + game.TotalZones, label);
        GUI.Label(new Rect(x, y + 20, 240, 20), "ACTIVE EGGS      " + EggController.Active.Count, label);
        GUI.Label(new Rect(x, y + 40, 240, 20), "CREATURES        " + CreatureController.Active.Count, label);
        GUI.Label(new Rect(x, y + 60, 240, 20), "EGGS BURNED      " + game.EggsDestroyed, label);
        GUI.Label(new Rect(x, y + 80, 240, 20), "EGGS HATCHED     " + game.EggsHatched, label);

        if (game.State == GameManager.MatchState.Queen && QueenEggController.Instance != null)
        {
            var q = QueenEggController.Instance;
            float qw = 500f;
            float qx = sw * 0.5f - qw * 0.5f;
            float qy = 86f;
            Color qc = q.IsVulnerable || q.HasHatched
                ? new Color(1f, 0.34f, 0.08f)
                : new Color(0.86f, 0.12f, 0.68f);
            Bar(qx, qy, qw, 20f, q.Health01, qc, "QUEEN", Mathf.CeilToInt(q.Health01 * 100f) + "%");
            string objective = q.HasHatched
                ? "SHELL BREACHED — BURN IT DOWN"
                : (q.IsVulnerable ? "SHELL OPEN — ATTACK NOW"
                                  : "DESTROY NURSE EGGS  " + q.NursesRemaining + " REMAIN");
            GUI.Label(new Rect(sw * 0.5f - 260f, qy + 26f, 520f, 24f), objective,
                      new GUIStyle(center) { normal = { textColor = qc }, fontStyle = FontStyle.Bold });
        }

        // Most urgent egg - the single most useful triage readout.
        if (showMostUrgentEgg)
        {
            float best = float.MaxValue;
            for (int i = 0; i < EggController.Active.Count; i++)
            {
                var e = EggController.Active[i];
                if (e == null) continue;
                if (e.TimeToHatch < best) best = e.TimeToHatch;
            }
            if (best < float.MaxValue)
            {
                Color c = best < 4f ? new Color(1f, 0.25f, 0.15f) : (best < 9f ? new Color(1f, 0.75f, 0.2f) : new Color(0.65f, 0.8f, 0.6f));
                GUI.Label(new Rect(sw * 0.5f - 200f, 52f, 400f, 24f),
                          string.Format("NEXT HATCH IN {0:0.0}s", best),
                          new GUIStyle(center) { normal = { textColor = c } });
            }
        }
    }

    /// <summary>
    /// Centre-screen callout for the descent. The timer line on its own was too easy to miss: the
    /// arena is empty at that moment, so nothing else is drawing the eye to tell you what changed.
    /// </summary>
    void DrawDescentBanner(float sw, float sh)
    {
        float p = 1f - Mathf.Clamp01(game.TransitionRemaining / GameManager.TransitionSeconds);

        // Fade in and back out rather than sitting there for the full eight seconds.
        float alpha = Mathf.Clamp01(Mathf.Min(p * 5f, (1f - p) * 5f));
        if (alpha <= 0.01f) return;

        float w = 560f, h = 92f;
        float x = sw * 0.5f - w * 0.5f, y = sh * 0.4f;

        Rect_(x, y, w, h, new Color(0f, 0f, 0f, 0.45f * alpha));

        var title = new GUIStyle(huge)
        {
            alignment = TextAnchor.MiddleCenter,
            normal = { textColor = new Color(0.35f, 1f, 0.65f, alpha) }
        };
        GUI.Label(new Rect(x, y + 8f, w, 44f), "ZONE " + game.CurrentZone + " CLEAR", title);

        var sub = new GUIStyle(label)
        {
            alignment = TextAnchor.MiddleCenter,
            normal = { textColor = new Color(0.82f, 0.95f, 0.88f, alpha) }
        };
        GUI.Label(new Rect(x, y + 52f, w, 28f),
                  "DESCENDING TO ZONE " + (game.CurrentZone + 1) + "   ·   "
                  + Mathf.CeilToInt(game.TransitionRemaining) + "s", sub);
    }

    void DrawPrompts(float sw, float sh)
    {
        if (game != null && game.IsOver) return;
        var st = FuelStation.Instance;
        if (st == null || !st.PlayerInside) return;

        string msg = st.Refilling ? "REFUELLING..." : (flamethrower != null && flamethrower.IsFiring
            ? "STOP FIRING TO REFUEL" : "TANK FULL");
        Color c = st.Refilling ? new Color(0.4f, 1f, 0.6f) : new Color(0.8f, 0.85f, 0.9f);
        GUI.Label(new Rect(sw * 0.5f - 200f, sh * 0.5f + 60f, 400f, 28f), msg,
                  new GUIStyle(center) { normal = { textColor = c }, fontSize = 20 });
    }

    void DrawEndPanel(float sw, float sh)
    {
        bool won = game.State == GameManager.MatchState.Victory;

        if (!scoreEntryPrepared)
        {
            scoreEntryPrepared = true;
            scoreSubmitted = !HighScoreTable.Qualifies(game.Score);
        }

        Rect_(0, 0, sw, sh, new Color(0.02f, 0.02f, 0.03f, 0.82f));

        float w = 620f, h = Mathf.Min(620f, sh - 30f);
        float x = sw * 0.5f - w * 0.5f, y = sh * 0.5f - h * 0.5f;
        Rect_(x, y, w, h, new Color(0.07f, 0.07f, 0.085f, 0.96f));
        Rect_(x, y, w, 4f, won ? new Color(0.4f, 0.9f, 0.5f) : new Color(0.9f, 0.25f, 0.15f));

        var title = new GUIStyle(huge)
        {
            normal = { textColor = won ? new Color(0.5f, 1f, 0.6f) : new Color(1f, 0.35f, 0.2f) }
        };
        GUI.Label(new Rect(x, y + 26f, w, 60f),
                  won ? "INFESTATION CONTAINED" : "INFESTATION OVERRAN THE FACILITY", title);

        float ly = y + 96f;
        Line(x + 60f, ref ly, w - 120f, "SCORE", game.Score.ToString("N0"));
        Line(x + 60f, ref ly, w - 120f, "Eggs destroyed", game.EggsDestroyed.ToString());
        Line(x + 60f, ref ly, w - 120f, "Eggs hatched", game.EggsHatched.ToString());
        Line(x + 60f, ref ly, w - 120f, "Creatures killed", game.CreaturesKilled.ToString() + " / " + game.CreaturesSpawned);
        Line(x + 60f, ref ly, w - 120f, "Perfect Queens", game.PerfectQueenContainments.ToString());

        if (!scoreSubmitted)
        {
            GUI.Label(new Rect(x + 60f, ly + 4f, 230f, 28f), "NEW HIGH SCORE — INITIALS", label);
            GUI.SetNextControlName("ArcadeInitials");
            scoreInitials = GUI.TextField(new Rect(x + 305f, ly, 90f, 30f), scoreInitials, 3,
                                          new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, fontSize = 20 });
            scoreInitials = (scoreInitials ?? "").ToUpperInvariant();
            if (GUI.Button(new Rect(x + 410f, ly, 145f, 30f), "ENTER SCORE"))
            {
                HighScoreTable.Submit(scoreInitials, game.Score, game.CurrentZone);
                FirebaseHighScoreTable.Submit(scoreInitials, game.Score, game.CurrentZone);
                scoreSubmitted = true;
            }
            GUI.FocusControl("ArcadeInitials");
            ly += 42f;
        }

        DrawHighScores(x + 60f, ly, w - 120f);

        GUI.Label(new Rect(x, y + h - 36f, w, 26f), "Press  R  to restart",
                  new GUIStyle(center) { fontSize = 20, normal = { textColor = new Color(1f, 0.8f, 0.35f) } });
    }

    void DrawHighScores(float x, float y, float w)
    {
        GUI.Label(new Rect(x, y, w, 24f), FirebaseHighScoreTable.Status, label);
        y += 24f;
        var entries = FirebaseHighScoreTable.HasGlobalScores
            ? FirebaseHighScoreTable.Entries
            : HighScoreTable.Load();
        if (entries.Count == 0)
        {
            GUI.Label(new Rect(x, y, w, 22f), "No scores recorded yet.", small);
            return;
        }

        int shown = Mathf.Min(10, entries.Count);
        for (int i = 0; i < shown; i++)
        {
            var e = entries[i];
            string row = string.Format("{0,2}.   {1}        {2,8:N0}        ZONE {3}",
                                       i + 1, e.initials, e.score, e.zone);
            GUI.Label(new Rect(x, y + i * 20f, w, 20f), row, small);
        }
    }

    void Line(float x, ref float y, float w, string k, string v)
    {
        GUI.Label(new Rect(x, y, w * 0.6f, 24f), k, label);
        GUI.Label(new Rect(x, y, w, 24f), v, new GUIStyle(label) { alignment = TextAnchor.UpperRight });
        y += 26f;
    }
}
