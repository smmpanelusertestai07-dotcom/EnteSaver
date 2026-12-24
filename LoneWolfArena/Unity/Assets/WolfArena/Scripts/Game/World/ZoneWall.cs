// The closing zone as a player sees it (Tools/ported_from/flood_ring.txt): a flood. The rule is the zone's, to the bit: the same
// circle, centre, radius and clock (Core.Rules RoundRules; the match server's rules.js), and its ids keep their name in code, in
// the saves and on the wire. Only the picture is ours: outside the circle the hall lies under muddy water, and rain falls in the
// line. The Godot game drew a wall of blue light there (scripts/arena.gd _build_zone).
// The arena makes it once (where arena.gd calls _build_zone), hidden; it calls Place where arena.gd calls _update_zone_mesh and
// sets Visible where it sets the mesh's visible. The online match's view does the same. What it looks like is WaterSurface's, how it
// sounds WaterSounds'; here is what a match has to do with it: who stands in the water, when there is any, and the light the hall
// has just now.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Game.World
{
    public sealed class ZoneWall : IDisposable
    {
        /// The shader of all of it that can fill the screen (WaterSurface.FOAM_SHADER; it ships): the curtain of rain.
        public const string ShaderName = WaterSurface.FOAM_SHADER;

        /// So many pictures it is drawn in as soon as it stands, and again when the graphics level changes, wherever it is: a phone makes
        /// a shader's program the first time it draws with it, and that is not to be in the middle of a fight.
        public const int WARM_FRAMES = 3;

        const float NOWHERE = 999f;          // m: a dry circle that holds every hall

        /// The frame of a match in play (the tests call Frame themselves).
        sealed class Frames : MonoBehaviour
        {
            public ZoneWall Of;

            void LateUpdate() => Of?.Frame(Time.deltaTime);
        }

        readonly IArenaView match;
        readonly IMapBuilder map;
        readonly WaterGround ground;
        readonly Rect hall;                  // x and z
        bool visible, wet;
        int warm = WARM_FRAMES, level = -1;
        float sunWas = -1f;

        /// "ZoneWall", under the Transform Build was given; null once disposed.
        public GameObject Root { get; private set; }

        /// What it looks like.
        public WaterSurface Water { get; private set; }

        /// How it sounds; null without a match.
        public WaterSounds Sounds { get; private set; }

        /// The dry circle: its middle (Unity space, on the floor) and its radius, as Place was told.
        public Vector3 Center { get; private set; }
        public float Radius { get; private set; } = NOWHERE;

        ZoneWall(IMapBuilder map, IArenaView match)
        {
            this.map = map;
            this.match = match;
            Rect r = map?.MapRect ?? default;                                       // Godot's x and z
            hall = new Rect(r.x, -r.yMax, r.width, r.height);
            ground = WaterGround.Of((map as MapBuilder)?.Colliders, WaterSurface.LEVEL, hall);
        }

        /// The flood of this map (already built) under `parent`, hidden until the match shows it. `match`: whose fighters stand in it.
        public static ZoneWall Build(Transform parent, IMapBuilder map = null, IArenaView match = null)
        {
            var w = new ZoneWall(map, match) { Root = new GameObject("ZoneWall") { layer = Layers.Actors } };
            w.Root.transform.SetParent(parent, false);
            w.Water = WaterSurface.Build(w.Root.transform, w.ground);
            if (match != null)
                w.Sounds = new WaterSounds(w.Root.transform);
            w.Root.AddComponent<Frames>().Of = w;
            return w;
        }

        /// Whether the match has a zone just now (arena.gd: hidden at the build, `_zone_mesh.visible = not practice` when the fight
        /// starts). While its circle is wider than the hall there is still nothing to see, and nothing is drawn.
        public bool Visible
        {
            get => Root != null && visible;
            set
            {
                visible = value;
                if (!value && Water != null)
                    Water.Drawn = false;
            }
        }

        /// Whether any of the hall lies in the water.
        public bool AnyWater => Visible && Radius < ground.Farthest(Center.x, Center.z);

        /// arena.gd _update_zone_mesh: the water round the zone of centre `zoneCenter` (Unity space, on the floor) and radius
        /// `zoneRadius`, from the next picture on. Allocates nothing.
        public void Place(Vector3 zoneCenter, float zoneRadius)
        {
            Center = zoneCenter;
            Radius = zoneRadius;
        }

        /// One picture's: the circle, the light if it has changed, a ring round everybody alive who stands in the water, the splashes at
        /// his feet and their sound, the lapping at the line. Allocates nothing.
        public void Frame(float dt)
        {
            if (Root == null)
                return;
            Light();
            bool any = AnyWater;
            if (any || warm > 0 || wet)
                Water.Place(Center, any ? Radius : NOWHERE);
            Water.Drawn = any || warm > 0;
            if (warm > 0)
                warm--;
            if (Sounds != null)
                Hear(any, dt);
            if (!any)
            {
                if (wet)
                    Water.Still();
                wet = false;
                return;
            }
            wet = true;
            for (int i = 0; i < WaterSurface.PEOPLE; i++)
                if (Alive(i) is IFighterView f)
                    Water.Stand(i, f.Position, dt);
                else
                    Water.Gone(i);
            Water.Frame(dt);
        }

        // the match's fighter `i`, null if there is none or he is out
        IFighterView Alive(int i)
        {
            IReadOnlyList<IFighterView> who = match?.Fighters;
            IFighterView f = who != null && i < who.Count ? who[i] : null;
            return f != null && f.Alive ? f : null;
        }

        // the steps in the water, and the line
        void Hear(bool any, float dt)
        {
            MatchClient room = match is OnlineArenaView online && online.Session != null ? online.Session.Client : null;
            for (int i = 0; i < WaterSurface.PEOPLE; i++)
            {
                IFighterView f = Alive(i);
                if (!Sounds.Falls(i, f, room, dt, out bool quiet) || !any)
                    continue;
                Vector3 feet = f.Position;
                float deep = Water.LevelAt(feet);
                if (deep > 0f && feet.y < Center.y + deep)
                    Sounds.Step(feet, f.IsPlayer, quiet);
            }
            Transform ears = Services.TryGet(out Audio audio) && audio.Listener != null ? audio.Listener : null;
            if (ears == null && Sounds.Laps && Camera.main is Camera eye && eye != null)
                ears = eye.transform;
            Sounds.Frame(any, Center, Radius, hall, ears, dt);
        }

        // the hall's sun is brighter where it throws shadows: the water's colours follow the graphics level (MapBuilder.ApplyQuality)
        void Light()
        {
            Light sun = map?.Sun;
            float shines = sun != null && sun.isActiveAndEnabled ? sun.intensity : 0f;
            if (level == MapLook.Level && sunWas == shines)
                return;
            level = MapLook.Level;
            sunWas = shines;
            warm = WARM_FRAMES;
            Water.SetLight(WaterSurface.LightOf(sun));
            if (Sounds != null)
                Sounds.Laps = level > 0;
        }

        /// Frees the flood, its meshes and its materials.
        public void Dispose()
        {
            if (Root == null)
                return;
            Water.Dispose();
            Water = null;
            Sounds?.Dispose();
            Sounds = null;
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(Root);
            else
                UnityEngine.Object.DestroyImmediate(Root);
            Root = null;
        }

        /// GLSL's smoothstep as the GPU computes it, also with edge0 > edge1 (falling from 1 to 0 between them), which
        /// Godot's shaders use and GLSL ES leaves undefined: WorldLook.hlsl's WorldSmoothstep, the shaders' copy.
        public static float GodotSmoothstep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
