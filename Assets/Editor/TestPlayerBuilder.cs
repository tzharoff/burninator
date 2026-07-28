using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Desktop player used to drive the multi-process co-op lifecycle tests: one process launched with
/// -server, the others with -connect 127.0.0.1. Three independent processes is the only honest way
/// to exercise slot reuse, disconnect cleanup and the zero-player reset - a single editor cannot be
/// a server and two separate clients at once.
///
/// This is a test instrument. The Linux dedicated-server build for the VPS is a separate, later
/// concern and deliberately not folded in here.
/// </summary>
public static class TestPlayerBuilder
{
    const string OutputDir = "Builds/DesktopTest";
    const string AppName = "Spooders.app";

    [MenuItem("Burninator/Build Desktop Test Player")]
    public static void Build()
    {
        Directory.CreateDirectory(OutputDir);

        var options = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/Burninator.unity" },
            locationPathName = Path.Combine(OutputDir, AppName),
            target = BuildTarget.StandaloneOSX,

            // Development keeps the full log stream, which is the entire point of the exercise.
            options = BuildOptions.Development
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        if (summary.result != BuildResult.Succeeded)
            throw new System.Exception("Desktop test build failed: " + summary.result);

        Debug.Log(string.Format("[Burninator] Desktop test player built: {0} ({1:0.0} MB)",
                                Path.Combine(OutputDir, AppName), summary.totalSize / (1024f * 1024f)));
    }
}
