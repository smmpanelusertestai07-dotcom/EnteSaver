// Foundation lane: Assets/WolfArena/Scripts/Core.Rules/ScriptError.cs, assembly WolfArena.Core.Rules (engine-free).
// The GDScript runtime errors the ported rules scripts reproduce. When a GDScript function hits one (a missing
// dictionary key, an == Godot has no rule for, an index out of bounds), Godot's editor and a debug build stop that
// function there, print
//     SCRIPT ERROR: <what>
//               at: <function> (<file>:<line>)
// and the function returns its return type's default ({}, "", false, 0, 0.0, []); its caller goes on with that.
// That is what the goldens hold (make_rules.gd runs in the editor, PLAN 3.5's reference build; its Logger records
// each error with the case that made it, and the tests check these lines against it) and what the port does. The
// lines go to the game's log (Services' ILog) when one is registered; without one (dotnet tests, early start) they
// are dropped, as WolfArena.Core's own Godot errors are.
// A RELEASE EXPORT (the shipped Godot game) prints nothing there and mostly goes on: a missing key gives null and
// the function goes on; an == with operand types Godot has no rule for gives null, or leaves the function with null
// (even a typed one) when that line meets those types first, so it depends on what the line ran before (GV.cs).
// Of room_rules.json's 1878 rows, the 211 that hold such an error are the rows a release export answers otherwise
// (no log; 126 of them other values too), and every one comes from rules whose ammo, walls or frags is not a bool,
// which no build of the game writes (RoomRulesGoldenTests.ScriptErrorsComeOnlyFromRulesNoBuildWrites keeps it so).
// Which build the port follows there is the integrator's call (review round 4: an open point); until it is made,
// the editor's, as the goldens.
using WolfArena.Core;

namespace WolfArena.Core.Rules
{
    internal static class ScriptError
    {
        /// Godot's text of a GDScript runtime error in `function` (Godot's name for it: a static function by its
        /// name, a method as "Class.method") at `line` of `file` (res://...).
        internal static string Text(string what, string function, string file, string line) =>
            "SCRIPT ERROR: " + what + "\n          at: " + function + " (" + file + ":" + line + ")";

        internal static void Report(string what, string function, string file, string line)
        {
            if (Services.TryGet<ILog>(out var log)) log.Error(Text(what, function, file, line));
        }

        /// The error of `d.key` / `d[key]` on a Dictionary without that key.
        internal static string NoKey(string key) =>
            "Invalid access to property or key '" + key + "' on a base object of type 'Dictionary'.";
    }
}
