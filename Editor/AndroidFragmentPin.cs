using System.IO;
using System.Text.RegularExpressions;

using UnityEditor;

namespace Wagenheimer.NativeSocial.Editor
{
    /// <summary>
    /// Pins androidx.fragment so Play Console stops flagging the transitive 1.1.0 that play-services-basement pulls in. The pin goes
    /// in two places: an External Dependency Manager XML (so every Force Resolve writes it again) and mainTemplate.gradle itself (so it
    /// is in the very next build, before any resolve).
    /// </summary>
    internal static class AndroidFragmentPin
    {
        internal const string Version = "1.8.9";
        internal const string DependenciesXmlPath = "Assets/Editor/NativeSocialAndroidXDependencies.xml";
        private const string Spec = "androidx.fragment:fragment:" + Version;
        private const string ResolverStart = "// Android Resolver Dependencies Start";

        internal static readonly string DependenciesXml =
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
            "<!-- Written by NativeSocial (Setup Audit > androidx.fragment version). Keeps Play Console from flagging androidx.fragment 1.1.0. -->\n" +
            "<dependencies>\n" +
            "  <androidPackages>\n" +
            "    <androidPackage spec=\"" + Spec + "\" />\n" +
            "  </androidPackages>\n" +
            "</dependencies>\n";

        private static readonly Regex Existing = new Regex(@"(implementation\s+['""]androidx\.fragment:fragment:)[0-9]+(?:\.[0-9]+)+(['""])");

        /// <summary>
        /// The template with the fragment pin: an existing androidx.fragment line is moved to <see cref="Version"/>, otherwise the line is
        /// added inside the resolver block (or right after "dependencies {" when there is none). Returns the text unchanged when it has no
        /// dependencies block.
        /// </summary>
        internal static string Apply(string template)
        {
            if (string.IsNullOrEmpty(template)) return template;
            if (Existing.IsMatch(template)) return Existing.Replace(template, "${1}" + Version + "${2}");

            var line = $"    implementation '{Spec}' // {DependenciesXmlPath}";
            var newline = template.Contains("\r\n") ? "\r\n" : "\n";

            var resolver = template.IndexOf(ResolverStart, System.StringComparison.Ordinal);
            if (resolver >= 0)
            {
                var end = template.IndexOf('\n', resolver);
                return end < 0 ? template + newline + line : template.Insert(end + 1, line + newline);
            }

            var deps = Regex.Match(template, @"dependencies\s*\{[^\n]*\n");
            return deps.Success ? template.Insert(deps.Index + deps.Length, line + newline) : template;
        }

        /// <summary>Writes both pins. Returns false when there is no custom mainTemplate.gradle to change.</summary>
        internal static bool ApplyToProject(string mainTemplatePath)
        {
            if (!File.Exists(mainTemplatePath)) return false;

            File.WriteAllText(mainTemplatePath, Apply(File.ReadAllText(mainTemplatePath)));
            Directory.CreateDirectory(Path.GetDirectoryName(DependenciesXmlPath));
            File.WriteAllText(DependenciesXmlPath, DependenciesXml);
            AssetDatabase.Refresh();
            return true;
        }
    }
}
