// The sp-release lane: Assets/WolfArena/Scripts/Editor/LauncherAliasSetup.cs. THE UPDATE OVER THE GODOT GAME: its icons
// on the home screen. Every Godot release of the game (1.0.0 to 1.14.1: project.godot's config/features is "4.7" in each,
// Godot 4.7.2's Android template; aapt on the 1.13.0 APK) is started by the activity-alias com.godot.game.GodotAppLauncher
// (action MAIN, categories DEFAULT and LAUNCHER, exported) over its activity com.godot.game.GodotApp (not exported, no
// intent filter, so nothing outside the game can start it): an icon a player put on the home screen holds that alias's
// component, com.lonewolf.arena/com.godot.game.GodotAppLauncher. The Unity release updates the game in place (the same
// package and key), and a launcher that keeps an icon's component finds it again only when the update still has it. So
// this step makes the Unity game's launcher entry an alias of that name over Unity's activity, as the Godot template does
// over GodotApp: the icons keep opening the game, and the game keeps one icon.
//   - The launcher intent filter (action MAIN, category LAUNCHER) moves from Unity's activity (UnityPlayerGameActivity, in
//     the unityLibrary manifest) to the alias, declared right after it (Android wants an alias's target activity before
//     the alias), with the categories of the Godot alias (DEFAULT and LAUNCHER).
//   - Unity's activity is then not exported, as GodotApp: the alias is the one way in from outside the game
//     (SecurityManifestSetup, after this step, lets only the launcher be exported).
// Unity's post-generate step, callbackOrder 1: after AndroidManifestSetup (0), beside LanManifestSetup (1, which writes the
// launcher module's manifest only), before SecurityManifestSetup (2). Every APK gets it, the test app's too (one manifest
// for every build; the test app never had Godot icons, and the phone tests see the release's launcher entry).
// Tools/build_apk.sh checks the APK: its one launcher entry is this alias. Tests: Tests/Editor/LauncherAliasSetupTests.cs.
using System.Collections.Generic;
using System.IO;
using System.Xml;
using UnityEditor.Android;

namespace WolfArena.EditorTools
{
    /// <summary>The Godot game's launcher entry, kept for its home-screen icons: see the file's head.</summary>
    public sealed class LauncherAliasSetup : IPostGenerateGradleAndroidProject
    {
        const string AndroidNs = "http://schemas.android.com/apk/res/android";

        /// <summary>The Godot game's launcher entry (Godot 4.7.2's template): the component of every home-screen icon of the game.</summary>
        public const string GodotLauncher = "com.godot.game.GodotAppLauncher";

        /// <summary>The action of a launcher intent filter.</summary>
        public const string ActionMain = "android.intent.action.MAIN";

        /// <summary>The category the Godot alias has beside LAUNCHER.</summary>
        public const string CategoryDefault = "android.intent.category.DEFAULT";

        /// <summary>The category of a launcher intent filter: the home screen lists the component.</summary>
        public const string CategoryLauncher = "android.intent.category.LAUNCHER";

        public int callbackOrder => 1;

        /// <summary>Unity passes the unityLibrary module's folder; the launcher module is beside it.</summary>
        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
        {
            Apply(Path.Combine(unityLibraryPath, "src", "main", "AndroidManifest.xml"),
                Path.Combine(unityLibraryPath, "..", "launcher", "src", "main", "AndroidManifest.xml"));
        }

