using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Linux dedicated server for the VPS.
///
/// This is NOT the same thing as a headless desktop build. The Server subtarget selects Unity's
/// dedicated-server player, which strips the graphics, audio and input subsystems outright rather
/// than merely leaving them idle, and - the part that matters to us - defines UNITY_SERVER. That
/// define is what NetworkBootstrap keys off to start listening without being handed -server:
///
///     #if UNITY_SERVER
///         IsDedicatedServer = true;
///
/// So a player built here needs no launch flag to be a server, while a desktop build launched with
/// -server behaves identically. Both paths are supported deliberately: the flag keeps the local
/// two-process test loop working without a Linux toolchain.
///
/// Requires the "Linux Dedicated Server Build Support" module in Unity Hub.
/// </summary>
public static class ServerBuilder
{
    const string OutputDir = "Builds/LinuxServer";
    const string AppName = "SpoodersServer";

    [MenuItem("Burninator/Build Linux Dedicated Server")]
    public static void Build()
    {
        Directory.CreateDirectory(OutputDir);

        string outputPath = Path.Combine(OutputDir, AppName);

        // IL2CPP would be the choice for a shipping server, but it needs a cross-compile toolchain
        // that is not installed by default and fails late and confusingly when it is missing. Mono
        // builds from a Windows machine with nothing extra, which is what this project needs today.
        var namedTarget = NamedBuildTarget.Server;
        var previousBackend = PlayerSettings.GetScriptingBackend(namedTarget);
        PlayerSettings.SetScriptingBackend(namedTarget, ScriptingImplementation.Mono2x);

        try
        {
            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Burninator.unity" },
                locationPathName = outputPath,
                target = BuildTarget.StandaloneLinux64,

                // The subtarget is the whole point - without it this is just a Linux desktop player
                // that happens to run headless, and UNITY_SERVER is never defined.
                subtarget = (int)StandaloneBuildSubtarget.Server,

                // Development keeps the full log stream. A server you cannot read is a server you
                // cannot debug, and this one runs where nobody is watching the screen.
                options = BuildOptions.Development
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            if (summary.result != BuildResult.Succeeded)
                throw new System.Exception("Linux server build failed: " + summary.result);

            Debug.Log(string.Format("[Burninator] Linux dedicated server built: {0} ({1:0.0} MB)\n"
                                  + "Copy the whole {2} folder to the VPS, chmod +x {3}, then run it.",
                                    outputPath, summary.totalSize / (1024f * 1024f),
                                    OutputDir, AppName));
        }
        finally
        {
            // Leaving the backend switched would silently change the next build someone makes.
            PlayerSettings.SetScriptingBackend(namedTarget, previousBackend);
        }
    }
}
