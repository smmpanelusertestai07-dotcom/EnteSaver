using System.Collections.Generic;
using System.IO;
using System.Xml;
using UnityEditor.Android;

namespace WolfArena.EditorTools
{
    /// <summary>
    /// What the Android manifest needs and PlayerSettings has no switch for, set in the Gradle project
    /// every Android build generates, as in the Godot APK's manifest:
    ///   - no app backup (android:allowBackup="false"): the save and its guard never leave the phone in a
    ///     backup, nor come back from one;
    ///   - not the two permissions Unity's build adds for the Microphone class that the Godot game does not
    ///     ask for (NotAsked).
    /// Tools/build_apk.sh checks the built APK for both: allowBackup, and every permission it asks for against
    /// the Godot game's (export_presets.cfg's permissions/*), whatever added it.
    /// </summary>
    public sealed class AndroidManifestSetup : IPostGenerateGradleAndroidProject
    {
        const string AndroidNs = "http://schemas.android.com/apk/res/android";
        const string ToolsNs = "http://schemas.android.com/tools";
        const string XmlnsNs = "http://www.w3.org/2000/xmlns/";

        /// <summary>
        /// The two permissions the Godot game does not ask for that Unity's build writes into the unityLibrary
        /// manifest for the Microphone class (Net/Voice/UnityVoiceIo.cs), beside RECORD_AUDIO and an optional
        /// microphone feature: an APK built without this step asks for them (aapt2 dump permissions). Recording
        /// needs RECORD_AUDIO alone: Unity's manual (Unity-handled permissions) names it alone for the Microphone
        /// class, and the Godot game's voice records with it alone. Android documents the other two for Bluetooth
        /// devices and the audio settings, such as the SCO link to a Bluetooth headset's microphone
        /// (AudioManager.startBluetoothSco requires MODIFY_AUDIO_SETTINGS), which the Godot game does not use
        /// either. BLUETOOTH would also make aapt and Play imply a required android.hardware.bluetooth feature
        /// (aapt dump badging): Play would hide the game from phones without Bluetooth.
        /// </summary>
        public static readonly IReadOnlyList<string> NotAsked = new[]
        {
            "android.permission.BLUETOOTH",
            "android.permission.MODIFY_AUDIO_SETTINGS",
        };

        public int callbackOrder => 0;

        /// <summary>Unity passes the unityLibrary module's folder; the launcher module is beside it.</summary>
        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
        {
            string launcher = Path.Combine(unityLibraryPath, "..", "launcher", "src", "main", "AndroidManifest.xml");
            NoBackup(Path.Combine(unityLibraryPath, "src", "main", "AndroidManifest.xml"));
            NoBackup(launcher);
            RemoveNotAsked(launcher);
        }

        /// <summary>Sets android:allowBackup="false" on the manifest's application element.</summary>
        public static void NoBackup(string manifestPath)
        {
            if (!File.Exists(manifestPath))
                throw new FileNotFoundException("WOLFARENA: no Android manifest to turn app backup off in", manifestPath);
            var doc = new XmlDocument { PreserveWhitespace = true };
            doc.Load(manifestPath);
            if (!(doc.SelectSingleNode("/manifest/application") is XmlElement application))
                throw new InvalidDataException("WOLFARENA: " + manifestPath + " has no <application>");
            var attribute = application.GetAttributeNode("allowBackup", AndroidNs)
                ?? application.SetAttributeNode(doc.CreateAttribute("android", "allowBackup", AndroidNs));
            attribute.Value = "false";
            doc.Save(manifestPath);
        }

        /// <summary>
        /// Marks each permission of NotAsked tools:node="remove" in the manifest and drops any plain declaration
        /// of it there. Given the launcher's (the app's main manifest, which outranks the unityLibrary's and every
        /// other library's in Gradle's manifest merger), the merged manifest declares none of them. Running it
        /// again changes nothing.
        /// </summary>
        public static void RemoveNotAsked(string manifestPath)
        {
            if (!File.Exists(manifestPath))
                throw new FileNotFoundException("WOLFARENA: no Android manifest to remove permissions in", manifestPath);
            var doc = new XmlDocument { PreserveWhitespace = true };
            doc.Load(manifestPath);
            var manifest = doc.DocumentElement;
            if (manifest == null || manifest.Name != "manifest")
                throw new InvalidDataException("WOLFARENA: " + manifestPath + " has no <manifest>");
            if (manifest.GetAttributeNode("tools", XmlnsNs) == null)
                SetAttribute(manifest, "xmlns", "tools", XmlnsNs, ToolsNs);
            foreach (string permission in NotAsked)
            {
                var declared = new List<XmlElement>();
                foreach (XmlNode node in manifest.ChildNodes)
                {
                    if (node is XmlElement element && element.Name == "uses-permission"
                        && element.GetAttribute("name", AndroidNs) == permission)
                        declared.Add(element);
                }
                bool marked = false;
                foreach (var element in declared)
                {
                    if (!marked && element.GetAttribute("node", ToolsNs) == "remove")
                        marked = true;
                    else
                        Drop(element);
                }
                if (marked)
                    continue;
                var marker = doc.CreateElement("uses-permission");
                SetAttribute(marker, "android", "name", AndroidNs, permission);
                SetAttribute(marker, "tools", "node", ToolsNs, "remove");
                InsertBefore(manifest, marker, manifest.SelectSingleNode("application"));
            }
            doc.Save(manifestPath);
        }

        static void SetAttribute(XmlElement element, string prefix, string name, string ns, string value)
        {
            var attribute = element.OwnerDocument.CreateAttribute(prefix, name, ns);
            attribute.Value = value;
            element.SetAttributeNode(attribute);
        }

        /// <summary>Removes the element with the indentation in front of it.</summary>
        static void Drop(XmlElement element)
        {
            var parent = element.ParentNode;
            if (element.PreviousSibling is XmlWhitespace indent)
                parent.RemoveChild(indent);
            parent.RemoveChild(element);
        }

        /// <summary>Puts the element in front of the reference node (at the end without one), on its own line.</summary>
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
