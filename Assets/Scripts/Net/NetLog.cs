using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Timestamped connection log, mirrored to the Unity console AND kept in memory so it can be drawn
/// on screen. The on-screen copy matters: the person who cannot connect is usually running a BUILD,
/// where there is no console to look at.
///
/// Press F9 in game to toggle the overlay. It also appears automatically while connecting or after
/// a failure.
/// </summary>
public static class NetLog
{
    public enum Level { Info, Warn, Error }

    public struct Entry
    {
        public float time;
        public Level level;
        public string message;
    }

    const int MaxEntries = 120;

    static readonly List<Entry> entries = new List<Entry>();
    static float startTime = -1f;

    public static IReadOnlyList<Entry> Entries => entries;

    public static void Reset()
    {
        entries.Clear();
        startTime = Time.realtimeSinceStartup;
    }

    public static void Info(string msg) => Add(Level.Info, msg);
    public static void Warn(string msg) => Add(Level.Warn, msg);
    public static void Error(string msg) => Add(Level.Error, msg);

    static void Add(Level level, string msg)
    {
        if (startTime < 0f) startTime = Time.realtimeSinceStartup;
        float t = Time.realtimeSinceStartup - startTime;

        entries.Add(new Entry { time = t, level = level, message = msg });
        if (entries.Count > MaxEntries) entries.RemoveAt(0);

        string line = string.Format("[Burninator {0:0.00}s] {1}", t, msg);
        switch (level)
        {
            case Level.Warn: Debug.LogWarning(line); break;
            case Level.Error: Debug.LogError(line); break;
            default: Debug.Log(line); break;
        }
    }

    /// <summary>Whole log as text, for the "Copy log" button.</summary>
    public static string Dump()
    {
        var sb = new StringBuilder();
        sb.AppendLine("--- Burninator connection log ---");
        sb.AppendLine("Unity " + Application.unityVersion + "   platform " + Application.platform);
        sb.AppendLine("build " + (Application.isEditor ? "EDITOR" : "PLAYER"));
        sb.AppendLine();

        foreach (var e in entries)
            sb.AppendLine(string.Format("{0,7:0.00}s  {1,-5}  {2}", e.time, e.level, e.message));

        return sb.ToString();
    }

    public static Color ColorFor(Level level)
    {
        switch (level)
        {
            case Level.Warn: return new Color(1f, 0.75f, 0.3f);
            case Level.Error: return new Color(1f, 0.45f, 0.35f);
            default: return new Color(0.72f, 0.78f, 0.85f);
        }
    }
}
