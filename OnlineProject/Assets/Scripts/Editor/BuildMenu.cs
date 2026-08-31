using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildMenu
{
    const BuildTarget DefaultEditorTarget = BuildTarget.StandaloneWindows64;
    const StandaloneBuildSubtarget DefaultEditorSubtarget = StandaloneBuildSubtarget.Player;

    static string ProjectName => MakeSafeFileName(PlayerSettings.productName);
    static string ClientName => ProjectName;
    static string ServerName => $"{ProjectName}Server";

    [MenuItem("Build/Client")]
    public static void BuildClient()
    {
        BuildClientWindows();
    }

    [MenuItem("Build/Client Windows")]
    public static void BuildClientWindows()
    {
        BuildClient(
            BuildTarget.StandaloneWindows64,
            "Windows",
            ClientName + ".exe");
    }

    [MenuItem("Build/Client Linux")]
    public static void BuildClientLinux()
    {
        BuildClient(
            BuildTarget.StandaloneLinux64,
            "Linux",
            ClientName + ".x86_64");
    }

    [MenuItem("Build/Server Windows")]
    public static void BuildServerWindows()
    {
        BuildServer(
            BuildTarget.StandaloneWindows64,
            "Windows",
            ServerName + ".exe");
    }

    [MenuItem("Build/Server Linux")]
    public static void BuildServerLinux()
    {
        BuildServer(
            BuildTarget.StandaloneLinux64,
            "Linux",
            ServerName + ".x86_64");
    }

    [MenuItem("Build/Client and Server Windows")]
    public static void BuildClientAndServerWindows()
    {
        BuildClientWindows();
        BuildServerWindows();
    }

    [MenuItem("Build/Client and Server Linux")]
    public static void BuildClientAndServerLinux()
    {
        BuildClientLinux();
        BuildServerLinux();
    }

    static void BuildClient(
        BuildTarget target,
        string platformFolder,
        string executableName)
    {
        BuildPlayer(
            target,
            StandaloneBuildSubtarget.Player,
            Path.Combine("Builds", platformFolder, "Client", executableName));
    }

    static void BuildServer(
        BuildTarget target,
        string platformFolder,
        string executableName)
    {
        try
        {
            BuildPlayer(
                target,
                StandaloneBuildSubtarget.Server,
                Path.Combine("Builds", platformFolder, "Server", executableName));
        }
        finally
        {
            // Restore even when the server build fails or is cancelled. This
            // removes UNITY_SERVER from normal Editor play mode.
            RestoreEditorToWindowsPlayer();
        }
    }

    static BuildReport BuildPlayer(
        BuildTarget target,
        StandaloneBuildSubtarget subtarget,
        string relativePath)
    {
        string[] scenes = GetEnabledScenes();
        PrepareBuildTarget(target, subtarget);

        string projectRoot = Directory.GetParent(Application.dataPath)?.FullName
            ?? throw new InvalidOperationException("Could not determine the Unity project directory.");
        string outputPath = Path.GetFullPath(Path.Combine(projectRoot, relativePath));
        string outputDirectory = Path.GetDirectoryName(outputPath)
            ?? throw new InvalidOperationException($"Invalid build output path: {outputPath}");

        Directory.CreateDirectory(outputDirectory);
        AssetDatabase.SaveAssets();

        BuildPlayerOptions options = new()
        {
            scenes = scenes,
            locationPathName = outputPath,
            target = target,
            subtarget = (int)subtarget,
            options = BuildOptions.None
        };

        Debug.Log($"Starting {subtarget} build for {target}: {outputPath}");
        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        if (summary.result != BuildResult.Succeeded)
        {
            throw new InvalidOperationException(
                $"Build {summary.result}: {summary.totalErrors} errors, " +
                $"{summary.totalWarnings} warnings. Output: {outputPath}");
        }

        Debug.Log(
            $"Build succeeded in {summary.totalTime:g}. " +
            $"Size: {EditorUtility.FormatBytes((long)summary.totalSize)}. " +
            $"Output: {outputPath}");
        return report;
    }

    static string[] GetEnabledScenes()
    {
        string[] scenes = EditorBuildSettings.scenes
            .Where(scene => scene.enabled && !string.IsNullOrWhiteSpace(scene.path))
            .Select(scene => scene.path)
            .ToArray();

        if (scenes.Length == 0)
            throw new InvalidOperationException("No enabled scenes found in Build Settings.");

        string missingScene = scenes.FirstOrDefault(
            scene => AssetDatabase.LoadAssetAtPath<SceneAsset>(scene) == null);
        if (missingScene != null)
            throw new FileNotFoundException($"Build scene was not found: {missingScene}");

        return scenes;
    }

    static void PrepareBuildTarget(
        BuildTarget target,
        StandaloneBuildSubtarget subtarget)
    {
        BuildTargetGroup group = BuildPipeline.GetBuildTargetGroup(target);
        if (!BuildPipeline.IsBuildTargetSupported(group, target))
            throw new InvalidOperationException(
                $"Build support for {target} is not installed in this Unity Editor.");

        if (EditorUserBuildSettings.activeBuildTarget != target &&
            !EditorUserBuildSettings.SwitchActiveBuildTarget(group, target))
        {
            throw new InvalidOperationException($"Could not switch the active build target to {target}.");
        }

        EditorUserBuildSettings.standaloneBuildSubtarget = subtarget;
    }

    static void RestoreEditorToWindowsPlayer()
    {
        try
        {
            BuildTargetGroup group = BuildTargetGroup.Standalone;
            if (EditorUserBuildSettings.activeBuildTarget != DefaultEditorTarget &&
                !EditorUserBuildSettings.SwitchActiveBuildTarget(group, DefaultEditorTarget))
            {
                Debug.LogError(
                    $"Server build finished, but Unity could not return to {DefaultEditorTarget}.");
                return;
            }

            EditorUserBuildSettings.standaloneBuildSubtarget = DefaultEditorSubtarget;
            Debug.Log("Editor restored to Windows Standalone / Player.");
        }
        catch (Exception exception)
        {
            // Do not hide the original build exception if restoration also fails.
            Debug.LogException(exception);
        }
    }

    static string MakeSafeFileName(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "Game";

        char[] invalidCharacters = Path.GetInvalidFileNameChars();
        string safeName = new(value
            .Trim()
            .Select(character => invalidCharacters.Contains(character) ? '_' : character)
            .ToArray());
        return string.IsNullOrWhiteSpace(safeName) ? "Game" : safeName;
    }
}
