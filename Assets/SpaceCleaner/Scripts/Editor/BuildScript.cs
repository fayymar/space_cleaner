using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using SpaceCleaner.Gameplay;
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
                Art.V24InteriorMaterials.Build(); // idempotent: the hall needs them in Resources
                Art.ArtLibraryBuilder.EnsureRoles(Gameplay.V2.V2ViewModelHost.GravitonRole, Gameplay.V2.V2ViewModelHost.PhaseRole);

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

                CheckCredits();
                Debug.Log("[SpaceCleaner] Building Windows x64 to " + output + " with scenes: " + string.Join(", ", scenes));
                BuildReport report;
                string parked = ParkEvaluationOnlyAssets();
                try
                {
                    report = BuildPipeline.BuildPlayer(options);
                }
                finally
                {
                    UnparkEvaluationOnlyAssets(parked);
                }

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

        public const string OverlayAssetPath = "Assets/SpaceCleaner/Art/External/Resources/SpaceCleanerExternalArt.asset";

        /// <summary>
        /// Local evaluation set of the External Assets pilot (includes NASA models cleared for evaluation only). It lives in
        /// a Resources folder for the QA capture, so it is moved out for the duration of a player build and never ships.
        /// </summary>
        public const string PilotAssetPath = "Assets/SpaceCleaner/Art/External/Resources/SpaceCleanerExternalPilot.asset";
        public const string PilotParkFolder = "Assets/SpaceCleaner/Art/External/PilotNotShipped";

        /// <summary>CC BY: every model source the overlay ships must have a line in Resources/Credits.txt.</summary>
        public static void CheckCredits()
        {
            var overlay = AssetDatabase.LoadAssetAtPath<ExternalArtOverlay>(OverlayAssetPath);
            var text = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/SpaceCleaner/Resources/Credits.txt");
            var catalog = CreditsCatalog.Parse(text != null ? text.text : string.Empty);
            var missing = CreditsCatalog.MissingFor(overlay, catalog);
            if (missing.Count > 0)
            {
                throw new InvalidOperationException("Credits.txt has no attribution for overlay sources: " + string.Join(", ", missing) +
                                                    ". Add them before building (CC BY requires credits).");
            }

            Debug.Log("[SpaceCleaner] Credits check: " + CreditsCatalog.SourcesOf(overlay).Count + " overlay sources, all credited.");
        }

        private static string ParkEvaluationOnlyAssets()
        {
            if (AssetDatabase.LoadMainAssetAtPath(PilotAssetPath) == null)
            {
                return null;
            }

            if (!AssetDatabase.IsValidFolder(PilotParkFolder))
            {
                AssetDatabase.CreateFolder("Assets/SpaceCleaner/Art/External", "PilotNotShipped");
            }

            string to = PilotParkFolder + "/SpaceCleanerExternalPilot.asset";
            string err = AssetDatabase.MoveAsset(PilotAssetPath, to);
            if (!string.IsNullOrEmpty(err))
            {
                throw new InvalidOperationException("Could not keep the evaluation-only pilot set out of the build: " + err);
            }

            Debug.Log("[SpaceCleaner] Evaluation-only pilot set moved out of Resources for this build.");
            return to;
        }

        private static void UnparkEvaluationOnlyAssets(string parked)
        {
            if (parked == null)
            {
                return;
            }

            string err = AssetDatabase.MoveAsset(parked, PilotAssetPath);
            if (!string.IsNullOrEmpty(err))
            {
                Debug.LogError("[SpaceCleaner] Pilot set stayed in " + parked + ": " + err);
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
