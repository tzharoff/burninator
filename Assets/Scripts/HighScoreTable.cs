using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Small arcade leaderboard persisted locally (browser IndexedDB through PlayerPrefs).</summary>
public static class HighScoreTable
{
    [Serializable]
    public class Entry
    {
        public string initials;
        public int score;
        public int zone;
    }

    [Serializable]
    class SaveData { public List<Entry> entries = new List<Entry>(); }

    const string SaveKey = "Burninator.HighScores.v1";
    const int MaxEntries = 10;

    public static List<Entry> Load()
    {
        string json = PlayerPrefs.GetString(SaveKey, "");
        if (string.IsNullOrEmpty(json)) return new List<Entry>();

        try
        {
            var data = JsonUtility.FromJson<SaveData>(json);
            return data != null && data.entries != null ? data.entries : new List<Entry>();
        }
        catch
        {
            return new List<Entry>();
        }
    }

    public static bool Qualifies(int score)
    {
        var entries = Load();
        return entries.Count < MaxEntries || score > entries[entries.Count - 1].score;
    }

    public static void Submit(string initials, int score, int zone)
    {
        var entries = Load();
        entries.Add(new Entry
        {
            initials = Sanitize(initials),
            score = Mathf.Max(0, score),
            zone = Mathf.Max(1, zone)
        });
        entries.Sort((a, b) => b.score.CompareTo(a.score));
        if (entries.Count > MaxEntries) entries.RemoveRange(MaxEntries, entries.Count - MaxEntries);

        PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(new SaveData { entries = entries }));
        PlayerPrefs.Save();
    }

    public static string Sanitize(string value)
    {
        value = (value ?? "").ToUpperInvariant();
        string clean = "";
        for (int i = 0; i < value.Length && clean.Length < 3; i++)
            if (value[i] >= 'A' && value[i] <= 'Z') clean += value[i];
        return clean.PadRight(3, 'A');
    }
}
