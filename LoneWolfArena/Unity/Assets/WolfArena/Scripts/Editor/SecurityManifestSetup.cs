// The sp-secure lane: Assets/WolfArena/Scripts/Editor/SecurityManifestSetup.cs. What keeps the player's data on the phone
// and the game's traffic encrypted, in the Gradle project every Android build generates (after core's
// AndroidManifestSetup, callbackOrder 0, and the lan lane's LanManifestSetup, 1, on the same manifests):
//   - no backup and no transfer of the app's files to another phone: allowBackup="false" (AndroidManifestSetup) stops
//     the cloud backup, but an app that targets Android 12 or later is still copied to a new phone by a device-to-device
//     transfer unless its data extraction rules say otherwise (Android's "Back up user data" guide). So the launcher's
//     manifest names rules that exclude every domain from both, and from the transfer to another platform's phone that
//     Android 16 QPR2 brought (res/xml/wa_data_extraction_rules.xml, Android 12 and up; older versions skip a section
//     they do not know, and without <platform-specific-params> the game takes no part in such a transfer), and, for
//     Android 6 to 11, a full-backup rule file that excludes every domain too (wa_backup_rules.xml): the
//     account key (net_identity.key), the signed profile, the recovery code and the chat never leave the phone in a
//     backup or a transfer, nor come back from one (the Unity half of PLAN S09; the Godot game had neither);
//   - no cleartext traffic: usesCleartextTraffic="false" and a network security config (wa_network_security_config.xml)
//     whose base config permits no cleartext and trusts the system's certificate authorities only (never one a user
//     installed). Android applies it to the Java side's HTTP stacks; the game's own traffic (UnityWebRequest,
//     ClientWebSocket) goes through Unity's TLS, which PlayerSettings.insecureHttpOption NotAllowed (ProjectSetup) and
//     the game's https:// and wss:// addresses keep encrypted (Tools/check_project.py refuses another address);
//   - no component that other apps can start but the launcher: every activity, alias, service, receiver and provider of
//     the two manifests without an intent filter gets android:exported="false", and one that is exported without being
//     a launcher (MAIN and LAUNCHER) or guarded by a permission stops the build;
//   - no debuggable manifest in a build that is not a development build (the release fence's check_not_debuggable reads
//     the APK as well).
// The attributes go on the launcher's application element (the app's main manifest outranks the unityLibrary's and
// every library's in Gradle's manifest merger) with tools:replace, so a library's other value never wins. Running it
// again changes nothing. Tests: Tests/Editor/SecurityManifestSetupTests.cs. Tools/build_apk.sh reads the APK's merged
// manifest and these files in it (LoneWolfArena/tools/qa/check_manifest.py, which the Godot build asks too).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace WolfArena.EditorTools
{
    /// <summary>
    /// The security half of the generated Android manifests (backup and transfer rules, cleartext off, exported components,
    /// debuggable): see the file's head.
    /// </summary>
    public sealed class SecurityManifestSetup : IPreprocessBuildWithReport, IPostGenerateGradleAndroidProject
    {
        const string AndroidNs = "http://schemas.android.com/apk/res/android";
        const string ToolsNs = "http://schemas.android.com/tools";
        const string XmlnsNs = "http://www.w3.org/2000/xmlns/";

        /// <summary>The rule files' names under the launcher's res/xml (and their @xml/ names).</summary>
        public const string BackupRules = "wa_backup_rules";
        public const string ExtractionRules = "wa_data_extraction_rules";
        public const string NetworkConfig = "wa_network_security_config";

        /// <summary>Every domain a backup or a transfer can take files from (Android's full-backup-content and
        /// data-extraction-rules formats): the app's internal files, databases and preferences, its external files, and the
        /// same in device-protected storage.</summary>
        public static readonly IReadOnlyList<string> Domains = new[]
        {
            "root", "file", "database", "sharedpref", "external",
            "device_root", "device_file", "device_database", "device_sharedpref",
        };

        /// <summary>The application attributes this step sets on the launcher's manifest, with their values.</summary>
        public static readonly IReadOnlyList<KeyValuePair<string, string>> ApplicationAttributes = new[]
        {
            new KeyValuePair<string, string>("fullBackupContent", "@xml/" + BackupRules),
            new KeyValuePair<string, string>("dataExtractionRules", "@xml/" + ExtractionRules),
            new KeyValuePair<string, string>("networkSecurityConfig", "@xml/" + NetworkConfig),
            new KeyValuePair<string, string>("usesCleartextTraffic", "false"),
        };

        /// <summary>The components Android starts by intent (the manifest elements that android:exported applies to).</summary>
        public static readonly IReadOnlyList<string> Components = new[] { "activity", "activity-alias", "service", "receiver", "provider" };

        /// <summary>Android 6 to 11 (android:fullBackupContent): nothing of the app in a backup.</summary>
        public static string BackupRulesXml()
        {
            var b = new StringBuilder();
            b.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n");
            b.Append("<!-- Wolf Arena (SecurityManifestSetup): no file of the game in a backup. -->\n");
            b.Append("<full-backup-content>\n");
            foreach (string domain in Domains)
                b.Append("    <exclude domain=\"").Append(domain).Append("\" path=\".\" />\n");
            b.Append("</full-backup-content>\n");
            return b.ToString();
        }

        /// <summary>Android 12 and up (android:dataExtractionRules): nothing of the app in a cloud backup, a device-to-device
        /// transfer or a transfer to another platform's phone.</summary>
        public static string ExtractionRulesXml()
        {
            var b = new StringBuilder();
            b.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n");
            b.Append("<!-- Wolf Arena (SecurityManifestSetup): no file of the game in a cloud backup or a transfer to another phone. -->\n");
            b.Append("<data-extraction-rules>\n");
            foreach (string section in new[] { "cloud-backup", "device-transfer", "cross-platform-transfer platform=\"ios\"" })
            {
                b.Append("    <").Append(section).Append(">\n");
                foreach (string domain in Domains)
                    b.Append("        <exclude domain=\"").Append(domain).Append("\" path=\".\" />\n");
                b.Append("    </").Append(section.Split(' ')[0]).Append(">\n");
            }
            b.Append("</data-extraction-rules>\n");
            return b.ToString();
        }

        /// <summary>android:networkSecurityConfig: no cleartext, the system's certificate authorities only. No pin-set: the
        /// game's hosts are Cloudflare's, whose certificates change authority without notice, and the game's own traffic
        /// does not go through the Java stacks this file rules (the lane's network notes: needs_integrator).</summary>
        public static string NetworkConfigXml()
        {
            return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n"
                   + "<!-- Wolf Arena (SecurityManifestSetup): no cleartext traffic; the system's certificate authorities only. -->\n"
                   + "<network-security-config>\n"
                   + "    <base-config cleartextTrafficPermitted=\"false\">\n"
                   + "        <trust-anchors>\n"
                   + "            <certificates src=\"system\" />\n"
                   + "        </trust-anchors>\n"
                   + "    </base-config>\n"
                   + "</network-security-config>\n";
        }

        /// <summary>Whether the build being made is a development build (OnPreprocessBuild's report; false until a build
        /// starts, as for every build but WA_DEVELOPMENT=1 and the goldens APK).</summary>
        static bool development;

        public int callbackOrder => 2;

        public void OnPreprocessBuild(BuildReport report)
        {
            development = report != null && (report.summary.options & BuildOptions.Development) != 0;
        }

        /// <summary>Unity passes the unityLibrary module's folder; the launcher module is beside it.</summary>
        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
        {
            string launcher = Path.Combine(unityLibraryPath, "..", "launcher", "src", "main");
            Apply(Path.Combine(launcher, "AndroidManifest.xml"), Path.Combine(unityLibraryPath, "src", "main", "AndroidManifest.xml"),
                Path.Combine(launcher, "res", "xml"), development);
        }

        /// <summary>The whole step on a launcher manifest, a unityLibrary manifest and the launcher's res/xml folder: the
        /// rule files written, the launcher's application attributes set, both manifests' components and debuggable checked.</summary>
        public static void Apply(string launcherManifest, string libraryManifest, string resXmlDir, bool developmentBuild)
        {
            WriteRules(resXmlDir);
            Secure(launcherManifest, true, developmentBuild);
            Secure(libraryManifest, false, developmentBuild);
        }

        /// <summary>Writes the three rule files into the folder (made when missing), UTF-8 without a byte order mark.</summary>
        public static void WriteRules(string resXmlDir)
        {
            Directory.CreateDirectory(resXmlDir);
            var utf8 = new UTF8Encoding(false);
            File.WriteAllText(Path.Combine(resXmlDir, BackupRules + ".xml"), BackupRulesXml(), utf8);
            File.WriteAllText(Path.Combine(resXmlDir, ExtractionRules + ".xml"), ExtractionRulesXml(), utf8);
            File.WriteAllText(Path.Combine(resXmlDir, NetworkConfig + ".xml"), NetworkConfigXml(), utf8);
        }

        /// <summary>
        /// One manifest: on the launcher's (main) the application attributes with tools:replace; on both, exported="false"
        /// for every component without an intent filter, and a build stop for an exported component that is not a launcher
        /// nor guarded by a permission, and for android:debuggable="true" outside a development build.
        /// </summary>
        public static void Secure(string manifestPath, bool main, bool developmentBuild)
        {
            if (!File.Exists(manifestPath))
                throw new FileNotFoundException("WOLFARENA: no Android manifest to secure", manifestPath);
            var doc = new XmlDocument { PreserveWhitespace = true };
            doc.Load(manifestPath);
            var manifest = doc.DocumentElement;
            if (manifest == null || manifest.Name != "manifest")
                throw new InvalidDataException("WOLFARENA: " + manifestPath + " has no <manifest>");
            var application = manifest.SelectSingleNode("application") as XmlElement;
            if (application == null)
            {
                if (main)
                    throw new InvalidDataException("WOLFARENA: " + manifestPath + " has no <application>");
                return;   // (a library's manifest without one declares no component)
            }
            string debuggable = application.GetAttribute("debuggable", AndroidNs);
            if (!developmentBuild && debuggable == "true")
                throw new InvalidDataException("WOLFARENA: " + manifestPath + " makes the app debuggable in a build that is not a "
                                               + "development build (another app could read the game's memory and files)");
            if (main)
            {
                if (manifest.GetAttributeNode("tools", XmlnsNs) == null)
                    SetAttribute(manifest, "xmlns", "tools", XmlnsNs, ToolsNs);
                var replaced = new List<string>();
                foreach (string name in (application.GetAttribute("replace", ToolsNs) ?? "").Split(','))
                {
                    string trimmed = name.Trim();
                    if (trimmed.Length > 0 && !replaced.Contains(trimmed))
                        replaced.Add(trimmed);
                }
                foreach (var attribute in ApplicationAttributes)
                {
                    SetAttribute(application, "android", attribute.Key, AndroidNs, attribute.Value);
                    if (!replaced.Contains("android:" + attribute.Key))
                        replaced.Add("android:" + attribute.Key);
                }
                SetAttribute(application, "tools", "replace", ToolsNs, string.Join(",", replaced));
            }
            var problems = new List<string>();
            foreach (XmlNode node in application.ChildNodes)
            {
                if (!(node is XmlElement component) || !IsComponent(component.Name))
                    continue;
                string name = component.GetAttribute("name", AndroidNs);
                bool filtered = component.SelectSingleNode("intent-filter") != null;
                string exported = component.GetAttribute("exported", AndroidNs);
                if (exported.Length == 0 && !filtered)
                {
                    SetAttribute(component, "android", "exported", AndroidNs, "false");
                    exported = "false";
                }
                if (exported == "true" && !IsLauncher(component) && component.GetAttribute("permission", AndroidNs).Length == 0)
                    problems.Add(component.Name + " " + name);
            }
            if (problems.Count > 0)
                throw new InvalidDataException("WOLFARENA: " + manifestPath + " lets other apps start " + string.Join(", ", problems)
                                               + ": only the launcher may be exported (android:exported=\"false\", or a permission that guards it)");
            doc.Save(manifestPath);
        }

        static bool IsComponent(string elementName)
        {
            foreach (string component in Components)
            {
                if (component == elementName)
                    return true;
            }
            return false;
        }

        /// <summary>A component with an intent filter of action MAIN and category LAUNCHER: the home screen starts it.</summary>
        public static bool IsLauncher(XmlElement component)
        {
            foreach (XmlNode node in component.ChildNodes)
            {
                if (!(node is XmlElement filter) || filter.Name != "intent-filter")
                    continue;
                bool main = false, launcher = false;
                foreach (XmlNode child in filter.ChildNodes)
                {
                    if (!(child is XmlElement e))
                        continue;
                    string value = e.GetAttribute("name", AndroidNs);
                    main |= e.Name == "action" && value == "android.intent.action.MAIN";
                    launcher |= e.Name == "category" && value == "android.intent.category.LAUNCHER";
                }
                if (main && launcher)
                    return true;
            }
            return false;
        }

        static void SetAttribute(XmlElement element, string prefix, string name, string ns, string value)
        {
            var attribute = element.GetAttributeNode(name, ns);
            if (attribute == null)
            {
                attribute = element.OwnerDocument.CreateAttribute(prefix, name, ns);
                element.SetAttributeNode(attribute);
            }
            attribute.Value = value;
        }
    }
}
