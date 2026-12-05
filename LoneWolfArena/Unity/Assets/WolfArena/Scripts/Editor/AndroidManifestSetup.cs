using System.IO;
using System.Xml;
using UnityEditor.Android;

namespace WolfArena.EditorTools
{
    /// <summary>
    /// What the Android manifest needs and PlayerSettings has no switch for, set in the Gradle project
    /// every Android build generates: no app backup, as in the Godot APK's manifest
    /// (android:allowBackup="false"): the save and its guard never leave the phone in a backup, nor come
    /// back from one. Tools/build_apk.sh checks the built APK for it.
    /// </summary>
    public sealed class AndroidManifestSetup : IPostGenerateGradleAndroidProject
    {
        const string AndroidNs = "http://schemas.android.com/apk/res/android";

        public int callbackOrder => 0;

        /// <summary>Unity passes the unityLibrary module's folder; the launcher module is beside it.</summary>
        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
        {
            NoBackup(Path.Combine(unityLibraryPath, "src", "main", "AndroidManifest.xml"));
            NoBackup(Path.Combine(unityLibraryPath, "..", "launcher", "src", "main", "AndroidManifest.xml"));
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
    }
}
