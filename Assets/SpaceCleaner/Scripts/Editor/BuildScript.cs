using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SpaceCleaner.EditorTools
{
    /// <summary>
    /// Windows x64 build. Runs the (idempotent) prototype generator first, so a fresh checkout
    /// builds without opening the Editor.
    ///
    /// Command line:
    /// <c>Unity -batchmode -nographics -quit -projectPath . -buildTarget StandaloneWindows64
    /// -executeMethod SpaceCleaner.EditorTools.BuildScript.BuildWindows64 -logFile build.log</c>
    /// Optional: <c>-customBuildPath Builds/Windows64/SpaceCleaner.exe</c>, <c>-development</c>.
    /// GameCI passes <c>-customBuildPath</c> itself.
    /// </summary>
    public static class BuildScript
    {
        public const string DefaultOutput = "Builds/Windows64/SpaceCleaner.exe";

        /// <summary>M14.1: the owner's test build (QA panel on F9, its own saves); never the player build.</summary>
        public const string QaOutput = "Builds/Windows64_QA/SpaceCleaner.exe";

        public static void BuildWindows64() => Build(DefaultOutput, null);

        /// <summary>
        /// The QA build: same game plus the QA panel (scripting define SC_QA). The player build does not contain the QA
        /// code at all. Command line: <c>-executeMethod SpaceCleaner.EditorTools.BuildScript.BuildWindows64QA</c>.
        /// </summary>
        public static void BuildWindows64QA() => Build(QaOutput, new[] { "SC_QA" });

        private static void Build(string defaultOutput, string[] defines)
        {
            int exitCode = 1;
            try
            {
                var genReport = PrototypeSceneGenerator.Generate(new GeneratorOptions());
                Debug.Log(genReport.ToString());

                string[] args = Environment.GetCommandLineArgs();
                string output = ArgValue(args, "-customBuildPath") ?? defaultOutput;
                if (!output.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    output = Path.Combine(output, "SpaceCleaner.exe");
                }

                var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
                if (scenes.Length == 0)
                {
                    throw new InvalidOperationException("No scenes enabled in the build list.");
                }

                var options = new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = output,
                    target = BuildTarget.StandaloneWindows64,
                    targetGroup = BuildTargetGroup.Standalone,
                    options = args.Contains("-development") ? BuildOptions.Development : BuildOptions.None,
                    extraScriptingDefines = defines,
                };

                Debug.Log("[SpaceCleaner] Building Windows x64 to " + output + " with scenes: " + string.Join(", ", scenes));
                BuildReport report = BuildPipeline.BuildPlayer(options);
                var summary = report.summary;
                Debug.Log($"[SpaceCleaner] Build result: {summary.result}, size {summary.totalSize} bytes, errors {summary.totalErrors}, time {summary.totalTime}");
                exitCode = summary.result == BuildResult.Succeeded ? 0 : 1;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                exitCode = 1;
            }

            if (Application.isBatchMode)
            {
                EditorApplication.Exit(exitCode);
            }
            else if (exitCode == 0)
            {
                EditorUtility.DisplayDialog("Space Cleaner", "Сборка Windows x64 готова.", "OK");
            }
            else
            {
                EditorUtility.DisplayDialog("Space Cleaner", "Сборка не удалась. Подробности в Console.", "OK");
            }
        }

        private static string ArgValue(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.Ordinal))
                {
                    return args[i + 1];
                }
            }

            return null;
        }
    }
}
