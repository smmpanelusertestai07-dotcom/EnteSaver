// World lane (lanes/world.txt STEP 3, "effects.gd"; the review of b9d5d0c): WHEN the port's effects show, frame by
// frame, against Godot's: Goldens/World/fx_frames_60.json and fx_frames_30.json, made by Goldens/World/make_fx_frames.gd
// with the game's own effects.gd at 524c5cd (the pin 19eeff1's with its four fixes) at 60 and at 30 frames a second (the
// physics at 60 ticks), each
// effect made where the game makes it: in a physics step (FixedUpdate: Effects.InPhysics) or in a frame's process
// (Update). The replay: frame 0 is the frame an effect is made in; a frame is its physics step's calls, then its
// process's calls, then the runner's tick of one frame (1/60 or 1/30 s, the double Godot's delta is; a tick before
// frame 0 gives the runner the last frame's delta), then the reading (Godot reads each frame as it was drawn).
// Checked: the bursts' ages frame by frame and the frame they end in ("probes"), the place their particles come from
// and are drawn at ("place": where the burst stands, effects.gd 5406d55), the frames each thing of each function is
// drawn in ("calls"; eliminated()'s tag is not ported: Effects.cs says why), the explosion's ball (its scale and alpha)
// and light frame by frame, the hit splash's pool when splashes come faster than SPLASH_POOL ("splash": a reused
// sprite's old tween killed, effects.gd cba9c5a and 16bbdca; the new one's start values at its first step), and that
// the runner ticks after every game script of the frame (its execution order and LateUpdate).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Game.World;
using static WolfArena.Game.Tests.World.GodotChecks;
using static WolfArena.Game.Tests.World.WorldJson;

namespace WolfArena.Game.Tests.World
{
    public class EffectFramesTests
    {
        /// The SHA-256 of scripts/effects.gd at 524c5cd (its last commit 16bbdca), as EffectsTests has it.
        const string EFFECTS_GD_SHA256 = "b4ef432234523b44555f40cdea8fb87674940c766c56370b1d0231f4bfef013a";

        /// make_fx_frames.gd's PROBE_SPEED, PROBE_BOX and PLACE (Godot space) and its calls' places.
        const float PROBE_SPEED = 1f;
        static readonly Vector3 ProbeBox = new Vector3(0.001f, 0.001f, 0.003f);
        static readonly Vector3 Place = new Vector3(5f, 1f, -6f);
        static readonly string[] Calls =
            { "tracer", "muzzle_flash", "impact", "hit_spark", "shield_hit", "shield_break", "shield_form", "explosion", "eliminated" };

        static readonly int[] Rates = { 60, 30 };
        static readonly Dictionary<int, Dictionary<string, object>> goldens = new Dictionary<int, Dictionary<string, object>>();

        static Dictionary<string, object> Golden(int fps)
        {
            if (!goldens.TryGetValue(fps, out Dictionary<string, object> g))
                goldens[fps] = g = LoadObject("World", "fx_frames_" + fps.ToString(CultureInfo.InvariantCulture) + ".json");
            return g;
        }

        GameObject ctx;
        bool inPhysics;
        Func<float> keepRandf;
        Func<bool> keepInPhysics;
        double keepLastDelta, keepShare;
        bool keepLights;
        System.Random random;

        [SetUp]
        public void SetUp()
        {
            keepRandf = Effects.Randf;
            keepInPhysics = Effects.InPhysics;
            keepLastDelta = Effects.LastFrameDelta;
            keepLights = Effects.LightsEnabled;
            keepShare = Effects.ParticleShare;
            random = new System.Random(19);
            Effects.Randf = () => (float)random.NextDouble();
            Effects.InPhysics = () => inPhysics;
            Effects.Configure(3, true);          // make_fx_frames.gd: configure(3, true), the lights on
            ctx = new GameObject("Ctx");
        }

        [TearDown]
        public void TearDown()
        {
            DropRunners();
            UnityEngine.Object.DestroyImmediate(ctx);
            Effects.Randf = keepRandf;
            Effects.InPhysics = keepInPhysics;
            Effects.LastFrameDelta = keepLastDelta;
            Effects.LightsEnabled = keepLights;
            Effects.ParticleShare = keepShare;
        }

        // ---------------------------------------------------------------- the frames

