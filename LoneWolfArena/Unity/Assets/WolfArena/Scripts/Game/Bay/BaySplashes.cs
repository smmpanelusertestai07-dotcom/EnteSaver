// The big map's water as a fight stirs it (OWN, Tools/ported_from/unity_only.txt): a bullet and a blast throw it up where it stands
// just then (Effects.WaterHeight: the river, the canals, a flooded place), and whoever wades near the camera has a ring of foam round
// his legs, a splash with its sound at every step and a big one where he falls in. One draw while there is any of it, else none. A frame
// allocates nothing.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;

namespace WolfArena.Game.Bay
{
    public sealed class BaySplashes : MonoBehaviour
    {
        /// <summary>m of water over his feet in which his steps splash: less is a wet sole, in more he floats.</summary>
        public const float LEAST = 0.05f, MOST = 1.2f;
        /// <summary>m from the camera: nobody's steps splash beyond; how big his fall into it is (a step's is 1), and from which speed on it is one (m/s).</summary>
        public const float FAR = 40f, FALL = 1.6f, FALLS = 2f;

        static readonly Color32 FOAM = new Color32(214, 222, 216, 255);           // as it is seen

        struct Man
        {
            public Vector3 Feet;
            public bool Known, Wet;
            public float Way, Wave;
        }

        readonly WaterSpots spots = new WaterSpots();
        Man[] men = Array.Empty<Man>();
        BayWater water;
        IArenaView match;
        Transform eye;
        Mesh mesh;
        Material white;
        Func<Vector3, float> heightAt;
        int take;

        public MeshRenderer Drawn { get; private set; }
        public int Shown => spots.Shown;
        public int Thrown => spots.Thrown;

        /// <summary>The splashes of this map's water for everybody in `match`; `eye`: the camera.</summary>
        public static BaySplashes Put(BayWorld world, BayWater water, IArenaView match, Transform eye)
        {
            var go = new GameObject("Splashes") { layer = Layers.Actors };
            go.transform.SetParent(world.Root.transform, false);
            var s = go.AddComponent<BaySplashes>();
            s.water = water;
            s.match = match;
            s.eye = eye;
            s.white = new Material(MapMaterials.LoadShader(WaterSurface.FOAM_SHADER)) { name = "Bay foam" };
            s.white.SetTexture("_Ripple", Resources.Load<Texture2D>(WaterSurface.RIPPLE));
            Vector3 foam = new Vector3(FOAM.r, FOAM.g, FOAM.b) / 255f, glow = WaterSurface.BufferOf(foam) * 0.25f;
            s.white.SetVector("_Foam", new Vector4(MapLook.SrgbToLinearExact(foam.x), MapLook.SrgbToLinearExact(foam.y), MapLook.SrgbToLinearExact(foam.z), 1f));
            s.white.SetVector("_FoamGlow", new Vector4(glow.x, glow.y, glow.z, 1f));
            s.mesh = WaterSpots.Quads(new Bounds(Vector3.zero, new Vector3(4f * BayMap.HALF, 80f, 4f * BayMap.HALF)));
            go.AddComponent<MeshFilter>().sharedMesh = s.mesh;
            MeshRenderer r = s.Drawn = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = s.white;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.enabled = false;
            Effects.WaterHeight = s.heightAt = s.HeightAt;
            Effects.WaterSplash = s.spots.Splash;
            return s;
        }

        /// <summary>How high the water stands there now (Unity's y), NaN where there is none.</summary>
        public float HeightAt(Vector3 at)
        {
            GVec3 g = GodotSpace.ToGodot(at);
            float y = water.Level(water.Region(g.x, g.z));
            return y > BayWater.DRY * 0.5f ? y : float.NaN;
        }

        void LateUpdate() => Frame(Time.deltaTime);

        /// <summary>One picture's: everybody's steps, then all rings and splashes.</summary>
        public void Frame(float dt)
        {
            IReadOnlyList<IFighterView> who = match.Fighters;
            if (men.Length < who.Count)
                men = new Man[who.Count];
            Vector3 from = eye != null ? eye.position : Vector3.zero;
            int rings = 0;
            for (int i = 0; i < who.Count; i++)
            {
                IFighterView f = who[i];
                ref Man m = ref men[i];
                if (f == null || !f.Alive)
                {
                    m = default;
                    continue;
                }
                Vector3 at = f.Position, was = m.Feet;
                bool known = m.Known, wet = m.Wet;
                m.Feet = at;
                m.Known = (at - from).sqrMagnitude < FAR * FAR;
                if (!m.Known)
                    continue;
                float level = HeightAt(at), deep = level - at.y;
                m.Wet = deep > LEAST;
                if (!m.Wet || !known)
                {
                    m.Way = WaterSurface.STEP_M * 0.6f;              // (his first step in it comes soon)
                    continue;
                }
                var top = new Vector3(at.x, level, at.z);
                float dx = at.x - was.x, dz = at.z - was.z, way = Mathf.Sqrt(dx * dx + dz * dz), quick = way / Mathf.Max(dt, 1e-4f);
                if (!wet && was.y - at.y > FALLS * dt)
                {
                    m.Way = 0f;
                    spots.Splash(top, FALL);
                    Heard(top, f.IsPlayer, false, 3.0);
                }
                m.Wave = Mathf.Repeat(m.Wave + dt * (0.7f + Mathf.Min(quick, 6f) * 0.25f), 1f);
                if (rings < WaterSurface.PEOPLE)
                    spots.Ring(rings++, top, WaterSurface.RING_M, m.Wave);
                if (deep > MOST || way > 4f || (m.Way += way) < WaterSurface.STEP_M)
                    continue;
                m.Way = 0f;
                spots.Splash(top, 1f);
                Heard(top, f.IsPlayer, quick < FighterMotion.WALK_SPEED + FighterSteps.WALK_MARGIN, 0.0);
            }
            while (rings < WaterSurface.PEOPLE)
                spots.Ring(rings++, default, 0f, 0f);
            spots.Frame(dt);
            if (Drawn.enabled != spots.Shown > 0)
                Drawn.enabled = spots.Shown > 0;
        }

        // one of the four splashes, never the same twice, as loud and as far as the floor's own step
        void Heard(Vector3 at, bool mine, bool quiet, double louder)
        {
            take = (take + 1 + (Time.frameCount % 3)) % WaterSounds.STEPS.Count;
            if (Services.TryGet(out IAudio audio))
                audio.PlayAt(WaterSounds.STEPS[take], GodotSpace.ToGodot(at), FighterSteps.Volume(mine, quiet) + WaterSounds.STEP_DB + louder,
                    louder > 0.0 ? 0.85 : 1.0 + 0.05 * (Time.frameCount % 4), FighterSteps.Reach(mine, quiet));
        }

        void OnDestroy()
        {
            if (Effects.WaterHeight == heightAt)
            {
                Effects.WaterHeight = null;
                Effects.WaterSplash = null;
            }
            foreach (UnityEngine.Object o in new UnityEngine.Object[] { mesh, white })
                if (o != null)
                    if (Application.isPlaying)
                        Destroy(o);
                    else
                        DestroyImmediate(o);
        }
    }
}