        /// <summary>
        /// The step on the unityLibrary manifest and the launcher module's (which may be missing): the one activity of the
        /// two with a launcher filter gets the Godot alias right after it, in its own manifest, and gives the alias its
        /// filter. Running it again changes nothing. Stops the build (InvalidDataException) when the two manifests do not
        /// hold exactly one launcher activity, or the alias's name is another component's.
        /// </summary>
        public static void Apply(string libraryManifest, string launcherManifest)
        {
            if (!File.Exists(libraryManifest))
                throw new FileNotFoundException("WOLFARENA: no unityLibrary manifest to put the Godot game's launcher entry in", libraryManifest);
            var files = new List<string> { libraryManifest };
            if (launcherManifest != null && File.Exists(launcherManifest))
                files.Add(launcherManifest);
            var docs = new List<XmlDocument>();
            XmlElement activity = null, filter = null, alias = null;
            int launchers = 0, aliasDoc = -1, activityDoc = -1;
            for (int i = 0; i < files.Count; i++)
            {
                var doc = new XmlDocument { PreserveWhitespace = true };
                doc.Load(files[i]);
                docs.Add(doc);
                if (!(doc.SelectSingleNode("/manifest/application") is XmlElement application))
                    continue;
                foreach (XmlNode node in application.ChildNodes)
                {
                    if (!(node is XmlElement component))
                        continue;
                    if (component.GetAttribute("name", AndroidNs) == GodotLauncher)
                    {
                        if (component.Name != "activity-alias" || alias != null)
                            throw new InvalidDataException("WOLFARENA: " + files[i] + " declares <" + component.Name + " android:name=\""
                                + GodotLauncher + "\">" + (alias != null ? " a second time" : "") + ": that name is the Godot game's "
                                + "launcher entry, the one alias LauncherAliasSetup declares");
                        alias = component;
                        aliasDoc = i;
                        continue;
                    }
                    if (component.Name != "activity")
                        continue;
                    var found = LauncherFilter(component);
                    if (found == null)
                        continue;
                    launchers++;
                    activity = component;
                    filter = found;
                    activityDoc = i;
                }
            }
            if (alias != null && launchers == 0)
            {
                if (LauncherFilter(alias) == null)
                    throw new InvalidDataException("WOLFARENA: " + files[aliasDoc] + ": the activity-alias " + GodotLauncher + " has no launcher intent filter");
                return;   // (done before: the alias is the launcher)
            }
            if (launchers != 1 || alias != null)
            {
                throw new InvalidDataException("WOLFARENA: the Android manifests hold " + launchers + " launcher activities"
                    + (alias != null ? " beside the alias " + GodotLauncher : "") + ": the game has one, Unity's activity, which "
                    + "LauncherAliasSetup makes the Godot game's launcher entry");
            }
            string target = activity.GetAttribute("name", AndroidNs);
            if (target.Length == 0)
                throw new InvalidDataException("WOLFARENA: " + files[activityDoc] + ": the launcher activity has no android:name");
            var owner = docs[activityDoc];
            var indent = activity.PreviousSibling as XmlWhitespace;
            Drop(filter);
            if (!HasChild(filter, "category", CategoryDefault))
            {
                var category = owner.CreateElement("category");
                SetAttribute(category, "android", "name", AndroidNs, CategoryDefault);
                var launcherCategory = Child(filter, "category", CategoryLauncher);
                var space = launcherCategory.PreviousSibling as XmlWhitespace;
                filter.InsertBefore(category, launcherCategory);
                if (space != null)
                    filter.InsertBefore(space.CloneNode(false), launcherCategory);
            }
            // (Unity's activity keeps any other filter it has, and then its android:exported for them; with none it is the
            // alias's target alone, as GodotApp)
            if (activity.SelectSingleNode("intent-filter") == null)
                SetAttribute(activity, "android", "exported", AndroidNs, "false");
            var entry = owner.CreateElement("activity-alias");
            SetAttribute(entry, "android", "name", AndroidNs, GodotLauncher);
            SetAttribute(entry, "android", "targetActivity", AndroidNs, target);
            SetAttribute(entry, "android", "exported", AndroidNs, "true");
            if (indent != null)
                entry.AppendChild(owner.CreateWhitespace(indent.Value + "  "));
            entry.AppendChild(filter);
            if (indent != null)
                entry.AppendChild(owner.CreateWhitespace(indent.Value));
            var parent = (XmlElement)activity.ParentNode;
            parent.InsertAfter(entry, activity);
            if (indent != null)
                parent.InsertAfter(indent.CloneNode(false), activity);
            owner.Save(files[activityDoc]);
        }

        /// <summary>The component's intent filter with action MAIN and category LAUNCHER (the home screen lists it), or null.</summary>
        public static XmlElement LauncherFilter(XmlElement component)
        {
            foreach (XmlNode node in component.ChildNodes)
            {
                if (node is XmlElement filter && filter.Name == "intent-filter"
                    && HasChild(filter, "action", ActionMain) && HasChild(filter, "category", CategoryLauncher))
                    return filter;
            }
            return null;
        }

        static bool HasChild(XmlElement parent, string elementName, string androidName)
        {
            return Child(parent, elementName, androidName) != null;
        }

        static XmlElement Child(XmlElement parent, string elementName, string androidName)
        {
            foreach (XmlNode node in parent.ChildNodes)
            {
                if (node is XmlElement e && e.Name == elementName && e.GetAttribute("name", AndroidNs) == androidName)
                    return e;
            }
            return null;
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

        /// <summary>Takes the element out of its parent with the indentation in front of it.</summary>
        static void Drop(XmlElement element)
        {
            var parent = element.ParentNode;
            if (element.PreviousSibling is XmlWhitespace indent)
                parent.RemoveChild(indent);
            parent.RemoveChild(element);
        }
    }
}
