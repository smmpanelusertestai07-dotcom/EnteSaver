// World lane: scripts/arena.gd _build_zone and _update_zone_mesh at the pin 19eeff1 (lanes/world.txt STEP 3, "the zone wall"):
// the safe zone's wall, a see-through cylinder of moving stripes that stands on the zone's edge. arena.gd makes it once (a
// MeshInstance3D with a CylinderMesh and a ShaderMaterial of its own, hidden, on the actors' visual layer, so the minimap's
// top-down render skips it) and sizes it to the zone as it shrinks. The arena lane's Arena calls ZoneWall.Build where arena.gd
// calls _build_zone, Place where it calls _update_zone_mesh, and sets Visible where it sets the mesh's visible.
// The mesh is Godot's CylinderMesh with _build_zone's values (MapKit's GodotCylinder), converted as MapKit converts every
// Godot mesh (positions and normals by GodotSpace, V to Unity's 1 - V); the material is Shaders/Resources/WorldZone.shader,
// _build_zone's shader code, and Fragment is that shader's C# twin: Tests/Game/World/ZoneWallTests.cs checks the mesh, the
// placing and the twin against Godot (Goldens/World/zone_dump.json, made by Goldens/World/make_zone_dump.gd with the game's
// own code and a frame of its renderer). Keep the twin and the shader the same.
// What Godot's renderer (the Compatibility renderer, the game's) does with the shader, ported: its ALBEDO is an sRGB colour
// (the tint uniform as it is, mixed toward white) that the renderer makes linear with its srgb_to_linear; that colour is
// then fogged and toned as every surface is (WorldLook.hlsl WorldOutput); the alpha is kept.
// NOT THE SAME: where the wall is blended. Godot blends it over what is behind it in its 3D buffer, which holds sRGB values
// (the scene shader's linear_to_srgb, before the post pass tones the frame); URP blends linear values after the tone (the
// world shaders give the toned colour, linear until the screen's sRGB encoding). A pass cannot read what is behind it, so
// the port blends as URP does. Godot's own frames of the wall's tint at its alpha 0.42 over grey floors
// (Goldens/World/blend_dump.json, Tests/Game/World/MapBlendTests.cs) show what that costs: over floors of 81/255 and
// lighter the port is within 5 bytes of Godot, over darker ground it is brighter: 17 bytes over 41/255, 29 over 13/255, 47
// over black. The exact fix is a post pass (WorldLook.hlsl: blends; the integrator's decision).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WolfArena.Game.World
{
    public sealed class ZoneWall : IDisposable
    {
        // ---- _build_zone's CylinderMesh
        public const float RADIUS = 1f;               // top_radius, bottom_radius: the zone's radius is the node's scale
        public const float HEIGHT = 12f;
        public const int RADIAL_SEGMENTS = 64;
        public const int RINGS = 4;                   // (CylinderMesh's default: _build_zone keeps it)
        public const bool CAPS = false;               // cap_top, cap_bottom
        /// _update_zone_mesh: the wall's centre stands this high over the zone's centre (half its height: it stands on
        /// the floor).
        public const float LIFT = 6f;
        /// The shader's `uniform vec4 tint : source_color` (its default: _build_zone sets none), sRGB as the shader code
        /// sees it: the Compatibility renderer passes a source_color uniform to the shader as it is.
        public static readonly Vector4 TINT = new Vector4(0.35f, 0.62f, 1.0f, 0.42f);
        /// Resources name of the wall's shader (Assets/WolfArena/Shaders/Resources/WorldZone.shader: it ships).
        public const string ShaderName = "WorldZone";
        public static readonly int TintId = Shader.PropertyToID("_Tint");

        static Shader shader;
        Mesh mesh;
        Material material;

        /// The wall (named "ZoneWall"), under the Transform Build was given; null once disposed.
        public GameObject Root { get; private set; }

        /// The wall's renderer.
        public MeshRenderer Renderer { get; private set; }

        ZoneWall() { }

        /// arena.gd _build_zone: the wall under `parent`, hidden until the arena shows it, cast no shadow, on the actors'
        /// layer (CharacterModel.LAYER_ACTORS: Layers.Actors).
        public static ZoneWall Build(Transform parent)
        {
            if (shader == null)
                shader = MapMaterials.LoadShader(ShaderName);
            var w = new ZoneWall { mesh = MakeMesh(), material = new Material(shader) { name = "ZoneWall" } };
            w.material.SetVector(TintId, TINT);                  // as it is: SetColor would make it linear
            w.Root = new GameObject("ZoneWall") { layer = Layers.Actors };
            w.Root.transform.SetParent(parent, false);
            w.Root.AddComponent<MeshFilter>().sharedMesh = w.mesh;
            MeshRenderer r = w.Root.AddComponent<MeshRenderer>();
            r.sharedMaterial = w.material;
            r.shadowCastingMode = ShadowCastingMode.Off;          // cast_shadow SHADOW_CASTING_SETTING_OFF
            r.receiveShadows = false;                             // (unshaded: nothing lights it)
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            w.Renderer = r;
            w.Root.SetActive(false);                              // _zone_mesh.visible = false
            return w;
        }

        /// The wall's visibility (arena.gd: hidden at the build, `_zone_mesh.visible = not practice` when the fight starts).
        public bool Visible
        {
            get => Root != null && Root.activeSelf;
            set
            {
                if (Root != null)
                    Root.SetActive(value);
            }
        }

        /// arena.gd _update_zone_mesh: the wall round the zone of centre `zoneCenter` (Unity space, on the floor) and
        /// radius `zoneRadius`: scaled to the radius across, standing LIFT over the centre. Allocates nothing.
        public void Place(Vector3 zoneCenter, float zoneRadius)
        {
            Transform t = Root.transform;
            t.localScale = new Vector3(zoneRadius, 1f, zoneRadius);
            t.position = zoneCenter + Vector3.up * LIFT;
        }

        /// Frees the wall, its mesh and its material.
        public void Dispose()
        {
            Free(Root);
            Free(mesh);
            Free(material);
            Root = null;
            Renderer = null;
            mesh = null;
            material = null;
        }

        static void Free(UnityEngine.Object o)
        {
            if (o == null)
                return;
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(o);
            else
                UnityEngine.Object.DestroyImmediate(o);
        }

        /// _build_zone's CylinderMesh (radius 1, height 12, open at both ends, 64 segments round, 4 rings: 6 rows of 65
        /// vertices from the top down) as a Unity mesh: Godot's vertices in Godot's order, positions and normals by
        /// GodotSpace, UVs to Unity's 1 - V (WorldZone.shader turns them back), Godot's triangles in Godot's order (the
        /// mirror keeps a triangle's turn on the screen: MapKit says why; the shader draws both faces anyway).
        public static Mesh MakeMesh()
        {
            new GodotCylinder
            {
                TopRadius = RADIUS, BottomRadius = RADIUS, Height = HEIGHT, RadialSegments = RADIAL_SEGMENTS, Rings = RINGS,
                CapTop = CAPS, CapBottom = CAPS,
            }.Arrays(out List<Vector3> points, out List<Vector3> normals, out List<Vector2> uvs, out List<int> indices);
            var pos = new Vector3[points.Count];
            var nrm = new Vector3[points.Count];
            var uv = new Vector2[points.Count];
            for (int i = 0; i < points.Count; i++)
            {
                pos[i] = GodotVec.ToUnity(points[i]);
                nrm[i] = GodotVec.ToUnity(normals[i]);
                uv[i] = new Vector2(uvs[i].x, 1f - uvs[i].y);
            }
            var m = new Mesh { name = "ZoneWall" };
            m.SetVertices(pos);
            m.SetNormals(nrm);
            m.SetUVs(0, uv);
            m.SetTriangles(indices, 0, true);
            m.RecalculateBounds();
            m.UploadMeshData(!Application.isEditor);
            return m;
        }

        // ---------------------------------------------------------------- the shader's maths (WorldZone.shader's twin)

        /// _build_zone's fragment for Godot's UV at shader time `time`: `color` the linear scene colour the renderer makes
        /// of its ALBEDO (srgb_to_linear, the Compatibility renderer's approximation: MapLook.SrgbToLinear), before the fog
        /// and the tone; `alpha` its ALPHA.
        ///   float stripes = 0.5 + 0.5 * sin((UV.x * 260.0 + UV.y * 30.0) + TIME * 3.0);
        ///   float fade = smoothstep(1.0, 0.35, UV.y) * smoothstep(0.0, 0.08, UV.y);
        ///   ALBEDO = mix(tint.rgb, vec3(1.0), 0.25 * stripes);
        ///   ALPHA = tint.a * (0.4 + 0.6 * stripes) * fade;
        public static void Fragment(Vector2 uv, float time, out Vector3 color, out float alpha)
        {
            float stripes = 0.5f + 0.5f * Mathf.Sin((uv.x * 260f + uv.y * 30f) + time * 3f);
            float fade = GodotSmoothstep(1f, 0.35f, uv.y) * GodotSmoothstep(0f, 0.08f, uv.y);
            float k = 0.25f * stripes;
            var albedo = new Vector3(TINT.x + (1f - TINT.x) * k, TINT.y + (1f - TINT.y) * k, TINT.z + (1f - TINT.z) * k);
            color = new Vector3(MapLook.SrgbToLinear(albedo.x), MapLook.SrgbToLinear(albedo.y), MapLook.SrgbToLinear(albedo.z));
            alpha = TINT.w * (0.4f + 0.6f * stripes) * fade;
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
