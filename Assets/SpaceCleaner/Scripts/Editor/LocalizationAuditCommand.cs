using System.IO;
using SpaceCleaner.Gameplay;
using UnityEditor;
using UnityEngine;

namespace SpaceCleaner.EditorTools
{
    /// <summary>
    /// Batch / menu entry of the localization audit: writes a markdown report.
    /// <c>Unity -batchmode -quit -executeMethod SpaceCleaner.EditorTools.LocalizationAuditCommand.RunFromCommandLine -auditOut path.md</c>
    /// </summary>
    public static class LocalizationAuditCommand
    {
        public const string FontPath = "Assets/SpaceCleaner/Art/Fonts/Play-Regular.ttf";
        public const string BoldFontPath = "Assets/SpaceCleaner/Art/Fonts/Play-Bold.ttf";

        [MenuItem("Space Cleaner/QA/Localization audit")]
        public static void RunFromMenu()
        {
            string path = Run("Temp/localization_audit.md");
            EditorUtility.RevealInFinder(path);
        }

        public static void RunFromCommandLine()
        {
            string output = "Temp/localization_audit.md";
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-auditOut")
                {
                    output = args[i + 1];
                }
            }

            Run(output);
        }

        public static string Run(string output)
        {
            GameSettings.UseInMemoryDefaults(true);
            try
            {
                var font = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
                var entries = LocalizationAudit.Collect();
                var issues = LocalizationAudit.Check(entries, font);
                string report = LocalizationAudit.Report(entries, issues);
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)) ?? ".");
                File.WriteAllText(output, report);
                Debug.Log("[LocalizationAudit] " + entries.Count + " keys, " + issues.Count + " issues → " + output);
                return output;
            }
            finally
            {
                GameSettings.UseInMemoryDefaults(false);
            }
        }
    }
}