        static string S(double v) => v.ToString("R", CultureInfo.InvariantCulture);

        static string S(int v) => v.ToString(CultureInfo.InvariantCulture);

        static Vector3 V3(object o)
        {
            double[] a = Nums(o);
            return new Vector3((float)a[0], (float)a[1], (float)a[2]);
        }

        static Vector3 U(float x, float y, float z) => GodotVec.ToUnity(new Vector3(x, y, z));

        static void DropRunners()
        {
            foreach (EffectsRunner r in UnityEngine.Object.FindObjectsByType<EffectsRunner>(FindObjectsInactive.Include,
                FindObjectsSortMode.None))
            {
                r.Release();
                UnityEngine.Object.DestroyImmediate(r.gameObject);
            }
        }

        /// A new runner for ctx's scene whose last frame was 1/fps s (the frame before frame 0); `kept`: one that keeps its
        /// nodes, as a match's (EffectsRunner.Keep: a node freed there is one switched off).
        EffectsRunner Fresh(int fps, bool kept = false)
        {
            DropRunners();
            EffectsRunner r = Effects.Scene(ctx.transform);
            if (kept)
                r.Keep();
            r.Tick(1.0 / fps);
            return r;
        }

        /// Whether a node is there: not freed, and not one a runner keeps, switched off.
        static bool There(GameObject g) => g != null && g.activeSelf;

        /// The runner's children that are there.
        static List<GameObject> Nodes(EffectsRunner r) =>
            r.transform.Cast<Transform>().Select(t => t.gameObject).Where(There).ToList();

        /// One frame: what its physics step makes, then what its process makes, then the runner's tick.
        void Frame(EffectsRunner r, int fps, Action physics, Action process)
        {
            inPhysics = true;
            physics?.Invoke();
            inPhysics = false;
            process?.Invoke();
            r.Tick(1.0 / fps);
        }

        /// A job for frame 0 made where `made` says ("physics" or "process").
        void FrameWith(EffectsRunner r, int fps, int frame, string made, Action job) =>
            Frame(r, fps, frame == 0 && made == "physics" ? job : null, frame == 0 && made == "process" ? job : null);

        // ---------------------------------------------------------------- the goldens

        [Test]
        public void Goldens_AreTheGamesEffectsAtThePin()
        {
            All(() =>
            {
                foreach (int fps in Rates)
                {
                    Dictionary<string, object> meta = Obj(Golden(fps)["meta"]);
                    string what = "fx_frames_" + S(fps) + ".json";
                    Check(Str(meta["pin"]) == "524c5cd", what + ": made at 524c5cd, not " + Str(meta["pin"]));
                    Check(Str(meta["godot"]).StartsWith("4.7.2", StringComparison.Ordinal), what + ": made by Godot 4.7.2");
                    Check((int)Num(meta["fps"]) == fps && Math.Abs(Num(meta["frame_s"]) - 1.0 / fps) < 1e-6
                        && (int)Num(meta["physics_ticks"]) == 60, what + ": " + S(fps) + " frames a second, 60 physics ticks");
                    Dictionary<string, object> src = Obj(meta["sources_sha256"]);
                    Check(src.Count == 1 && src.TryGetValue("scripts/effects.gd", out object sha) && Str(sha) == EFFECTS_GD_SHA256,
                        what + ": made from effects.gd as it is at the pin (make it again when the pin moves)");
                }
            });
        }

        // ---------------------------------------------------------------- bursts

