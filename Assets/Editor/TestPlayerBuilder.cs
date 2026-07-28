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

    /// <summary>
    /// Build for whatever machine is doing the building. Two people on different desktops both need
    /// a player they can actually launch, and hardcoding one target meant the other got a build that
    /// would not run.
    /// </summary>
    static void TargetForHost(out BuildTarget target, out string appName)
    {
#if UNITY_EDITOR_WIN
        target = BuildTarget.StandaloneWindows64;
        appName = "Spooders.exe";
#elif UNITY_EDITOR_OSX
        target = BuildTarget.StandaloneOSX;
        appName = "Spooders.app";
#else
        target = BuildTarget.StandaloneLinux64;
        appName = "Spooders";
#endif
    }

    [MenuItem("Burninator/Build Desktop Test Player")]
    public static void Build()
    {
        Directory.CreateDirectory(OutputDir);
        TargetForHost(out BuildTarget target, out string appName);

        string outputPath = Path.Combine(OutputDir, appName);

        var options = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/Burninator.unity" },
            locationPathName = outputPath,
            target = target,

            // Development keeps the full log stream, which is the entire point of the exercise.
            options = BuildOptions.Development
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        if (summary.result != BuildResult.Succeeded)
            throw new System.Exception("Desktop test build failed: " + summary.result);

        Debug.Log(string.Format("[Burninator] Desktop test player built: {0} ({1:0.0} MB)",
                                outputPath, summary.totalSize / (1024f * 1024f)));
    }
}
