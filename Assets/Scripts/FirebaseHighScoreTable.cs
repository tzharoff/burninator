using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Free-tier global arcade board over Firebase Realtime Database REST.
/// Writes are append-only and server rules validate the payload; local scores remain the fallback.
/// </summary>
public class FirebaseHighScoreTable : MonoBehaviour
{
    const string ScoresUrl = "https://spider-board-default-rtdb.firebaseio.com/scores.json";
    static readonly Regex EntryPattern = new Regex("\"[^\"]+\"\\s*:\\s*(\\{[^{}]*\\})");

    public static readonly List<HighScoreTable.Entry> Entries = new List<HighScoreTable.Entry>();
    public static string Status { get; private set; } = "CONNECTING...";
    public static bool HasGlobalScores { get; private set; }

    static FirebaseHighScoreTable instance;
    bool refreshing;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void EnsureExists()
    {
        if (instance != null) return;
        var go = new GameObject("FirebaseHighScoreTable");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<FirebaseHighScoreTable>();
    }

    void Start() => Refresh();

    public static void Refresh()
    {
        if (instance != null && !instance.refreshing)
            instance.StartCoroutine(instance.RefreshRoutine());
    }

    public static void Submit(string initials, int score, int zone)
    {
        if (instance != null)
            instance.StartCoroutine(instance.SubmitRoutine(HighScoreTable.Sanitize(initials), score, zone));
    }

    IEnumerator RefreshRoutine()
    {
        refreshing = true;
        Status = "LOADING GLOBAL SCORES...";
        string query = "?orderBy=%22score%22&limitToLast=10";

        using (var request = UnityWebRequest.Get(ScoresUrl + query))
        {
            request.timeout = 10;
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                HasGlobalScores = false;
                Status = "GLOBAL BOARD OFFLINE — SHOWING LOCAL";
            }
            else
            {
                ParseEntries(request.downloadHandler.text);
                HasGlobalScores = true;
                Status = Entries.Count == 0 ? "GLOBAL BOARD IS EMPTY" : "GLOBAL TOP 10";
            }
        }
        refreshing = false;
    }

    IEnumerator SubmitRoutine(string initials, int score, int zone)
    {
        Status = "UPLOADING SCORE...";
        string json = string.Format(
            "{{\"initials\":\"{0}\",\"score\":{1},\"zone\":{2},\"timestamp\":{{\".sv\":\"timestamp\"}}}}",
            initials, Mathf.Clamp(score, 0, 2000000), Mathf.Clamp(zone, 1, 99));
        byte[] body = Encoding.UTF8.GetBytes(json);

        using (var request = new UnityWebRequest(ScoresUrl, "POST"))
        {
            request.uploadHandler = new UploadHandlerRaw(body);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.timeout = 10;
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                HasGlobalScores = false;
                Status = "UPLOAD FAILED — SCORE SAVED LOCALLY";
                yield break;
            }
        }

        yield return RefreshRoutine();
    }

    static void ParseEntries(string json)
    {
        Entries.Clear();
        if (string.IsNullOrEmpty(json) || json == "null") return;

        MatchCollection matches = EntryPattern.Matches(json);
        for (int i = 0; i < matches.Count; i++)
        {
            try
            {
                var wire = JsonUtility.FromJson<WireEntry>(matches[i].Groups[1].Value);
                if (wire == null || string.IsNullOrEmpty(wire.initials)) continue;
                Entries.Add(new HighScoreTable.Entry
                {
                    initials = HighScoreTable.Sanitize(wire.initials),
                    score = wire.score,
                    zone = wire.zone
                });
            }
            catch { }
        }
        Entries.Sort((a, b) => b.score.CompareTo(a.score));
        if (Entries.Count > 10) Entries.RemoveRange(10, Entries.Count - 10);
    }

    [System.Serializable]
    class WireEntry
    {
        public string initials;
        public int score;
        public int zone;
        public long timestamp;
    }
}