        /// The probes: _burst()'s particles (one speed, no gravity), so that each particle's way from where it came from
        /// over its speed is its age: every frame, the port's burst shows when Godot's does, as old, and ends on Godot's
        /// frame. Godot's: a burst made in a physics step first drawn 2 steps old (add_child's update, then the
        /// frame's process), one made in the process 1 step old; the end when the age, a sum of doubles, passes the
        /// lifetime.
        [Test]
        public void Bursts_AgeAsGodots()
        {
            All(() =>
            {
                foreach (int fps in Rates)
                {
                    foreach (object e in Arr(Golden(fps)["probes"]))
                    {
                        Dictionary<string, object> p = Obj(e);
                        string made = Str(p["made"]);
                        double life = Num(p["life"]);
                        string what = S(fps) + " fps, " + S(life) + " s made in the " + made;
                        EffectsRunner r = Fresh(fps);
                        EffectBurst b = null;
                        void Make()
                        {
                            b = new EffectBurst(r.transform, Vector3.zero, new Vector3(1f, 0f, 0f), Effects.Mat(Color.white), 2,
                                PROBE_SPEED, PROBE_SPEED, ProbeBox, life, 0f, Vector3.zero);
                            Effects.AddBurst(r, b);
                        }
                        foreach (object row in Arr(p["frames"]))
                        {
                            List<object> a = Arr(row);
                            int f = (int)Num(a[0]);
                            bool drawn = Bool(a[2]);
                            FrameWith(r, fps, f, made, Make);
                            string at = what + ", frame " + S(f);
                            Check(b.Showing == drawn, at + ": " + (b.Showing ? "drawn" : "not drawn") + ", Godot's " + (drawn ? "drawn" : "not"));
                            if (!drawn || !b.Showing)
                                continue;
                            double age = Num(a[1]);
                            Near(b.Time, age, at + ": its age", 1e-6);
                            for (int i = 0; i < b.Amount; i++)
                                Near((b.GodotPosition(i) - b.GodotEmittedAt).magnitude / PROBE_SPEED, age, at + ": particle " + S(i)
                                    + "'s way over its speed", 1e-5);
                        }
                        b.Dispose();
                    }
                }
            });
        }

        /// "place": Godot's _burst() turns emitting off before add_child and on once the burst stands at `pos`
        /// (effects.gd 5406d55), so its first update emits the particles there (Godot's own particles in frames 0 and 1;
        /// before the fix they came from the scene's origin). Effects.Burst, the port's path, at PLACE.
        [Test]
        public void Bursts_ComeFromWhereTheyStand([Values] bool kept)
        {
            All(() =>
            {
                foreach (int fps in Rates)
                {
                    Dictionary<string, object> place = Obj(Golden(fps)["place"]);
                    string what = S(fps) + " fps";
                    Check(V3(place["at"]) == Place && Str(place["made"]) == "physics", what + ": the golden's probe is at PLACE");
                    Vector3 emitted = V3(place["emitted_at"]);
                    EffectsRunner r = Fresh(fps, kept);
                    EffectBurst b = null;
                    foreach (object row in Arr(place["frames"]))
                    {
                        List<object> a = Arr(row);
                        int f = (int)Num(a[0]);
                        FrameWith(r, fps, f, "physics", () => b = Effects.Burst(r, GodotVec.ToUnity(Place),
                            U(1f, 0f, 0f), Color.white, 2, 1f, 0.001f, Num(place["life"]), 0f));
                        string at = what + ", frame " + S(f);
                        Check((b.GodotOrigin - Place).magnitude < 1e-5f, at + ": the node is at PLACE");
                        Check((emitted - Place).magnitude < 1e-5f, at + ": Godot's particles came from PLACE, not " + emitted);
                        Check((b.GodotEmittedAt - emitted).magnitude < 1e-5f, at + ": its particles came from " + b.GodotEmittedAt
                            + ", Godot's from " + emitted);
                        // Godot's particle (along +X at PROBE_SPEED) is drawn its age's way from where it came from
                        Vector3 drawn = new Vector3((float)Num(a[1]), (float)Num(a[2]), (float)Num(a[3]));
                        Near((drawn - emitted).magnitude / PROBE_SPEED, b.Time, at + ": Godot's particle's way is the port's age", 1e-5);
                        for (int i = 0; i < b.Amount; i++)
                            Check((b.GodotPosition(i) - b.GodotVelocity(i) * (float)b.Time - emitted).magnitude < 1e-5f,
                                at + ": particle " + S(i) + " drawn at " + b.GodotPosition(i) + ", from Godot's " + emitted);
                    }
                }
            });
        }

        // ---------------------------------------------------------------- what each function makes, frame by frame

