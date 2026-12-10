using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Game
{
    /// <summary>
    /// The TRAINING GROUND's greybox (unity/arena STEP 1b; PLAN 8): scripts/map_builder.gd's shell as plain boxes,
    /// built in code until the world lane's MapBuilder (the whole CARGO CAGE) replaces it. Ported from map_builder.gd
    /// at the pin 19eeff1: _floor's colliders, _shell_half's six _wall_run colliders and the spawn alcove's ceiling and
    /// lintel colliders (for the west half as authored and the east half turned 180 degrees about the hall centre,
    /// build()'s two passes), the spawns, the map's name, rect and zone, and _build_environment's sun and background.
    /// Godot's numbers stay Godot's (right-handed, -Z forward, radians); GodotSpace converts where a Transform is set.
    /// Every box is a collider on Layers.World (map_builder.gd's _collider: LAYER_WORLD); its renderer is on the layer
    /// of the Godot visual it stands for: the floor World, the walls and lintels Walls (LAYER_WALLS), the alcove
    /// ceilings Roof (LAYER_ROOF). None casts a shadow (Godot builds the floor, the ceilings, the shell and the wall
    /// bays without one; the fighters do cast). The map stands at its parent's origin, as arena.gd's map at its own.
    /// Goldens/Arena/greybox.json, written by Godot running map_builder.gd itself, is what the tests compare.
    /// </summary>
    public sealed class GreyboxMap : IMapBuilder
    {
        public const float HX = 21f;                 // half length of the hall interior (x)
        public const float HZ = 15f;                 // half width (z)
        public const float WALL_H = 9f;
        public const float AL_D = 6f;                // spawn alcove depth beyond the short walls
        public const float AL_HW = 3f;               // alcove half width
        public const float AL_H = 4.6f;              // alcove ceiling
        public const float ZONE_START_R = 47f;
        public const string MAP_NAME = "CARGO CAGE";

        /// <summary>greybox.json's kinds of box.</summary>
        public const string KindFloor = "floor", KindWall = "wall", KindCeiling = "alcove_ceiling", KindLintel = "lintel";

        /// <summary>One box of the shell in Godot space: its centre and size in metres, turned Yaw radians about +Y.</summary>
        public readonly struct Box
        {
            public readonly string Kind;
            public readonly GVec3 Center;
            public readonly GVec3 Size;
            public readonly float Yaw;

            public Box(string kind, GVec3 center, GVec3 size, float yaw)
            {
                Kind = kind;
                Center = center;
                Size = size;
                Yaw = yaw;
            }
        }

        // _build_environment: the sun ("High, slightly warm daylight through the roof lights") and the background.
        public static readonly Vector3 SunRotationDegrees = new Vector3(-66f, -36f, 0f);    // Godot rotation_degrees
        public const float SunEnergy = 1.05f;
        public static readonly Color SunColor = new Color(1f, 0.97f, 0.92f);
        public static readonly Color Background = new Color(0.6f, 0.62f, 0.65f);

        // map_kit.gd's albedo of the pieces the boxes stand for: "floor" (polished slab concrete), "wall_upper" and
        // "header" (the cladding: most of a wall bay, and the lintel), "roof" (with its self-light).
        static readonly Color FloorColor = new Color(0.74f, 0.74f, 0.75f);
        static readonly Color CladdingColor = new Color32(0xe6, 0xea, 0xf0, 0xff);
        static readonly Color RoofColor = new Color(0.86f, 0.87f, 0.9f);
        static readonly Color RoofEmission = new Color(0.36f, 0.37f, 0.39f);

        static readonly IReadOnlyList<Rect> NoRects = Array.Empty<Rect>();
        static readonly IReadOnlyList<Vector3> NoPoints = Array.Empty<Vector3>();
        static readonly IReadOnlyList<Collider> NoColliders = Array.Empty<Collider>();
        static IReadOnlyList<Box> boxes;

        public GameObject Root { get; private set; }
        public Light Sun { get; private set; }
        public string MapName => MAP_NAME;
        /// <summary>map_rect: the hall interior plus both spawn alcoves (and the wall caps around them), Godot X / Z.</summary>
        public Rect MapRect => new Rect(-HX - AL_D - 0.6f, -HZ - 0.6f, (HX + AL_D + 0.6f) * 2f, (HZ + 0.6f) * 2f);
        public Vector3 SpawnA => GodotSpace.ToUnity(new GVec3(-HX - 2f, 0f, 0f));
        public float SpawnAYaw => (float)(-Math.PI * 0.5);     // facing +X (into the hall)
        public Vector3 SpawnB => GodotSpace.ToUnity(new GVec3(HX + 2f, 0f, 0f));
        public float SpawnBYaw => (float)(Math.PI * 0.5);      // facing -X
        public Vector3 ZoneCenter => GodotSpace.ToUnity(new GVec3(0f, 0f, 0f));
        public float ZoneStartRadius => ZONE_START_R;
        /// <summary>None: the shell's colliders leave no footprint (only the layout's pieces do).</summary>
        public IReadOnlyList<Rect> Obstacles => NoRects;
        /// <summary>None: _make_cover_points works round the obstacles.</summary>
        public IReadOnlyList<Vector3> CoverPoints => NoPoints;

        /// <summary>The greybox has no spawn barriers (map_builder.gd _barrier_half is the world lane's).</summary>
        public void SetBarriers(bool on)
        {
        }

        public IReadOnlyList<Collider> BarrierBodies() => NoColliders;

        /// <summary>
        /// Nothing to change: apply_quality hides minor decoration and switches small props' shadows, and the greybox has
        /// neither; the sun's shadow filter is each graphics level's URP asset.
        /// </summary>
        public void ApplyQuality(int g)
        {
        }

        /// <summary>The shell's boxes in the order map_builder.gd makes their colliders (greybox.json's order).</summary>
        public static IReadOnlyList<Box> Boxes()
        {
            if (boxes != null)
                return boxes;
            var list = new List<Box>(19);
            // _floor: the hall and both alcoves (floor colliders only inside the building)
            list.Add(new Box(KindFloor, new GVec3(0f, -1f, 0f), new GVec3(HX * 2f + 1.4f, 2f, HZ * 2f + 1.4f), 0f));
            foreach (float sx in new[] { -1f, 1f })
                list.Add(new Box(KindFloor, new GVec3(sx * (HX + AL_D * 0.5f), -1f, 0f), new GVec3(AL_D + 0.8f, 2f, AL_HW * 2f + 1.4f), 0f));
            for (int side = 0; side < 2; side++)
            {
                // _S: identity for the west half (A), turned PI about Y for the east half (B)
                float turn = side == 0 ? 0f : (float)Math.PI;
                // _shell_half: the north wall (its copy is the south wall), the west short wall either side of the alcove,
                // the alcove's back and sides
                WallRun(list, turn, new GVec3(-HX, 0f, -HZ), new GVec3(HX, 0f, -HZ), new GVec3(0f, 0f, 1f));
                WallRun(list, turn, new GVec3(-HX, 0f, -HZ), new GVec3(-HX, 0f, -AL_HW), new GVec3(1f, 0f, 0f));
                WallRun(list, turn, new GVec3(-HX, 0f, AL_HW), new GVec3(-HX, 0f, HZ), new GVec3(1f, 0f, 0f));
                WallRun(list, turn, new GVec3(-HX - AL_D, 0f, -AL_HW), new GVec3(-HX - AL_D, 0f, AL_HW), new GVec3(1f, 0f, 0f));
                WallRun(list, turn, new GVec3(-HX - AL_D, 0f, -AL_HW), new GVec3(-HX, 0f, -AL_HW), new GVec3(0f, 0f, 1f));
                WallRun(list, turn, new GVec3(-HX - AL_D, 0f, AL_HW), new GVec3(-HX, 0f, AL_HW), new GVec3(0f, 0f, -1f));
                // the alcove's ceiling and the lintel above its mouth (_xf: the half's transform, no turn of their own)
                list.Add(new Box(KindCeiling, Turn(turn, new GVec3(-HX - AL_D * 0.5f, AL_H + 0.15f, 0f)),
                    new GVec3(AL_D + 0.4f, 0.3f, AL_HW * 2f + 0.4f), turn));
                list.Add(new Box(KindLintel, Turn(turn, new GVec3(-HX - 0.1f, AL_H + (WALL_H - AL_H) * 0.5f, 0f)),
                    new GVec3(0.4f, WALL_H - AL_H, AL_HW * 2f + 0.4f), turn));
            }
            boxes = list;
            return boxes;
        }

        /// <summary>
        /// The shell's boxes as the movement's data (unity/arena STEP 1c; the owner's 22:40 change): a new MotionWorld
        /// holding every box of Boxes() in its order, on LAYER_WORLD, with half its size and its turn, in Godot space.
        /// FighterMotion steps the fighters through it (the match server steps the same boxes); the Unity colliders stay
        /// for the camera and the effects. The world lane's engine-free collider data replaces it with its MapBuilder.
        /// </summary>
        public static MotionWorld NewMotionWorld()
        {
            var world = new MotionWorld();
            var list = Boxes();
            for (int i = 0; i < list.Count; i++)
            {
                var box = list[i];
                var half = new GVec3(box.Size.x * 0.5f, box.Size.y * 0.5f, box.Size.z * 0.5f);
                world.AddBox(box.Center, half, box.Yaw, MotionWorld.LayerWorld);
            }
            return world;
        }

        /// <summary>The Unity layer of a box's renderer (its collider is always on Layers.World).</summary>
        public static int RendererLayer(string kind)
        {
            switch (kind)
            {
                case KindFloor: return Layers.World;
                case KindCeiling: return Layers.Roof;
                default: return Layers.Walls;
            }
        }

        public void Build(Transform parent)
        {
            if (Root != null)
                throw new InvalidOperationException("GreyboxMap.Build runs once");
            Root = new GameObject("Greybox") { layer = Layers.World };
            Root.transform.SetParent(parent, false);
            // the walls keep the sun off (map_builder.gd: the sun's cull mask leaves LAYER_WALLS out)
            var floor = Greybox.NewMaterial("Greybox floor", FloorColor, true);
            var cladding = Greybox.NewMaterial("Greybox cladding", CladdingColor, false);
            var roof = Greybox.NewMaterial("Greybox roof", RoofColor, true, RoofEmission);
            var cube = Greybox.PrimitiveMesh(PrimitiveType.Cube);
            var list = Boxes();
            for (int i = 0; i < list.Count; i++)
            {
                var box = list[i];
                var material = box.Kind == KindFloor ? floor : box.Kind == KindCeiling ? roof : cladding;
                AddBox(box, box.Kind + " " + i, cube, material);
            }
            Sun = AddSun();
        }

        void AddBox(Box box, string name, Mesh cube, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.layer = RendererLayer(box.Kind);
            var t = go.transform;
            t.SetParent(Root.transform, false);
            t.localPosition = GodotSpace.ToUnity(box.Center);
            t.localRotation = Quaternion.Euler(0f, GodotSpace.YawToUnityDeg(box.Yaw), 0f);
            t.localScale = new Vector3(box.Size.x, box.Size.y, box.Size.z);
            go.GetComponent<MeshFilter>().sharedMesh = cube;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            // the collider: a unit box under the box's own transform (on a child when the renderer is not on World)
            var holder = go;
            if (go.layer != Layers.World)
            {
                holder = new GameObject("Collider") { layer = Layers.World };
                holder.transform.SetParent(t, false);
            }
            holder.AddComponent<BoxCollider>();
        }

        Light AddSun()
        {
            var go = new GameObject("Sun");
            go.transform.SetParent(Root.transform, false);
            // Godot turns a node by Y, then X, then Z of rotation_degrees (YXZ), as Unity's Euler does; GodotSpace's
            // mirror of Z turns the signs of the X and Y angles.
            go.transform.localRotation = Quaternion.Euler(-SunRotationDegrees.x, -SunRotationDegrees.y, SunRotationDegrees.z);
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = SunColor;
            light.intensity = SunEnergy;
            light.shadows = LightShadows.Soft;
            light.cullingMask = ~(1 << Layers.Walls);      // light_cull_mask = 0xFFFFF & ~LAYER_WALLS
            return light;
        }

        // _wall_run's collider: "inner face 0.08 in front of the cladding crests, 0.7 thick", its bay front (-Z) toward
        // the hall; a, b and n are in the west half's own coordinates, `turn` is the half's turn about Y.
        static void WallRun(List<Box> list, float turn, GVec3 a, GVec3 b, GVec3 n)
        {
            GVec3 d = b - a;
            float length = (float)Math.Sqrt(d.x * d.x + d.y * d.y + d.z * d.z);
            GVec3 wa = Turn(turn, a);
            GVec3 wb = Turn(turn, b);
            GVec3 wn = Turn(turn, n);
            float yaw = (float)Math.Atan2(-wn.x, -wn.z);
            GVec3 mid = (wa + wb) * 0.5f + wn * (0.08f - 0.35f) + new GVec3(0f, WALL_H * 0.5f, 0f);
            list.Add(new Box(KindWall, mid, new GVec3(length + 0.1f, WALL_H, 0.7f), yaw));
        }

        // Godot's Basis(Vector3.UP, angle) * v: the right-handed turn about +Y.
        static GVec3 Turn(float angle, GVec3 v)
        {
            if (angle == 0f)
                return v;
            float c = (float)Math.Cos(angle);
            float s = (float)Math.Sin(angle);
            return new GVec3(v.x * c + v.z * s, v.y, -v.x * s + v.z * c);
        }
    }
}
