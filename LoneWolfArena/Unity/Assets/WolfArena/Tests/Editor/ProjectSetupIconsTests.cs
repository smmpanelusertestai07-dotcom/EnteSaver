// smallui STEP 2: export_presets.cfg's launcher icons (ProjectSetupIcons, IconsImport, IconsMonochrome): the Godot
// game's files byte for byte at their sizes, imported as Godot imports them, in every Android icon slot of the Player
// Settings (after `uwrun setup`), and the monochrome layer added to the Gradle project's adaptive icons.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace WolfArena.EditorTools.Tests
{
    public class ProjectSetupIconsTests
    {
        /// The Godot game's assets/icon files at the lane's pin (Tools/ported_from/smallui.txt), SHA-256.
        static readonly Dictionary<string, string> GodotSha256 = new Dictionary<string, string>
        {
            { ProjectSetupIcons.Main, "acbe0c7ddb66c488d6d5af50a4644254c1b1f8995e2782775d52d9963d2275e3" },
            { ProjectSetupIcons.Background, "6fcd83c3e4587363de349cb71e4bf57da5a9e753d2a99dafc2cacbe0f58212e2" },
            { ProjectSetupIcons.Foreground, "e10c23869ef4435674fbff1bd4be1c780d5953143296a7e6fe0d08c2dbec08c5" },
            { ProjectSetupIcons.Monochrome, "4d4b147aaf7354f69bdec18af000f894efc903f66c1187bd10d51c93cf90072f" },
        };

        /// Unity 6.3's adaptive icon, as its Android template has it (PlaybackEngines/AndroidPlayer/Apk/res/mipmap-anydpi-v26).
        const string UnityAdaptiveIcon = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n"
            + "<adaptive-icon xmlns:android=\"http://schemas.android.com/apk/res/android\">\n"
            + "    <background android:drawable=\"@mipmap/ic_launcher_background\"/>\n"
            + "    <foreground android:drawable=\"@mipmap/ic_launcher_foreground\"/>\n"
            + "</adaptive-icon>";

        static string Hex(byte[] bytes)
        {
            var sb = new StringBuilder(bytes.Length * 2);
            foreach (byte b in bytes)
                sb.Append(b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        [Test]
        public void TheIconsAreGodotsFilesAtTheirSizes()
        {
            var found = Directory.GetFiles(ProjectSetupIcons.Dir).Where(f => !f.EndsWith(".meta", StringComparison.Ordinal))
                .Select(f => ProjectSetupIcons.Dir + "/" + Path.GetFileName(f)).OrderBy(f => f, StringComparer.Ordinal);
            Assert.That(found, Is.EqualTo(ProjectSetupIcons.Files.Select(f => f.path).OrderBy(f => f, StringComparer.Ordinal)),
                "Assets/WolfArena/Icons holds the four launcher icons and nothing else");
            using var sha = SHA256.Create();
            foreach ((string path, int size) in ProjectSetupIcons.Files)
            {
                Assert.That(Hex(sha.ComputeHash(File.ReadAllBytes(path))), Is.EqualTo(GodotSha256[path]),
                    path + ": the Godot game's assets/icon/" + Path.GetFileName(path) + ", byte for byte");
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.GetSourceTextureWidthAndHeight(out int width, out int height);
                Assert.That(new[] { width, height }, Is.EqualTo(new[] { size, size }), path + ": export_presets.cfg's size");
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                Assert.That(new[] { texture.width, texture.height }, Is.EqualTo(new[] { size, size }), path + ": never rescaled");
            }
        }

        /// IconsImport: lossless, no mipmaps, alpha as transparency, their own size (Godot's .import of them).
        [Test]
        public void TheIconsAreImportedAsGodotImportsThem()
        {
            foreach ((string path, int _) in ProjectSetupIcons.Files)
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                Assert.That(IconsImport.Problem(importer), Is.Null, path);
                Assert.That(importer.textureCompression, Is.EqualTo(TextureImporterCompression.Uncompressed), path + ": compress/mode=0");
                Assert.That(importer.mipmapEnabled, Is.False, path + ": mipmaps/generate=false");
                Assert.That(importer.alphaIsTransparency, Is.True, path + ": process/fix_alpha_border=true");
                Assert.That(importer.npotScale, Is.EqualTo(TextureImporterNPOTScale.None), path + ": process/size_limit=0");
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                Assert.That(texture.format, Is.EqualTo(TextureFormat.RGBA32).Or.EqualTo(TextureFormat.RGB24), path + ": the PNG's own texels");
            }
        }

        /// After `uwrun setup`: every slot of the Adaptive icon has Godot's background and foreground, every Legacy and
        /// Round slot its main icon (ProjectSetup.Check refuses a build otherwise).
        [Test]
        public void EveryAndroidIconSlotHoldsGodotsIcon()
        {
            Assert.That(ProjectSetupIcons.Check(), Is.Empty);
            foreach ((PlatformIconKind kind, string[] layers) in ProjectSetupIcons.Wanted())
            {
                PlatformIcon[] icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind);
                Assert.That(icons, Is.Not.Empty, kind + ": its slots");
                foreach (PlatformIcon icon in icons)
                    Assert.That(icon.GetTextures().Select(t => AssetDatabase.GetAssetPath(t)), Is.EqualTo(layers),
                        kind + " " + icon.width + " px");
            }
            Assert.That(ProjectSetupIcons.Wanted().First().layers,
                Is.EqualTo(new[] { ProjectSetupIcons.Background, ProjectSetupIcons.Foreground }),
                "Unity's adaptive layers are Background, then Foreground");
        }

        /// ProjectSetup's Apply and Check take the icons in (one line each: `uwrun setup` sets them, a build checks them).
        [Test]
        public void ProjectSetupSetsAndChecksTheIcons()
        {
            string setup = File.ReadAllText("Assets/WolfArena/Scripts/Editor/ProjectSetup.cs");
            int apply = setup.IndexOf("public static void Apply()", StringComparison.Ordinal);
            int check = setup.IndexOf("public static List<string> Check()", StringComparison.Ordinal);
            Assert.That(apply >= 0 && check > apply, Is.True, "ProjectSetup.Apply, then ProjectSetup.Check");
            Assert.That(setup.IndexOf("ProjectSetupIcons.Apply();", apply, StringComparison.Ordinal), Is.InRange(apply, check),
                "ProjectSetup.Apply sets the icons");
            int next = setup.IndexOf("public static", check + 1, StringComparison.Ordinal);
            Assert.That(setup.IndexOf("ProjectSetupIcons.Check()", check, StringComparison.Ordinal), Is.InRange(check, next),
                "ProjectSetup.Check checks them");
        }

        static string NewGradleProject(bool launcherIcons, bool libraryIcons)
        {
            string root = Path.Combine(Path.GetTempPath(), "wa_icons_" + Guid.NewGuid().ToString("N"));
            string library = Path.Combine(root, "unityLibrary");
            Directory.CreateDirectory(Path.Combine(library, "src", "main", "res", "values"));
            Directory.CreateDirectory(Path.Combine(root, "launcher", "src", "main", "res", "values"));
            foreach ((string module, bool icons) in new[] { (Path.Combine(root, "launcher"), launcherIcons), (library, libraryIcons) })
            {
                if (!icons)
                    continue;
                string anydpi = Path.Combine(module, "src", "main", "res", "mipmap-anydpi-v26");
                Directory.CreateDirectory(anydpi);
                File.WriteAllText(Path.Combine(anydpi, "app_icon.xml"), UnityAdaptiveIcon);
                File.WriteAllText(Path.Combine(anydpi, "app_icon_round.xml"), UnityAdaptiveIcon);
                string mdpi = Path.Combine(module, "src", "main", "res", "mipmap-mdpi");
                Directory.CreateDirectory(mdpi);
                File.WriteAllText(Path.Combine(mdpi, "not_an_icon.xml"), "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<resources/>");
            }
            return library;
        }

        /// An adaptive icon's layers: "element @drawable", in their order.
        static List<string> Layers(string path)
        {
            var doc = new System.Xml.XmlDocument();
            doc.Load(path);
            Assert.That(doc.DocumentElement.LocalName, Is.EqualTo("adaptive-icon"), path);
            var layers = new List<string>();
            foreach (System.Xml.XmlNode node in doc.DocumentElement.ChildNodes)
                if (node is System.Xml.XmlElement e)
                    layers.Add(e.LocalName + " " + e.GetAttribute("drawable", "http://schemas.android.com/apk/res/android"));
            return layers;
        }

        /// IconsMonochrome on a Gradle project as Unity generates it: each adaptive icon gets the monochrome layer once,
        /// its module the PNG (Godot's file, at xxxhdpi), whatever else is there stays.
        [Test]
        public void TheMonochromeLayerGoesIntoEachAdaptiveIcon()
        {
            byte[] png = File.ReadAllBytes(ProjectSetupIcons.Monochrome);
            string library = NewGradleProject(launcherIcons: true, libraryIcons: false);
            string root = Path.GetDirectoryName(library);
            try
            {
                List<string> icons = IconsMonochrome.AddTo(library, png);
                Assert.That(icons.Select(i => Path.GetFileName(i)).OrderBy(n => n, StringComparer.Ordinal),
                    Is.EqualTo(new[] { "app_icon.xml", "app_icon_round.xml" }));
                string res = Path.Combine(root, "launcher", "src", "main", "res");
                foreach (string name in new[] { "app_icon.xml", "app_icon_round.xml" })
                    Assert.That(Layers(Path.Combine(res, "mipmap-anydpi-v26", name)), Is.EqualTo(new[]
                    {
                        "background @mipmap/ic_launcher_background", "foreground @mipmap/ic_launcher_foreground",
                        "monochrome @mipmap/ic_launcher_monochrome",
                    }), name + ": Unity's two layers, then the monochrome one");
                Assert.That(File.ReadAllBytes(Path.Combine(res, "mipmap-xxxhdpi", "ic_launcher_monochrome.png")), Is.EqualTo(png));
                Assert.That(Directory.Exists(Path.Combine(library, "src", "main", "res", "mipmap-xxxhdpi")), Is.False,
                    "the PNG goes into the module whose icon names it");
                // a second build over the same project adds nothing
                IconsMonochrome.AddTo(library, png);
                Assert.That(Layers(Path.Combine(res, "mipmap-anydpi-v26", "app_icon.xml")), Has.Count.EqualTo(3), "once");
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Test]
        public void AnAdaptiveIconInEitherModuleGetsTheLayer()
        {
            byte[] png = File.ReadAllBytes(ProjectSetupIcons.Monochrome);
            string library = NewGradleProject(launcherIcons: false, libraryIcons: true);
            string root = Path.GetDirectoryName(library);
            try
            {
                Assert.That(IconsMonochrome.AddTo(library, png), Has.Count.EqualTo(2));
                Assert.That(File.Exists(Path.Combine(library, "src", "main", "res", "mipmap-xxxhdpi", "ic_launcher_monochrome.png")), Is.True);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Test]
        public void AGradleProjectWithoutAnAdaptiveIconStopsTheBuild()
        {
            string library = NewGradleProject(launcherIcons: false, libraryIcons: false);
            try
            {
                Assert.Throws<InvalidDataException>(() => IconsMonochrome.AddTo(library, new byte[] { 1 }));
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(library), true);
            }
        }
    }
}