        /// make_fx_frames.gd _call_record: the port's function at the place the golden's call has (Unity space).
        void Call(string name)
        {
            Transform c = ctx.transform;
            Vector3 at = new Vector3(Array.IndexOf(Calls, name) * 3f, 1f, -6f);
            Vector3 u = GodotVec.ToUnity(at);
            switch (name)
            {
                case "tracer": Effects.Tracer(c, u, GodotVec.ToUnity(at + new Vector3(0f, 0f, -5f))); break;
                case "muzzle_flash": Effects.MuzzleFlash(c, u, U(0f, 0f, -1f)); break;
                case "impact": Effects.Impact(c, u, U(0f, 0f, 1f)); break;
                case "hit_spark": Effects.HitSpark(c, u, Vector3.up, false); break;
                case "shield_hit": Effects.ShieldHit(c, u, U(0f, 0f, 1f)); break;
                case "shield_break": Effects.ShieldBreak(c, u); break;
                case "shield_form": Effects.ShieldForm(c, u, Quaternion.identity); break;
                case "explosion": Effects.Explosion(c, u); break;
                case "eliminated": Effects.Eliminated(c, u); break;
                default: throw new ArgumentException("an unknown call " + name);
            }
        }

        /// One thing a call made: a burst, or a node (Godot's MeshInstance3D: a node with a mesh, here or in a child;
        /// its OmniLight3D: a node with a light).
        sealed class Thing
        {
            public string Class;
            public EffectBurst Burst;
            public GameObject Node;
            public int First = -1, Last = -1;
            public bool Gap;

            public bool Shown => Burst != null ? Burst.Node != null && Burst.Showing : Node != null && Node.activeInHierarchy;
        }

        [Test]
        public void Calls_ShowOnGodotsFrames([Values] bool kept)
        {
            var skipped = new List<string>();
            All(() =>
            {
                foreach (int fps in Rates)
                {
                    foreach (object e in Arr(Golden(fps)["calls"]))
                    {
                        Dictionary<string, object> call = Obj(e);
                        string name = Str(call["call"]), made = Str(call["made"]);
                        string what = S(fps) + " fps, " + name + " made in the " + made;
                        EffectsRunner r = Fresh(fps, kept);
                        var things = new List<Thing>();
                        void Make()
                        {
                            List<GameObject> before = Nodes(r);
                            int firstBurst = r.Bursts.Count;
                            Call(name);
                            var bursts = r.Bursts.Skip(firstBurst).ToList();
                            List<GameObject> nodes = Nodes(r).Where(go => !before.Contains(go) && go != r.Holes
                                && !bursts.Any(b => b.Node == go)).ToList();
                            foreach (object t in Arr(call["things"]))
                            {
                                string cls = Str(Obj(t)["class"]);
                                var thing = new Thing { Class = cls };
                                if (cls == "CPUParticles3D")
                                {
                                    thing.Burst = bursts.FirstOrDefault();
                                    bursts.Remove(thing.Burst);
                                }
                                else if (cls == "MeshInstance3D" || cls == "OmniLight3D")
                                {
                                    thing.Node = nodes.FirstOrDefault(g => cls == "OmniLight3D" ? g.GetComponent<Light>() != null
                                        : g.GetComponentInChildren<MeshRenderer>(true) != null);
                                    nodes.Remove(thing.Node);
                                }
                                else
                                {
                                    if (!skipped.Contains(cls))
                                        skipped.Add(cls);
                                    continue;     // eliminated()'s Label3D: not ported
                                }
                                Check(thing.Burst != null || thing.Node != null, what + ": the port made no " + cls + " for Godot's");
                                things.Add(thing);
                            }
                            Check(bursts.Count == 0 && nodes.Count == 0, what + ": the port made " + S(bursts.Count + nodes.Count)
                                + " things more than Godot");
                        }
                        int last = Arr(call["things"]).Max(t => (int)Num(Arr(Obj(t)["shown"])[1]));
                        int look = last + (name == "tracer" ? 6 : 2);           // (the game's own trail goes on longer, below)
                        for (int f = 0; f <= look; f++)
                        {
                            FrameWith(r, fps, f, made, Make);
                            foreach (Thing t in things)
                            {
                                if (!t.Shown)
                                    continue;
                                if (t.First < 0)
                                    t.First = f;
                                else if (t.Last != f - 1)
                                    t.Gap = true;
                                t.Last = f;
                            }
                        }
                        int k = 0;
                        foreach (object o in Arr(call["things"]))
                        {
                            Dictionary<string, object> g = Obj(o);
                            if (Str(g["class"]) == "Label3D")
                                continue;
                            if (k >= things.Count)
                                break;
                            Thing t = things[k++];
                            double[] shown = Nums(g["shown"]);
                            // a bullet's trail is seen for a tenth of a second (EffectsTests), Godot's for half of it
                            if (name == "tracer")
                                shown[1] = shown[0] + (fps == 30 ? 2 : 5);
                            // the game's own flash is seen longer than Godot's: some 67 ms (MuzzleFlashTests)
                            if (name == "muzzle_flash" && t.Class == "MeshInstance3D")
                                shown[1] = fps == 30 ? 1 : 3;
                            // and a hit's streaks are its own (EffectsTests): over after STREAK_S, in the picture Godot's end would have
                            if (name == "hit_spark")
                                shown[1] = Math.Floor(Effects.STREAK_S * fps) - (made == "physics" ? 2 : 1);
                            Check(t.First == (int)shown[0] && t.Last == (int)shown[1] && !t.Gap, what + ": its " + t.Class + " "
                                + S(k - 1) + " drawn in frames [" + S(t.First) + ", " + S(t.Last) + "]" + (t.Gap ? " with a gap" : "")
                                + ", Godot's [" + S((int)shown[0]) + ", " + S((int)shown[1]) + "]");
                        }
                    }
                }
            });
            TestContext.WriteLine("not ported, not checked: " + string.Join(", ", skipped));
        }

