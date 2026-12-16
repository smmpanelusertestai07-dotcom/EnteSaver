// The qa lane (STEP 4): tests/perf_bodies.gd (pin f706aaf), the engine-free half of what the outfits with a body of their
// own cost a SQUAD frame against today's outfits (a renderer's run: tools/qa/capture.sh): the sets of outfits worn by
// the eight fighters, the order they are worn in (LW_PERF_FIRST first), the level the match starts on (LW_PERF_LEVEL),
// where the eight stand in front of the player's camera, the frame's cost (the largest of FRAMES frames), the budget
// check (NEW no dearer than TODAY on LOW and MEDIUM), the texture memory check and the lines it logs, byte for byte. The
// run: PerfBodies.cs. Engine-free: Unity compiles it into WolfArena.Tour.Tests, dotnet into Dotnet/WolfArena.Tour.Tests
// (PerfBodiesRulesTests).
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public static class PerfBodiesRules
    {
        /// <summary>SETS' keys, in their order.</summary>
        public static readonly ReadOnlyCollection<string> SET_NAMES = Array.AsReadOnly(new[] { "today", "new", "rookie", "mixed", "game" });

        static readonly string[][] SetOutfits =
        {
            new[] { "wolf", "desert", "neon", "shadow", "royal", "default", "desert", "neon" },
            new[] { "wolf", "blaze", "phantom", "strike", "blaze", "phantom", "strike", "blaze" },
            new[] { "default", "desert", "neon", "shadow", "royal", "default", "desert", "neon" },
            new[] { "default", "blaze", "phantom", "strike", "blaze", "phantom", "strike", "blaze" },
            new string[0],                                   // (the bots' outfits as the game picks them: the run)
        };

        /// <summary>The sets worn with bodies on.</summary>
        public static readonly ReadOnlyCollection<string> WITH_BODIES = Array.AsReadOnly(new[] { "new", "mixed", "game" });

        public const double TEX_SLACK_MIB = 0.5;

        public static readonly ReadOnlyCollection<string> ALONE = Array.AsReadOnly(new[]
            { "default", "desert", "neon", "shadow", "royal", "wolf|today", "wolf", "blaze", "phantom", "strike" });

        public static readonly ReadOnlyCollection<string> LEVELS = Array.AsReadOnly(new[] { "LOW", "MEDIUM", "HIGH" });

        /// <summary>Frames counted per measure (the largest kept).</summary>
        public const int FRAMES = 4;

        /// <summary>The fighters of a SQUAD training match (4 against 4).</summary>
        public const int FIGHTERS = 8;

        /// <summary>The player's spot: the navigation's closest point to this (Godot space) ...</summary>
        public static readonly GVec3 BASE = new GVec3(0f, 0f, 5.2f);

        /// <summary>... and the lone outfit's, ahead of it.</summary>
        public static readonly GVec3 LONE = new GVec3(0f, 0f, -4.5f);

        /// <summary>A set's outfits (a copy; "game" starts empty).</summary>
        public static List<string> Set(string name) => new List<string>(SetOutfits[SetIndex(name)]);

        static int SetIndex(string name)
        {
            int i = SET_NAMES.IndexOf(name);
            if (i < 0)
                throw new KeyNotFoundException("PERF: no set " + name);
            return i;
        }

        /// <summary>All the sets (SETS.duplicate(true)).</summary>
        public static Dictionary<string, List<string>> Sets()
        {
            var sets = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (string name in SET_NAMES)
                sets[name] = Set(name);
            return sets;
        }

        /// <summary>The sets in the order they are worn: LW_PERF_FIRST first when it names one, then the rest in SETS' order.</summary>
        public static List<string> Order(string first)
        {
            var order = new List<string>();
            if (SET_NAMES.Contains(first ?? ""))
                order.Add(first);
            foreach (string k in SET_NAMES)
                if (!order.Contains(k))
                    order.Add(k);
            return order;
        }

        /// <summary>LW_PERF_LEVEL: the graphics level the match starts on, 0 LOW or 1 MEDIUM (the default); not stripped.</summary>
        public static long Level(Func<string, string> env)
        {
            string v = env("LW_PERF_LEVEL") ?? "";
            return v != "" ? GMath.Clampi(GStr.ToInt(v), 0, 1) : 1;
        }

        /// <summary>GAME's outfits before the match: the player in ROOKIE ("default"), bot i in picks[i % picks.size()]
        /// (`picks`: BundleBody.bot_bundles(level)).</summary>
        public static List<string> GameSet(IReadOnlyList<string> picks)
        {
            var set = new List<string>();
            for (int i = 0; i < FIGHTERS; i++)
                set.Add(i == 0 ? "default" : picks[i % picks.Count]);
            return set;
        }

        /// <summary>Where the other fighter i stands (before the navigation's closest point): two rows of four in front of
        /// the player at `spot`, the second row farther and shifted half a place.</summary>
        public static GVec3 Spot(GVec3 spot, int i)
        {
            int row = i < 4 ? 0 : 1;
            int col = i % 4;
            return spot + new GVec3((float)(-2.4 + col * 1.6 + row * 0.8), 0f, (float)(-4.5 - row * 3.0));
        }

        /// <summary>_check's line: "ok    " or "FAIL  " and what was checked.</summary>
        public static string CheckLine(bool ok, string what) => (ok ? "ok    " : "FAIL  ") + what;

        public static string SquadWhat(long slots) => GStr.Format("a SQUAD training match: 8 fighters (%d)", slots);

        /// <summary>A SQUAD started on `level` below BundleBody.BOT_BODIES_FROM dresses no bot in a body.</summary>
        public static string NoBodyWhat(long level, List<object> dressed) =>
            GStr.Format("a SQUAD started on %s: no bot in a body (%s)", LEVELS[(int)level], GV.Str(dressed));

        /// <summary>A fighter's outfit in the worn line: its bundle, "*" when it wears a body.</summary>
        public static string WornEntry(string bundle, bool body) => bundle + (body ? "*" : "");

        public static string WornLine(string set, List<object> worn) => GStr.Format("PERF set %s worn %s (* = a body)", set, GV.Str(worn));

        public static string WornWhat(string set) => GStr.Format("set %s: every fighter wears its outfit", set);

        /// <summary>
        /// _all_worn: each fighter wears its outfit (`bundles`: model.bundle), with a body exactly when the set is worn with
        /// bodies on and the outfit has one (`hasBody`: model.bundle_body's key is not ""; `keyOf`: BundleBody.key_of, asked
        /// only with bodies on).
        /// </summary>
        public static bool AllWorn(IReadOnlyList<string> bundles, Func<int, bool> hasBody, IReadOnlyList<string> outfits, bool bodies,
            Func<string, string> keyOf)
        {
            for (int i = 0; i < bundles.Count; i++)
            {
                if (bundles[i] != outfits[i] || hasBody(i) != (bodies && keyOf(bundles[i]) != ""))
                    return false;
            }
            return true;
        }

        public static string CostKey(string set, long level) => GStr.Format("%s %d", set, level);

        public static string SquadTag(string set, long level) => GStr.Format("squad8 %s %s", set, LEVELS[(int)level]);

        public static string NoneTag(long level) => GStr.Format("none %s", LEVELS[(int)level]);

        public static string AloneTag(string id, long level) => GStr.Format("alone %s %s", id, LEVELS[(int)level]);

        /// <summary>The shot of a set on a level: perf_squad8_&lt;set&gt;_&lt;level, lower case&gt;.</summary>
        public static string ShotName(string set, long level) => GStr.Format("perf_squad8_%s_%s", set, GStr.ToLower(LEVELS[(int)level]));

        /// <summary>A frame's cost: the largest draw calls, primitives and objects of the frames measured.</summary>
        public sealed class Cost
        {
            public long DrawCalls;
            public long Primitives;
            public long Objects;

            public void Take(long drawCalls, long primitives, long objects)
            {
                Objects = GMath.Maxi(Objects, objects);
                DrawCalls = GMath.Maxi(DrawCalls, drawCalls);
                Primitives = GMath.Maxi(Primitives, primitives);
            }
        }

        /// <summary>_measure's line (`textureBytes`: the texture memory monitor).</summary>
        public static string MeasureLine(string tag, Cost c, double textureBytes) =>
            GStr.Format("PERF %s draw_calls=%d primitives=%d objects=%d texture_mem=%.1f MiB", tag, c.DrawCalls, c.Primitives, c.Objects,
                textureBytes / 1048576.0);

        public static string TextureLine(string set, double textureMib, double videoBytes) =>
            GStr.Format("PERF texture memory with only set %s ever worn: %.1f MiB (video memory %.1f MiB)", set, textureMib,
                videoBytes / 1048576.0);

        /// <summary>LW_PERF_TEX_MAX: the first set's texture memory no more than the cap (MiB) and the monitor's noise.</summary>
        public static bool TextureOk(double textureMib, string cap) => textureMib <= GStr.ToFloat(cap) + TEX_SLACK_MIB;

        public static string TextureWhat(string set, long startLevel, double textureMib, string cap) =>
            GStr.Format("set %s, the match started on %s: texture memory %.1f MiB, no more than %.1f (+%.1f)", set,
                LEVELS[(int)startLevel], textureMib, GStr.ToFloat(cap), TEX_SLACK_MIB);

        /// <summary>The lane's budget: NEW costs a frame no more draw calls and no more primitives than TODAY.</summary>
        public static bool BudgetOk(Cost today, Cost neu) => neu.DrawCalls <= today.DrawCalls && neu.Primitives <= today.Primitives;

        public static string BudgetWhat(long level, Cost today, Cost neu) =>
            GStr.Format("SQUAD on %s: the new outfits cost no more than today's (draw calls %d vs %d, primitives %d vs %d)",
                LEVELS[(int)level], neu.DrawCalls, today.DrawCalls, neu.Primitives, today.Primitives);

        /// <summary>An ALONE entry: "&lt;outfit&gt;|today" is worn with bodies off.</summary>
        public static bool AloneBodies(string id) => !id.EndsWith("|today", StringComparison.Ordinal);

        /// <summary>An ALONE entry's outfit (id.get_slice("|", 0)).</summary>
        public static string AloneOutfit(string id)
        {
            int bar = id.IndexOf('|');
            return bar < 0 ? id : id.Substring(0, bar);
        }

        public static string AloneLine(string id, long level, Cost m, Cost empty) =>
            GStr.Format("PERF character %s %s: draw_calls=%d primitives=%d (its frame minus the empty one)", id, LEVELS[(int)level],
                m.DrawCalls - empty.DrawCalls, m.Primitives - empty.Primitives);

        public static string DoneLine(long fails) => GStr.Format("PERF done: %d failed", fails);
    }
}
