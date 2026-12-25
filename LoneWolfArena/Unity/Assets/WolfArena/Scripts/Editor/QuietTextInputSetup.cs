// Assets/WolfArena/Scripts/Editor/QuietTextInputSetup.cs. What a player types stays out of the phone's own log. Unity's Game
// Activity takes a text field's text through Google's text input library (androidx.games:games-activity, the package
// com.google.androidgamesdk.gametextinput), which logs each step of it for debugging (Log.d, a few Log.i), the text included.
// Nothing at run time turns that off, so a hardened build (every release build, and a test APK with WA_HARDEN=1:
// ReleaseHardening) leaves those calls out:
//   - the launcher module's build.gradle gets a class visitor of the Android Gradle plugin's own instrumentation: in that one
//     package a call of Log.v, Log.d or Log.i becomes the 0 it would answer. Its other code, its warnings and errors, and every
//     other class of the APK stay as they were compiled: no class, method or field goes away or is renamed, so what Unity and
//     its native code look up by name is there (R8's -assumenosideeffects would need the whole APK minified for the same);
//   - so does the test-world build with money (ReleaseMode.TestMoneyVariable), which is no hardened one: its players type their UPI
//     IDs and their chats into it;
//   - any other test build keeps them (what a text field gets is there to read when a phone's keyboard is looked at).
// Unity's post-generate step, callbackOrder 3 (after the manifest steps; it changes build.gradle alone). Unity keeps the
// generated project between builds, so the step first takes an earlier build's block away. Tools/build_apk.sh checks the APK
// (check_java_log): no such call is left in the library's classes, and the library is there under that name.
// Tests: Tests/Editor/QuietTextInputSetupTests.cs.
using System;
using System.IO;
using UnityEditor.Android;

namespace WolfArena.EditorTools
{
    /// <summary>The text input library's log lines, left out of a hardened build: see the file's head.</summary>
    public sealed class QuietTextInputSetup : IPostGenerateGradleAndroidProject
    {
        /// <summary>The library's package, as the class visitor finds its classes (a trailing dot: no other package begins so).</summary>
        public const string Library = "com.google.androidgamesdk.gametextinput.";

        /// <summary>The first line of what this step adds to the launcher module's build.gradle.</summary>
        public const string Begin = "// >>> Wolf Arena (QuietTextInputSetup): what a player types stays out of the phone's log";

        /// <summary>The last line of it.</summary>
        public const string End = "// <<< Wolf Arena (QuietTextInputSetup)";

        /// <summary>The plugin whose androidComponents the block uses: the launcher module's.</summary>
        const string Plugin = "com.android.application";

        // Groovy, for the Android Gradle plugin 9.1 Unity 6.3 generates its project for (its classes are on the script's class
        // path with ASM's). COPY_FRAMES: every class outside the library is copied as it is.
        const string Block = Begin + @"
abstract class WolfArenaQuietText implements com.android.build.api.instrumentation.AsmClassVisitorFactory<com.android.build.api.instrumentation.InstrumentationParameters.None> {
    @Override
    boolean isInstrumentable(com.android.build.api.instrumentation.ClassData data) {
        return data.className.startsWith('" + Library + @"')
    }

    @Override
    org.objectweb.asm.ClassVisitor createClassVisitor(com.android.build.api.instrumentation.ClassContext context, org.objectweb.asm.ClassVisitor next) {
        return new WolfArenaQuietClass(instrumentationContext.apiVersion.get(), next)
    }
}

class WolfArenaQuietClass extends org.objectweb.asm.ClassVisitor {
    WolfArenaQuietClass(int api, org.objectweb.asm.ClassVisitor next) {
        super(api, next)
    }

    @Override
    org.objectweb.asm.MethodVisitor visitMethod(int access, String name, String descriptor, String signature, String[] exceptions) {
        return new WolfArenaQuietMethod(api, super.visitMethod(access, name, descriptor, signature, exceptions))
    }
}

class WolfArenaQuietMethod extends org.objectweb.asm.MethodVisitor {
    WolfArenaQuietMethod(int api, org.objectweb.asm.MethodVisitor next) {
        super(api, next)
    }

    @Override
    void visitMethodInsn(int opcode, String owner, String name, String descriptor, boolean isInterface) {
        if (owner == 'android/util/Log' && name in ['v', 'd', 'i'] && descriptor == '(Ljava/lang/String;Ljava/lang/String;)I') {
            super.visitInsn(org.objectweb.asm.Opcodes.POP2)
            super.visitInsn(org.objectweb.asm.Opcodes.ICONST_0)
        } else {
            super.visitMethodInsn(opcode, owner, name, descriptor, isInterface)
        }
    }
}

androidComponents {
    onVariants(selector().all(), { variant ->
        variant.instrumentation.transformClassesWith(WolfArenaQuietText, com.android.build.api.instrumentation.InstrumentationScope.ALL) {}
        variant.instrumentation.setAsmFramesComputationMode(com.android.build.api.instrumentation.FramesComputationMode.COPY_FRAMES)
    })
}
" + End + "\n";

        public int callbackOrder => 3;

        /// <summary>Unity passes the unityLibrary module's folder; the launcher module is beside it.</summary>
        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
        {
            Apply(Path.Combine(unityLibraryPath, "..", "launcher", "build.gradle"),
                ReleaseHardening.InForce || Environment.GetEnvironmentVariable(ReleaseMode.TestMoneyVariable) == "1");
        }

        /// <summary>
        /// The launcher module's build.gradle for a build that leaves the lines out (`hardened`: the block at its end, once) or for
        /// any other (Unity's own text). Running it again changes nothing. Stops the build (InvalidDataException) when the file is not an app
        /// module's, or holds half a block.
        /// </summary>
        public static void Apply(string launcherGradle, bool hardened)
        {
            if (!File.Exists(launcherGradle))
                throw new FileNotFoundException("WOLFARENA: no build.gradle of the launcher module to leave the text input library's log lines out in",
                    launcherGradle);
            string text = File.ReadAllText(launcherGradle);
            string own = WithoutBlock(text, launcherGradle);
            if (hardened && own.IndexOf(Plugin, System.StringComparison.Ordinal) < 0)
                throw new InvalidDataException("WOLFARENA: " + launcherGradle + " does not apply " + Plugin
                    + ": the text input library's log lines cannot be left out there");
            string wanted = hardened ? own + (own.EndsWith("\n", System.StringComparison.Ordinal) ? "" : "\n") + Block : own;
            if (wanted != text)
                File.WriteAllText(launcherGradle, wanted);
        }

        static string WithoutBlock(string text, string path)
        {
            int from = text.IndexOf(Begin, System.StringComparison.Ordinal);
            if (from < 0)
                return text;
            int to = text.IndexOf(End, from, System.StringComparison.Ordinal);
            if (to < 0)
                throw new InvalidDataException("WOLFARENA: " + path + " has the line '" + Begin + "' without '" + End + "'");
            return text.Substring(0, from) + text.Substring(to + End.Length).TrimStart('\r', '\n');
        }
    }
}
