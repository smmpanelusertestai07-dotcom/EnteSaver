// Assets/WolfArena/Scripts/Editor/BuildStampSetup.cs. A phone's log says which code it ran: the app's first line in it, in every
// kind of build (a release too, whose own log lines ReleaseLog drops), names the commit the APK was built from and its build
// number, under the tag of Unity's own lines (logcat -s Unity):
//     WolfArena: built from 1a2b3c4d, build 1002 (1.14.1-unity.2)
//     WolfArena: built from 1a2b3c4d and changes that are in no commit, build 1002 (1.14.1-unity.2)
// The commit comes from the build tool: uwrun gives an APK build's Editor the short sha of the worktree's HEAD as WA_COMMIT,
// with "+changes" when the project's folder holds a file that is not as in that commit (Tools/uwrun.sh: commit_of); without it
// (a build started by hand) the line says that nobody named the commit. The build number and its name are what the APK is
// stamped with (ReleaseMode). Tools/build_apk.sh prints the APK's line, and a release without its commit is refused there.
// The line is written by the launcher module's Application class, made here for each build: Android makes it before any
// activity, so the line stands even when Unity's player fails to start. Unity's post-generate step, callbackOrder 3: after the
// manifest steps. Tests: Tests/Editor/BuildStampSetupTests.cs.
using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml;
using UnityEditor;
using UnityEditor.Android;

namespace WolfArena.EditorTools
{
    /// <summary>The app's first line in the phone's log: the commit it was built from and its build number (the file's head).</summary>
    public sealed class BuildStampSetup : IPostGenerateGradleAndroidProject
    {
        /// <summary>The environment variable with the commit: a short sha, or a short sha and Changes; empty or not set: not known.</summary>
        public const string CommitVariable = "WA_COMMIT";

        /// <summary>What follows the sha when the project was not as in that commit.</summary>
        public const string Changes = "+changes";

        /// <summary>The Java package of the class this step writes (the game's own, whatever the app's package is).</summary>
        public const string Package = "com.lonewolf.arena.build";

        /// <summary>The class: the launcher module's Application.</summary>
        public const string ClassName = "StampedApplication";

        /// <summary>The line's tag in the phone's log: Unity's.</summary>
        public const string LogTag = "Unity";

        const string AndroidNs = "http://schemas.android.com/apk/res/android";

        public int callbackOrder => 3;

        /// <summary>Unity passes the unityLibrary module's folder; the launcher module is beside it.</summary>
        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
        {
            Apply(Path.Combine(unityLibraryPath, "..", "launcher"), Line(Environment.GetEnvironmentVariable(CommitVariable),
                PlayerSettings.Android.bundleVersionCode, PlayerSettings.bundleVersion));
        }

        /// <summary>
        /// The line for a commit (CommitVariable's value, null or "" when nobody named one), a build number and its name.
        /// Throws for a commit or a name of any other form (a typo never builds an APK whose log says something wrong).
        /// </summary>
        public static string Line(string commit, int code, string name)
        {
            string from;
            if (string.IsNullOrEmpty(commit))
                from = "a commit nobody named";
            else if (Regex.IsMatch(commit, @"\A[0-9a-f]{7,16}\z"))
                from = commit;
            else if (Regex.IsMatch(commit, @"\A[0-9a-f]{7,16}\+changes\z"))
                from = commit.Substring(0, commit.Length - Changes.Length) + " and changes that are in no commit";
            else
                throw new ArgumentException(CommitVariable + " must be a commit's short sha (7 to 16 hex digits), with '" + Changes
                                            + "' when the project is not as in it, not '" + commit + "'");
            if (name == null || !Regex.IsMatch(name, @"\A[0-9A-Za-z._-]{1,64}\z"))
                throw new ArgumentException("the version name must be letters, digits, '.', '_' and '-', not '" + name + "'");
            return "WolfArena: built from " + from + ", build " + code.ToString(CultureInfo.InvariantCulture) + " (" + name + ")";
        }

        /// <summary>The Java class that writes the line (Line's text: no quote, backslash or line end) when the app starts.</summary>
        public static string Source(string line)
        {
            return "package " + Package + ";\n\n"
                + "import android.app.Application;\nimport android.util.Log;\n\n"
                + "// Written for each build by BuildStampSetup.cs: the phone's log says which code this app was built from.\n"
                + "public final class " + ClassName + " extends Application {\n"
                + "    @Override\n    public void onCreate() {\n        super.onCreate();\n"
                + "        Log.i(\"" + LogTag + "\", \"" + line + "\");\n    }\n}\n";
        }

        /// <summary>
        /// Writes the class into the launcher module (`launcher`: its folder) and names it as the application's class in the
        /// module's manifest. Running it again with the same line changes nothing. Stops the build (InvalidDataException) when
        /// the manifest has no application element or names another class.
        /// </summary>
        public static void Apply(string launcher, string line)
        {
            string manifest = Path.Combine(launcher, "src", "main", "AndroidManifest.xml");
            if (!File.Exists(manifest))
                throw new FileNotFoundException("WOLFARENA: no launcher manifest to name the app's build stamp in", manifest);
            var doc = new XmlDocument { PreserveWhitespace = true };
            doc.Load(manifest);
            if (!(doc.SelectSingleNode("/manifest/application") is XmlElement application))
                throw new InvalidDataException("WOLFARENA: " + manifest + " has no <application>");
            string ours = Package + "." + ClassName;
            string named = application.GetAttribute("name", AndroidNs);
            if (named.Length > 0 && named != ours)
                throw new InvalidDataException("WOLFARENA: " + manifest + " names the application class " + named
                    + ": the build stamp (" + ours + ") has no place there");
            string folder = Path.Combine(launcher, "src", "main", "java", Path.Combine(Package.Split('.')));
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, ClassName + ".java");
            string source = Source(line);
            if (!File.Exists(file) || File.ReadAllText(file) != source)
                File.WriteAllText(file, source);
            if (named == ours)
                return;
            XmlAttribute name = doc.CreateAttribute("android", "name", AndroidNs);
            name.Value = ours;
            application.SetAttributeNode(name);
            doc.Save(manifest);
        }
    }
}
