#if !WAGENHEIMER_NATIVESOCIAL_NO_GAMECENTER
using System.Diagnostics;
using System.IO;
using System.Linq;

using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

using Debug = UnityEngine.Debug;

namespace Wagenheimer.NativeSocial.Editor
{
    /// <summary>
    /// Compiles the Game Center bridge into the macOS app (<c>Contents/PlugIns</c>). It runs on the Mac that builds,
    /// before the app is signed, so the package ships no binary.
    /// </summary>
    public sealed class GameCenterMacPluginBuildStep : IPostprocessBuildWithReport
    {
        private const string SourcePath = "Runtime/Plugins/Apple/NativeSocialGameKit.mm";
        private const string LibraryName = "NativeSocialGameKit.dylib";

        public int callbackOrder => 10002;

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.StandaloneOSX) return;

#if WAGENHEIMER_NATIVESOCIAL_STEAM
            // A Steam build uses the Steam backend: no Game Center code, so no bridge either.
            var defines = PlayerSettings.GetScriptingDefineSymbols(UnityEditor.Build.NamedBuildTarget.Standalone);
            if (!defines.Split(';').Contains("DISABLESTEAMWORKS")) return;
#endif

            var app = report.summary.outputPath;
            if (!app.EndsWith(".app") || !Directory.Exists(app))
            {
                Debug.LogWarning("[NativeSocial] Game Center bridge not added: the macOS build output is not an .app (" + app + ").");
                return;
            }

#if UNITY_EDITOR_OSX
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(GameCenterMacPluginBuildStep).Assembly);
            var source = Path.GetFullPath(Path.Combine(package.resolvedPath, SourcePath));
            var plugins = Path.Combine(Path.GetFullPath(app), "Contents", "PlugIns");
            Directory.CreateDirectory(plugins);

            var arguments = "clang++ -dynamiclib -arch x86_64 -arch arm64 -mmacosx-version-min=11.0 -fobjc-arc " +
                            "-framework Foundation -framework AppKit -framework GameKit " +
                            $"-o \"{Path.Combine(plugins, LibraryName)}\" \"{source}\"";

            using var process = Process.Start(new ProcessStartInfo("/usr/bin/xcrun", arguments)
            {
                UseShellExecute = false,
                RedirectStandardError = true
            });
            var errors = process.StandardError.ReadToEnd();
            process.WaitForExit();

            if (process.ExitCode != 0)
                throw new BuildFailedException("[NativeSocial] Could not compile the macOS Game Center bridge:\n" + errors);

            Debug.Log("[NativeSocial] Game Center bridge added to " + plugins);
#else
            Debug.LogWarning("[NativeSocial] Game Center bridge not added: it is compiled with Xcode, so build the Mac player on a Mac.");
#endif
        }
    }
}
#endif
