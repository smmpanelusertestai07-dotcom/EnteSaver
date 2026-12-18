// The mobile lane (sp-mobile): Assets/WolfArena/Scripts/Editor/MobileManifestSetup.cs. The game's activity handles every
// change of the phone's settings itself, so Android never ends and restarts it for one: a restarted Unity activity
// quits its player and the process (UnityPlayer.kill), so a setting changed while the game is open or in the background
// (bold text, the display's colour mode, the language's grammatical gender, the navigation mode, the wallpaper's
// colours) would throw the player out of a match and back to the boot screen. The Godot game's activity handles all
// of them but the last (its APK: configChanges 0x5000ffff); Unity's own list (0x40003fff) leaves out four.
// Only the activity's attributes, only in the unityLibrary's manifest (where Unity declares its activity); the
// security attributes of the manifest are core's AndroidManifestSetup (order 0), the permissions the lan lane's
// LanManifestSetup (order 1). Tests: Tests/Editor/MobileManifestSetupTests.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using UnityEditor.Android;

namespace WolfArena.EditorTools
{
    /// <summary>
    /// The configuration changes the game's activity handles itself (android:configChanges), set in the Gradle project
    /// every Android build generates, after core's and the lan lane's manifest steps.
    /// </summary>
    public sealed class MobileManifestSetup : IPostGenerateGradleAndroidProject
    {
        const string AndroidNs = "http://schemas.android.com/apk/res/android";

        /// <summary>The activities Unity declares for its player (Application Entry: GameActivity, or Activity).</summary>
        public static readonly IReadOnlyList<string> UnityActivities = new[]
        {
            "com.unity3d.player.UnityPlayerGameActivity",
            "com.unity3d.player.UnityPlayerActivity",
        };

        /// <summary>
        /// What Unity 6.3 writes for its activity (configChanges 0x40003fff in its APK), in the platform's order
        /// (attrs_manifest.xml): the SIM's country and network, the language, the touch screen, a keyboard, the
        /// navigation, the rotation, the screen's layout, dark mode and car or desk mode, the screen's size, the
        /// display size (density), right-to-left text and the font size.
        /// </summary>
        public static readonly IReadOnlyList<string> UnityHandles = new[]
        {
            "mcc", "mnc", "locale", "touchscreen", "keyboard", "keyboardHidden", "navigation", "orientation",
            "screenLayout", "uiMode", "screenSize", "smallestScreenSize", "density", "layoutDirection", "fontScale",
        };

        /// <summary>
        /// What Unity's list leaves out and the game handles too, in the platform's order: the display's colour mode
        /// (wide colour gamut, HDR: Android 8), the language's grammatical gender (Android 14), BOLD TEXT (the font
        /// weight adjustment: Android 12), each as the Godot game's activity handles it; and a new runtime resource
        /// overlay (assetsPaths: the switch between gesture and 3-button navigation, the wallpaper's colours on
        /// Android 12 and newer), which the Unity player never reads (it draws everything itself).
        /// </summary>
        public static readonly IReadOnlyList<string> AlsoHandled = new[]
        {
            "colorMode", "grammaticalGender", "fontWeightAdjustment", "assetsPaths",
        };

        /// <summary>After core's AndroidManifestSetup (0) and the lan lane's LanManifestSetup (1).</summary>
        public int callbackOrder => 2;

        /// <summary>Unity passes the unityLibrary module's folder: its manifest declares the activity.</summary>
        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
            => HandleConfigChanges(Path.Combine(unityLibraryPath, "src", "main", "AndroidManifest.xml"));

        /// <summary>
        /// Every activity of UnityActivities in the manifest handles each change of UnityHandles and AlsoHandled (the
        /// flags it had stay, in their order; the missing ones follow in the platform's order). A manifest that declares
        /// none of them fails the build (the game would restart on those settings again). Running it again changes
        /// nothing.
        /// </summary>
        public static void HandleConfigChanges(string manifestPath)
        {
            if (!File.Exists(manifestPath))
                throw new FileNotFoundException("WOLFARENA: no Android manifest to set the activity's configChanges in", manifestPath);
            var doc = new XmlDocument { PreserveWhitespace = true };
            doc.Load(manifestPath);
            if (!(doc.SelectSingleNode("/manifest/application") is XmlElement application))
                throw new InvalidDataException("WOLFARENA: " + manifestPath + " has no <application>");
            int found = 0;
            foreach (XmlNode node in application.ChildNodes)
            {
                if (!(node is XmlElement activity) || activity.Name != "activity")
                    continue;
                string name = activity.GetAttribute("name", AndroidNs);
                bool unity = false;
                foreach (string unityActivity in UnityActivities)
                    unity |= string.Equals(name, unityActivity, StringComparison.Ordinal);
                if (!unity)
                    continue;
                found++;
                var attribute = activity.GetAttributeNode("configChanges", AndroidNs)
                    ?? activity.SetAttributeNode(doc.CreateAttribute("android", "configChanges", AndroidNs));
                attribute.Value = Merged(attribute.Value);
            }
            if (found == 0)
                throw new InvalidDataException("WOLFARENA: " + manifestPath + " declares none of Unity's activities ("
                    + string.Join(", ", UnityActivities) + "): the game's configChanges cannot be set");
            doc.Save(manifestPath);
        }

        /// <summary>
        /// A configChanges value ("a|b|c") with every flag of UnityHandles and AlsoHandled: its own flags first, in their
        /// order and each once, then the missing ones in the platform's order.
        /// </summary>
        public static string Merged(string configChanges)
        {
            var flags = new List<string>();
            foreach (string part in (configChanges ?? "").Split('|'))
            {
                string flag = part.Trim();
                if (flag.Length > 0 && !flags.Contains(flag))
                    flags.Add(flag);
            }
            foreach (IReadOnlyList<string> list in new[] { UnityHandles, AlsoHandled })
            {
                foreach (string flag in list)
                {
                    if (!flags.Contains(flag))
                        flags.Add(flag);
                }
            }
            return string.Join("|", flags);
        }
    }
}
