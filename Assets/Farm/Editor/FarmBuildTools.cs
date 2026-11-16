using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace GridFarm
{
    public static class FarmBuildTools
    {
        const string ScenePath = "Assets/Scenes/FarmScene.unity";
        const string OutputPath = "Builds/Deulnyeok Farm/Deulnyeok Farm.exe";

        [MenuItem("Grid Farm/Build Windows Player")]
        public static void BuildWindows()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                throw new InvalidOperationException("Build the farm scene before making the Windows player.");

            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/MAIN.unity", ScenePath },
                locationPathName = OutputPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            BuildSummary result = BuildPipeline.BuildPlayer(options).summary;
            if (result.result != BuildResult.Succeeded)
                throw new InvalidOperationException($"Farm build {result.result}: {result.totalErrors} errors.");
            Debug.Log($"Windows player ready: {result.outputPath} ({result.totalSize / 1048576f:F1} MB).");
        }
    }
}
