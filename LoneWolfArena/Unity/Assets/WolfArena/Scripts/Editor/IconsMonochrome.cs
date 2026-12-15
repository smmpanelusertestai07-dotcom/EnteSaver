// smallui lane: the adaptive icon's monochrome layer (export_presets.cfg launcher_icons/adaptive_monochrome_432x432:
// the icon Android 13 and later tints for themed icons), which Unity 6.3's Player Settings cannot hold. Godot's export
// writes it as mipmap/icon_monochrome.png and names it in its adaptive icon (mipmap-anydpi-v26/icon.xml:
// <monochrome android:drawable="@mipmap/icon_monochrome"/>). Here, in the Gradle project every Android build
// generates, each adaptive icon Unity writes (mipmap-anydpi-v26/app_icon.xml and app_icon_round.xml, with
// @mipmap/ic_launcher_background and _foreground) gets <monochrome android:drawable="@mipmap/ic_launcher_monochrome"/>,
// and its module the PNG: Assets/WolfArena/Icons/icon_mono_432.png byte for byte, as mipmap-xxxhdpi (432 px is the
// layer's 108 dp at 4x; Android scales it for the other densities, where Godot writes one PNG per density). Android
// 8 to 12 skip the element.
using System.Collections.Generic;
using System.IO;
using System.Xml;
using UnityEditor.Android;

namespace WolfArena.EditorTools
{
    public sealed class IconsMonochrome : IPostGenerateGradleAndroidProject
    {
        const string AndroidNs = "http://schemas.android.com/apk/res/android";
        /// <summary>The layer's drawable, named as Unity names the other two (ic_launcher_background, _foreground).</summary>
        public const string Drawable = "ic_launcher_monochrome";
        /// <summary>The density of a 432 px adaptive icon layer (108 dp at 4x).</summary>
        public const string Density = "mipmap-xxxhdpi";

        public int callbackOrder => 0;

        /// <summary>Unity passes the unityLibrary module's folder; the launcher module is beside it.</summary>
        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
        {
            AddTo(unityLibraryPath, File.ReadAllBytes(Path.GetFullPath(ProjectSetupIcons.Monochrome)));
        }

        /// <summary>Adds the monochrome layer to every adaptive icon of the Gradle project's two modules and its PNG
        /// (`png`) to their resources; returns the adaptive icons that have it now. None at all throws: the build
        /// would ship without the themed icon.</summary>
        public static List<string> AddTo(string unityLibraryPath, byte[] png)
        {
            var icons = new List<string>();
            foreach (string module in new[] { unityLibraryPath, Path.Combine(unityLibraryPath, "..", "launcher") })
            {
                string res = Path.Combine(module, "src", "main", "res");
                if (!Directory.Exists(res))
                    continue;
                bool ours = false;
                foreach (string dir in Directory.GetDirectories(res, "mipmap*"))
                {
                    foreach (string xml in Directory.GetFiles(dir, "*.xml"))
                    {
                        bool? added = AddLayer(xml);
                        if (added == null)
                            continue;
                        icons.Add(xml);
                        ours = true;
                    }
                }
                if (ours)
                {
                    string folder = Path.Combine(res, Density);
                    Directory.CreateDirectory(folder);
                    File.WriteAllBytes(Path.Combine(folder, Drawable + ".png"), png);
                }
            }
            if (icons.Count == 0)
                throw new InvalidDataException("WOLFARENA: no adaptive icon in the Gradle project at " + unityLibraryPath
                    + " (mipmap-anydpi-v26/*.xml): the monochrome layer has nowhere to go");
            return icons;
        }

        /// <summary>Gives the adaptive icon at `path` the monochrome layer: true when added, false when it has one,
        /// null when the file is no adaptive icon.</summary>
        public static bool? AddLayer(string path)
        {
            var doc = new XmlDocument { PreserveWhitespace = true };
            doc.Load(path);
            XmlElement icon = doc.DocumentElement;
            if (icon == null || icon.LocalName != "adaptive-icon")
                return null;
            XmlElement last = null;
            foreach (XmlNode child in icon.ChildNodes)
            {
                if (!(child is XmlElement element))
                    continue;
                if (element.LocalName == "monochrome")
                    return false;
                last = element;
            }
            XmlElement mono = doc.CreateElement("monochrome");
            XmlAttribute drawable = doc.CreateAttribute("android", "drawable", AndroidNs);
            drawable.Value = "@mipmap/" + Drawable;
            mono.Attributes.Append(drawable);
            if (last != null)
            {
                icon.InsertAfter(mono, last);
                icon.InsertBefore(doc.CreateWhitespace("\n    "), mono);
            }
            else
                icon.AppendChild(mono);
            doc.Save(path);
            return true;
        }
    }
}