        /// explosion() made in a physics step: the ball's scale, the light's energy and the ball's alpha (Godot's own
        /// material's, effects.gd 7305756; the port's shared material's x its own modulate) frame by frame (null once
        /// freed).
        [Test]
        public void Explosion_FrameByFrame([Values] bool kept)
        {
            All(() =>
            {
                foreach (int fps in Rates)
                {
                    Dictionary<string, object> x = Obj(Golden(fps)["explosion"]);
                    string what = S(fps) + " fps";
                    EffectsRunner r = Fresh(fps, kept);
                    GameObject ball = null, light = null;
                    foreach (object row in Arr(x["frames"]))
                    {
                        List<object> a = Arr(row);
                        int f = (int)Num(a[0]);
                        FrameWith(r, fps, f, Str(x["made"]), () =>
                        {
                            List<GameObject> before = Nodes(r);
                            Effects.Explosion(ctx.transform, U(0f, 0.2f, -8f));
                            foreach (GameObject go in Nodes(r).Where(g => !before.Contains(g)))
                            {
                                if (go.name == "Fireball")
                                    ball = go;
                                else if (go.name == "ExplosionLight")
                                    light = go;
                            }
                        });
                        string at = what + ", frame " + S(f);
                        Check(There(ball) == (a[1] != null), at + ": the ball " + (There(ball) ? "there" : "gone"));
                        if (There(ball) && a[1] != null)
                        {
                            Near(ball.transform.localScale.x, Num(a[1]), at + ": the ball's scale", 1e-5);
                            Near(ball.GetComponent<MeshRenderer>().sharedMaterial.GetVector("_BaseColor").w * Effects.Modulate(ball).a,
                                Num(a[3]), at + ": the ball's alpha", 1e-5);
                        }
                        Check(There(light) == (a[2] != null), at + ": the light " + (There(light) ? "there" : "gone"));
                        if (There(light) && a[2] != null)
                            Near(light.GetComponent<Light>().intensity, Num(a[2]), at + ": the light's energy", 1e-5);
                    }
                }
            });
        }

