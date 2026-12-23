// The lan lane: Assets/WolfArena/Scripts/Editor/LanManifestSetup.cs. What PLAY WITHOUT INTERNET asks of the Android
// manifest, as the Godot game's export preset asks for it (export_presets.cfg permissions/access_network_state,
// access_wifi_state and change_wifi_multicast_state, in every Android preset): CHANGE_WIFI_MULTICAST_STATE for the Wi-Fi
// multicast lock lan.gd's _multicast_lock holds while HOST or JOIN is open (App/Platform/MulticastLock.cs: without it
// WifiManager.MulticastLock.acquire() throws a SecurityException, and a phone that drops broadcast packets in Wi-Fi power
// save never hears a host's beacon or a guest's "seek"), and the Wi-Fi and network state permissions the same preset
// asks for beside it. All three are normal permissions: Android grants them at install, no question to the player.
// The Wi-Fi permissions also imply that the phone must have Wi-Fi (aapt's badging: a required android.hardware.wifi), and
// a store then hides the game from a phone without it: the manifest says the hardware is optional, as the Godot build's
// does (LoneWolfArena/tools/build_apk.sh).
// Core's AndroidManifestSetup runs first (callbackOrder 0: no app backup, and the two permissions the Godot game does
// not ask for marked "remove"); this step runs after it (callbackOrder 1) on the same file, the launcher's manifest (the
// app's main manifest, which Gradle merges with the unityLibrary's). Tools/build_apk.sh checks the APK's permissions
// against the Godot game's (PERMS_OK), and that it requires no hardware.
using System.Collections.Generic;
using System.IO;
using System.Xml;
using UnityEditor.Android;

namespace WolfArena.EditorTools
{
    /// <summary>
    /// PLAY WITHOUT INTERNET's permissions in the Gradle project every Android build generates (the launcher's manifest),
    /// after core's AndroidManifestSetup: the Godot game asks for each of Asked.
    /// </summary>
    public sealed class LanManifestSetup : IPostGenerateGradleAndroidProject
    {
        const string AndroidNs = "http://schemas.android.com/apk/res/android";
        const string ToolsNs = "http://schemas.android.com/tools";

        /// <summary>
        /// What the Godot game's export preset asks for that Unity's build does not add by itself (export_presets.cfg
        /// permissions/access_network_state, access_wifi_state, change_wifi_multicast_state), in the preset's order.
        /// </summary>
        public static readonly IReadOnlyList<string> Asked = new[]
        {
            "android.permission.ACCESS_NETWORK_STATE",
            "android.permission.ACCESS_WIFI_STATE",
            "android.permission.CHANGE_WIFI_MULTICAST_STATE",
        };

        /// <summary>The hardware the Wi-Fi permissions of Asked imply: the game runs without it (every online mode over
        /// mobile data).</summary>
        public const string Wifi = "android.hardware.wifi";

        /// <summary>After core's AndroidManifestSetup (0), which makes the launcher's manifest the game's.</summary>
        public int callbackOrder => 1;

        /// <summary>Unity passes the unityLibrary module's folder; the launcher module is beside it.</summary>
        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
            => AskFor(Path.Combine(unityLibraryPath, "..", "launcher", "src", "main", "AndroidManifest.xml"));

        /// <summary>
        /// Declares each permission of Asked in the manifest, on its own line before its application element, unless it
        /// declares it already. A manifest that marks one of them tools:node="remove" fails the build (the merged
        /// manifest would not ask for it, and the multicast lock would fail on every phone). Then it declares Wi-Fi as
        /// hardware the game does not require. Running it again changes nothing.
        /// </summary>
        public static void AskFor(string manifestPath)
        {
            if (!File.Exists(manifestPath))
                throw new FileNotFoundException("WOLFARENA: no Android manifest to ask PLAY WITHOUT INTERNET's permissions in", manifestPath);
            var doc = new XmlDocument { PreserveWhitespace = true };
            doc.Load(manifestPath);
            var manifest = doc.DocumentElement;
            if (manifest == null || manifest.Name != "manifest")
                throw new InvalidDataException("WOLFARENA: " + manifestPath + " has no <manifest>");
            foreach (string permission in Asked)
            {
                bool declared = false;
                foreach (XmlNode node in manifest.ChildNodes)
                {
                    if (!(node is XmlElement element) || element.Name != "uses-permission"
                        || element.GetAttribute("name", AndroidNs) != permission)
                        continue;
                    if (element.GetAttribute("node", ToolsNs) == "remove")
                        throw new InvalidDataException("WOLFARENA: " + manifestPath + " removes " + permission
                                                       + ", which PLAY WITHOUT INTERNET asks for (lan.gd's multicast lock)");
                    declared = true;
                }
                if (declared)
                    continue;
                InsertBefore(manifest, Named(doc, "uses-permission", permission), manifest.SelectSingleNode("application"));
            }
            XmlElement wifi = null;
            foreach (XmlNode node in manifest.ChildNodes)
            {
                if (node is XmlElement element && element.Name == "uses-feature" && element.GetAttribute("name", AndroidNs) == Wifi)
                    wifi = element;
            }
            if (wifi == null)
            {
                wifi = Named(doc, "uses-feature", Wifi);
                InsertBefore(manifest, wifi, manifest.SelectSingleNode("application"));
            }
            var required = wifi.GetAttributeNode("required", AndroidNs)
                ?? wifi.SetAttributeNode(doc.CreateAttribute("android", "required", AndroidNs));
            required.Value = "false";
            doc.Save(manifestPath);
        }

        /// <summary>A new element of the manifest with this android:name.</summary>
        static XmlElement Named(XmlDocument doc, string tag, string value)
        {
            var element = doc.CreateElement(tag);
            var name = doc.CreateAttribute("android", "name", AndroidNs);
            name.Value = value;
            element.SetAttributeNode(name);
            return element;
        }

        /// <summary>Puts the element in front of the reference node (at the end without one), on its own line, as
        /// AndroidManifestSetup puts its markers.</summary>
        static void InsertBefore(XmlElement parent, XmlElement element, XmlNode reference)
        {
            if (reference == null)
            {
                parent.AppendChild(element);
                return;
            }
            parent.InsertBefore(element, reference);
            if (element.PreviousSibling is XmlWhitespace indent)
                parent.InsertBefore(indent.CloneNode(false), reference);
        }
    }
}
