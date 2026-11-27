using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// One-click Quest build to a fixed path in the project root, no save dialog.
public static class QuestBuild
{
    private const string OutputPath = "CPRTest2.apk";

    [MenuItem("Build/Build Quest APK")]
    public static void Build()
    {
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        var report = BuildPipeline.BuildPlayer(scenes, OutputPath, BuildTarget.Android, BuildOptions.None);
        Debug.Log($"Quest build {report.summary.result}: {report.summary.outputPath} " +
                  $"({report.summary.totalSize / (1024 * 1024)} MB, {report.summary.totalErrors} errors)");
    }
}