        /// hit_splash() faster than its pool: two more splashes in one physics step than there are sprites (the last two take sprites 0
        /// and 1 again: a head hit over a body hit and a body hit over a head hit), and as many as there are with one more three frames
        /// later (sprite 0 again, its first tween still running: killed). Every sprite every frame: its place, how wide it is, its
        /// colour, its alpha and whether it shows, all from its own last hit on, with the time of Godot's tween (its first step is in the
        /// picture it is made in: Goldens/World/fx_frames_*.json "splash"); how wide, how long and what colour are the game's own.
        [Test]
        public void HitSplash_TakenAgainShowsItsNewHitAlone([Values] bool kept)
        {
            const int POOL = Effects.SPLASH_POOL;
            All(() =>
            {
                foreach (int fps in Rates)
                    foreach (bool later in new[] { false, true })
                    {
                        string what = S(fps) + " fps, " + (later ? "later" : "same frame");
                        // (the frame, the place, a head's)
                        var calls = new List<(int frame, float x, bool head)>();
                        for (int i = 0; i < (later ? POOL : POOL + 2); i++)
                            calls.Add((0, 0.1f * i, later ? i % 2 == 1 : i % 2 == 1 != i >= POOL));
                        if (later)
                            calls.Add((fps == 60 ? 3 : 1, 0.1f * POOL, true));
                        EffectsRunner r = Fresh(fps, kept);
                        for (int f = 0; f < (int)(Effects.SPLASH_LIFE * fps) + 7; f++)
                        {
                            Frame(r, fps, () =>
                            {
                                foreach ((int frame, float x, bool head) in calls)
                                    if (frame == f)
                                        Effects.HitSplash(ctx.transform, U(x, 1.2f, -4f), head);
                            }, null);
                            string at = what + ", frame " + S(f);
                            Check(r.SplashSprites.Count == POOL, at + ": " + S(r.SplashSprites.Count) + " sprites");
                            for (int i = 0; i < r.SplashSprites.Count; i++)
                            {
                                (int frame, float x, bool head) = calls.Where((c, n) => n % POOL == i && c.frame <= f).Last();
                                double t = (f - frame + 1) / (double)fps / Effects.SPLASH_LIFE, k = Math.Min(t, 1.0);
                                GameObject sp = r.SplashSprites[i];
                                string one = at + ", sprite " + S(i);
                                Near(GodotVec.ToGodot(sp.transform.position).x, x, one + ": its place", 1e-5);
                                Near(sp.GetComponent<MeshFilter>().sharedMesh.bounds.size.x * sp.transform.localScale.x,
                                    Effects.SPLASH_FROM + (Effects.SPLASH_TO - Effects.SPLASH_FROM) * k * (2.0 - k), one + ": how wide", 1e-5);
                                Color m = Effects.Modulate(sp), want = head ? Effects.HEAD_EDGE : Effects.HIT_EDGE;
                                Check(Math.Abs(m.r - want.r) < 1e-5 && Math.Abs(m.g - want.g) < 1e-5 && Math.Abs(m.b - want.b) < 1e-5,
                                    one + ": its colour " + m + ", wanted " + want);
                                Near(m.a, 1.0 - k, one + ": its alpha", 1e-5);
                                if (t < 1.0 - 1e-6 || t > 1.0 + 1.0 / fps / Effects.SPLASH_LIFE)
                                    Check(sp.activeSelf == t < 1.0, one + ": " + (sp.activeSelf ? "shown" : "hidden"));
                            }
                        }
                    }
            });
        }

        // ---------------------------------------------------------------- the runner's place in the frame

        /// Godot steps the scene tree's timers and tweens after every node's process: the runner ticks in LateUpdate,
        /// at an execution order after every other of the game's scripts (and not in Update or FixedUpdate).
        [Test]
        public void Runner_TicksAfterEveryGameScript()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            Type runner = typeof(EffectsRunner);
            var order = runner.GetCustomAttribute<DefaultExecutionOrder>();
            Assert.IsNotNull(order, "EffectsRunner has a DefaultExecutionOrder");
            Assert.AreEqual(EffectsRunner.ORDER, order.order, "its order is EffectsRunner.ORDER");
            Assert.IsNotNull(runner.GetMethod("LateUpdate", flags), "it ticks in LateUpdate");
            Assert.IsNull(runner.GetMethod("Update", flags), "not in Update");
            Assert.IsNull(runner.GetMethod("FixedUpdate", flags), "not in FixedUpdate");
            var later = new List<string>();
            int scripts = 0;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (!asm.GetName().Name.StartsWith("WolfArena", StringComparison.Ordinal))
                    continue;
                Type[] types;
                try
                {
                    types = asm.GetTypes();
                }
                catch (ReflectionTypeLoadException x)
                {
                    types = x.Types.Where(t => t != null).ToArray();
                }
                foreach (Type t in types)
                {
                    if (t == runner || !typeof(MonoBehaviour).IsAssignableFrom(t))
                        continue;
                    scripts++;
                    var o = t.GetCustomAttribute<DefaultExecutionOrder>();
                    if (o != null && o.order >= EffectsRunner.ORDER)
                        later.Add(t.FullName + " (" + S(o.order) + ")");
                }
            }
            Assert.That(scripts, Is.GreaterThan(5), "the game's scripts were found");
            Assert.IsEmpty(later, "scripts at or after the effects runner's order " + S(EffectsRunner.ORDER));
        }
    }
}
