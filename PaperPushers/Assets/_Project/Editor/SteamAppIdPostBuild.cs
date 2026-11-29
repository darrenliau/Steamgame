using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PaperPushers.EditorTools
{
    /// <summary>
    /// Copies steam_appid.txt next to the built executable so test builds can start Steam
    /// without being launched from the Steam client.
    /// Done for the Spacewar test app (480) or any Development build. Release builds uploaded
    /// to Steam don't need it (Steam provides the app id when it launches the game).
    /// </summary>
    public class SteamAppIdPostBuild : IPostprocessBuildWithReport
    {
        public int callbackOrder => 100;

        public void OnPostprocessBuild(BuildReport report)
        {
            BuildTarget target = report.summary.platform;
            if (target != BuildTarget.StandaloneWindows64 && target != BuildTarget.StandaloneWindows &&
                target != BuildTarget.StandaloneLinux64 && target != BuildTarget.StandaloneOSX)
                return;

            string source = Path.Combine(Directory.GetCurrentDirectory(), "steam_appid.txt");
            if (!File.Exists(source))
            {
                Debug.LogWarning("[Build] steam_appid.txt not found in the project root — Steam won't start in this build unless launched through Steam.");
                return;
            }

            string appId = File.ReadAllText(source).Trim();
            bool development = (report.summary.options & BuildOptions.Development) != 0;
            if (appId != "480" && !development)
                return;

            string outputDir = Path.GetDirectoryName(report.summary.outputPath);
            if (string.IsNullOrEmpty(outputDir))
                return;

            string destination = Path.Combine(outputDir, "steam_appid.txt");
            File.Copy(source, destination, overwrite: true);
            Debug.Log($"[Build] Copied steam_appid.txt ({appId}) to {destination}");
        }
    }
}
