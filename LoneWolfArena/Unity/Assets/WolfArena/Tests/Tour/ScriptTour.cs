// The qa lane (STEP 1): a script test of the harness (Godot: res://tests/<name>.gd, whose run(autotest) coroutine
// scripts/autotest.gd awaits; pin f469903) as a C# class: a ScriptTour with [GodotScript("res://tests/<name>.gd")], so
// --autotest=script:res://tests/<name>.gd (here LW_AUTOTEST, AutoTourEntry) finds its port by the Godot path.
// Engine-free (Unity compiles it into WolfArena.Tour.Tests, dotnet into Dotnet/WolfArena.Tour.Tests); the tours
// themselves use AutoTour's engine helpers.
using System;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace WolfArena.Tour.Tests
{
    /// <summary>
    /// The Godot script a ScriptTour ports (its res://tests/ path, as the harness is given it). The source file is the
    /// compiler's (CallerFilePath): the harness watches Run() there (ScriptErrors.Watch).
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
    public sealed class GodotScriptAttribute : Attribute
    {
        public readonly string Path;
        public readonly string SourceFile;

        public GodotScriptAttribute(string path, [CallerFilePath] string sourceFile = "")
        {
            Path = path ?? "";
            SourceFile = AutoTour.ProjectFile(sourceFile);
        }
    }

    /// <summary>
    /// A script test: Run(at) is its run(autotest), a coroutine that ends with `yield return Gave(failed)` (the number
    /// of its checks that failed; 0: all passed). Its helpers are coroutines it awaits with `yield return Helper()`
    /// (TourDriver). Made new for each run, as Godot's scr.new().
    /// </summary>
    public abstract class ScriptTour
    {
        public abstract IEnumerator Run(AutoTour at);

        /// <summary>`return value` in a coroutine of the tour (TourDriver ends the coroutine there).</summary>
        protected static TourResult Gave(object value) => new TourResult(value);

        /// <summary>The Godot path this tour ports ("" without a GodotScript).</summary>
        public string ScriptPath => Script(GetType())?.Path ?? "";

        /// <summary>Its source file as stack traces name it ("Assets/WolfArena/Tests/Tour/&lt;File&gt;.cs").</summary>
        public string SourceFile => Script(GetType())?.SourceFile ?? "";

        static GodotScriptAttribute Script(Type type) => type.GetCustomAttribute<GodotScriptAttribute>(false);

        /// <summary>
        /// load(path) and scr.new(): the ScriptTour of `assembly` (default: the harness's) that ports the script at `path`,
        /// made new; null when none does (the harness logs "cannot load &lt;path&gt;"), or it cannot be made.
        /// </summary>
        public static ScriptTour Load(string path, Assembly assembly = null)
        {
            assembly ??= typeof(ScriptTour).Assembly;
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                types = e.Types;
            }
            foreach (Type type in types)
            {
                if (type == null || type.IsAbstract || !typeof(ScriptTour).IsAssignableFrom(type))
                    continue;
                GodotScriptAttribute script = Script(type);
                if (script == null || !string.Equals(script.Path, path, StringComparison.Ordinal))
                    continue;
                ConstructorInfo make = type.GetConstructor(Type.EmptyTypes);
                if (make == null)
                    return null;
                try
                {
                    return (ScriptTour)make.Invoke(null);
                }
                catch (TargetInvocationException)
                {
                    return null;
                }
            }
            return null;
        }
    }
}
