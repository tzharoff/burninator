using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>Reproducible browser build: menu item locally, static entry point in batch mode.</summary>
public static class WebGLBuilder
{
    const string OutputPath = "Builds/WebGL";

    [MenuItem("Burninator/Build WebGL")]
    public static void Build()
    {
        Directory.CreateDirectory(OutputPath);
        bool development = System.Environment.GetEnvironmentVariable("SPOODERS_DEVELOPMENT_BUILD") == "1";

        PlayerSettings.productName = "SPOODERS";
        PlayerSettings.runInBackground = true;
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;

        var options = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/Burninator.unity" },
            locationPathName = OutputPath,
            target = BuildTarget.WebGL,
            options = development ? BuildOptions.Development : BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;
        if (summary.result != BuildResult.Succeeded)
            throw new System.Exception("WebGL build failed: " + summary.result);

        AddCacheBuster();
        Debug.Log(string.Format("[Burninator] WebGL build complete: {0} ({1:0.0} MB)",
                                OutputPath, summary.totalSize / (1024f * 1024f)));
    }

    static void AddCacheBuster()
    {
        string indexPath = Path.Combine(OutputPath, "index.html");
        string html = File.ReadAllText(indexPath);
        string version = System.DateTime.UtcNow.Ticks.ToString();
        html = html.Replace(".unityweb\"", ".unityweb?v=" + version + "\"");
        html = html.Replace(".loader.js\"", ".loader.js?v=" + version + "\"");
        File.WriteAllText(indexPath, html);
    }
}
