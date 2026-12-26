// World lane: map_kit.gd's material library at the pin 19eeff1 (mat(), _make(), _std(), _set_tex(), _emissive(),
// _container_material(), _barrier_shader(); lanes/world.txt STEP 1d and 1e). Every key's StandardMaterial3D values are kept as
// Godot sets them (MapMaterialDef: sRGB colours, roughness, metallic, specular, textures and their UV scale/offset,
// emission, transparency, shading, culling, depth writes, vertex colours, shadows), checked against
// Goldens/World/map_dump.json "materials", and turned into Unity materials of the world shaders
// (Assets/WolfArena/Shaders/Resources: WorldMap is StandardMaterial3D's model for this map's keys, WorldContainer
// map_kit.gd's container shader (paint, paint_fine, wood_open: the prop sets' containers), WorldBarrier the two
// spawn-barrier shaders). They are custom shaders on purpose: a build ships only the shaders something in it
// references, and URP's Lit is not one of them when its materials are made at run time; WorldMap also keeps what Lit
// cannot (Godot's dielectric specular 0.16 * specular^2, the walls the sun leaves out).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WolfArena.Game.World
{
    /// One key of the library with Godot's values. Class is "StandardMaterial3D" or "ShaderMaterial" (Shader names
    /// which: "container", "barrier_wall", "barrier_floor").
    public sealed class MapMaterialDef
    {
        public string Key;
        public string Class = "StandardMaterial3D";
        public string Shader;
        // StandardMaterial3D (Godot's defaults where _make leaves them)
        public Color Albedo = Color.white;           // albedo_color (sRGB)
        public string AlbedoTexture;                 // assets/textures/<name>.png, or null
        public float Roughness = 1f;
        public float Metallic;
        public float Specular = 0.5f;                // metallic_specular
        public string NormalTexture;                 // normal_enabled when set
        public float NormalScale = 1f;
        public bool EmissionEnabled;
        public Color Emission = Color.black;         // sRGB
        public float EmissionEnergy = 1f;            // emission_energy_multiplier
        public Vector3 Uv1Scale = Vector3.one;
        public Vector3 Uv1Offset = Vector3.zero;
        public int Transparency;                     // 0 disabled, 1 alpha, 2 alpha scissor
        public float AlphaScissor = 0.5f;
        public int ShadingMode = 1;                  // 0 unshaded, 1 per pixel
        public int CullMode;                         // 0 back, 1 front, 2 disabled
        public int DepthDrawMode;                    // 0 opaque only, 1 always, 2 disabled
        public bool VertexColorAsAlbedo, VertexColorIsSrgb, DisableReceiveShadows;
        public bool DisableFog;                      // [sp-lineup] disable_fog (WorldMap.shader _NoFog: the lobby's glows)
        public int TextureFilter = 3;                // 3 linear with mipmaps, 5 ... anisotropic
        public bool Slanted;                         // (ours) finer where there is no anisotropic filter: MapLook.SLANT_MIP
        // the container ShaderMaterial (map_kit.gd _container_material)
        public string ContainerTexture;
        public Color Tint = Color.white;
        public Vector2 UvScale = Vector2.one, UvOffset = Vector2.zero;
        public bool InstanceColors, OpenInside;
        public float Rib;
        // the closed starts' two ShaderMaterials (map_kit.gd _barrier_shader): their colour is Tint
        public Vector4 Amount;
        public float Drift;
    }

    public sealed class MapMaterials
    {
        /// Resources names of the world shaders (Assets/WolfArena/Shaders/Resources/<name>.shader: they ship).
        public const string MapShader = "WorldMap";
        public const string ContainerShader = "WorldContainer";
        public const string BarrierShader = "WorldBarrier";
        /// The sky behind the map (MapLook: Godot draws its environment's sky there).
        public const string SkyShader = "WorldSky";

        static Shader mapShader, containerShader, barrierShader;
        readonly Dictionary<string, Material> made = new Dictionary<string, Material>(StringComparer.Ordinal);
        readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);

        /// A world shader from Resources; it throws when the build lost it (the map would draw nothing).
        public static Shader LoadShader(string name)
        {
            var s = Resources.Load<Shader>(name);
            if (s == null)
                throw new InvalidOperationException("WolfArena: the world shader Resources/" + name
                    + ".shader is not in this build");
            return s;
        }

        /// map_kit.gd tex(): a shared texture by name, null when the file does not exist.
        public Texture2D Tex(string file)
        {
            if (file == null)
                return null;
            if (!textures.TryGetValue(file, out Texture2D t))
            {
                t = Resources.Load<Texture2D>(MapKit.TEX + file);
                textures[file] = t;
            }
            return t;
        }

        /// The Unity material of a key (one per key, made on first use, as map_kit.gd mat()). sunLit false: the
        /// material of a wall renderer the sun and the fill light leave out (the Godot game's walls: MapStyle.WallsLit).
        /// fillLit false: the one of a renderer that the fill light alone leaves out, by its culling mask (every wall:
        /// MapBuilder.BuildEnvironment). The short programs have that light as a number, for which there is no mask; so what lies on
        /// a wall and elsewhere has two materials.
        public Material Get(string key, bool sunLit = true, bool fillLit = true)
        {
            string id = !sunLit ? key + "#walls" : !fillLit ? key + "#nofill" : key;
            if (made.TryGetValue(id, out Material m))
                return m;
            m = Create(Def(key), sunLit, sunLit && fillLit);
            made[id] = m;
            return m;
        }

        /// Destroys every material made so far but those in `keep` (MapBuilder.Dispose; ShaderWarmup keeps the ones it
        /// warmed); the textures are assets and stay.
        public void DestroyAll(ICollection<Material> keep = null)
        {
            foreach (Material m in made.Values)
            {
                if (m == null || (keep != null && keep.Contains(m)))
                    continue;
                if (Application.isPlaying)
                    UnityEngine.Object.Destroy(m);
                else
                    UnityEngine.Object.DestroyImmediate(m);
            }
            made.Clear();
        }

        Material Create(MapMaterialDef d, bool sunLit, bool fillLit)
        {
            if (d.Class == "ShaderMaterial")
            {
                if (d.Shader == "barrier_wall" || d.Shader == "barrier_floor")
                {
                    if (barrierShader == null)
                        barrierShader = LoadShader(BarrierShader);
                    var b = new Material(barrierShader) { name = d.Key };
                    b.SetFloat("_Strip", d.Shader == "barrier_floor" ? 1f : 0f);
                    b.SetVector("_Tint", new Vector4(d.Tint.r, d.Tint.g, d.Tint.b, 0f));
                    b.SetVector("_Amount", d.Amount);
                    b.SetFloat("_Drift", d.Drift);
                    return b;
                }
                if (d.Shader == "container")
                    return ContainerMaterial(d, sunLit, fillLit);
                throw new NotSupportedException("WolfArena: no world shader for the ShaderMaterial " + d.Key + " ("
                    + d.Shader + ")");
            }
            return Standard(d, Tex(d.AlbedoTexture), Tex(d.NormalTexture), sunLit, fillLit);
        }

        /// A StandardMaterial3D's Unity material (the WorldMap shader) from its Godot values and its textures, null for
        /// none. MapMaterials makes the map's keys with it, Effects the bullet holes' material (effects.gd
        /// _hole_material, whose texture is drawn in code).
        public static Material Standard(MapMaterialDef d, Texture2D albedo, Texture2D normal, bool sunLit = true, bool fillLit = true)
        {
            if (mapShader == null)
                mapShader = LoadShader(MapShader);
            var m = new Material(mapShader) { name = d.Key };
            // albedo_color as written (sRGB): the shader multiplies it with the texture and the vertex colour, then
            // makes the product linear with Godot's srgb_to_linear, as Godot's Compatibility renderer does
            m.SetVector("_BaseColor", new Vector4(d.Albedo.r, d.Albedo.g, d.Albedo.b, d.Albedo.a));
            if (albedo != null)
                m.SetTexture("_BaseMap", albedo);
            // uv1_scale / uv1_offset: Godot's UV = uv * scale + offset with V down the image; the meshes hold
            // 1 - V (Unity's V up), so the offset on V becomes 1 - offset - scale.
            var scale = new Vector2(d.Uv1Scale.x, d.Uv1Scale.y);
            m.SetTextureScale("_BaseMap", scale);
            m.SetTextureOffset("_BaseMap", new Vector2(d.Uv1Offset.x, 1f - d.Uv1Offset.y - d.Uv1Scale.y));
            if (normal != null)
            {
                m.SetTexture("_BumpMap", normal);
                m.SetFloat("_BumpScale", d.NormalScale);
            }
            else
            {
                m.SetFloat("_BumpScale", 0f);
            }
            m.SetFloat("_Roughness", d.Roughness);
            m.SetFloat("_Metallic", d.Metallic);
            m.SetFloat("_Specular", d.Specular);
            // emission: Godot's srgb_to_linear of (the colour (sRGB) x its energy), as the renderer computes it
            Vector3 e = EmissionLinear(d);
            m.SetVector("_Emission", new Vector4(e.x, e.y, e.z, 0f));
            m.SetFloat("_UseVertexColor", d.VertexColorAsAlbedo ? 1f : 0f);
            // vertex_color_is_srgb changes nothing on Godot's Compatibility renderer (blend_dump.json "albedo")
            m.SetFloat("_AlphaCurve", d.Key == "decals" ? MapLook.DECAL_ALPHA_CURVE : 1f);
            m.SetFloat("_Unshaded", d.ShadingMode == 0 ? 1f : 0f);
            m.SetFloat("_NoFog", d.DisableFog ? 1f : 0f);       // [sp-lineup]
            m.SetFloat("_Slanted", d.Slanted ? 1f : 0f);
            m.SetFloat("_ReceiveShadows", d.DisableReceiveShadows ? 0f : 1f);
            m.SetFloat("_SunLit", sunLit ? 1f : 0f);
            m.SetFloat("_FillLit", fillLit ? 1f : 0f);
            SetCutOut(m, d.Transparency == 2, d.AlphaScissor);
            m.SetFloat("_Cull", (float)(d.CullMode == 2 ? CullMode.Off : d.CullMode == 1 ? CullMode.Front : CullMode.Back));
            bool blend = d.Transparency == 1;
            m.SetFloat("_SrcBlend", (float)(blend ? BlendMode.SrcAlpha : BlendMode.One));
            m.SetFloat("_DstBlend", (float)(blend ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
            // depth_draw_mode: 0 writes depth for opaque surfaces only, 1 always, 2 never
            bool zwrite = d.DepthDrawMode == 1 || (d.DepthDrawMode == 0 && !blend);
            m.SetFloat("_ZWrite", zwrite ? 1f : 0f);
            m.renderQueue = blend ? d.Key == WAY ? UNDER_THE_SHADE_QUEUE : (int)RenderQueue.Transparent : d.Transparency == 2 ? (int)RenderQueue.AlphaTest
                : d.Key == "void" ? UNDER_THE_FLOOR_QUEUE : (int)RenderQueue.Geometry;
            m.SetOverrideTag("RenderType", blend ? "Transparent" : d.Transparency == 2 ? "TransparentCutout" : "Opaque");
            m.SetShaderPassEnabled("ShadowCaster", !blend);
            return m;
        }

        /// When the ground round the building ("void") is drawn: after every other solid thing. It lies in the floor's batch,
        /// 6 cm under the floor, and the top-down map alone sees it; drawn before the floor it would be shaded all over the
        /// lower half of the picture and then painted over.
        public const int UNDER_THE_FLOOR_QUEUE = (int)RenderQueue.Geometry + 100;

        /// When the ways on the floor are drawn: after every solid thing and before the dark under a fighter's feet (Effects.ShadeMat).
        public const int UNDER_THE_SHADE_QUEUE = (int)RenderQueue.Transparent - 20;

        /// The shaders' variant that cuts holes (WorldMap, Character: their alpha scissor).
        public const string CUT_OUT = "_ALPHATEST_ON";

        /// Whether a material of a shader with a cut-out leaves its pixels out under `threshold` of alpha. Only those that do
        /// have the program with the discard in it: a phone's GPU shades every pixel of a surface drawn with such a program,
        /// also the ones a nearer thing hides.
        public static void SetCutOut(Material m, bool on, float threshold)
        {
            m.SetFloat("_AlphaClip", on ? 1f : 0f);
            m.SetFloat("_Cutoff", threshold);
            if (on)
                m.EnableKeyword(CUT_OUT);
            else
                m.DisableKeyword(CUT_OUT);
        }

        /// _container_material(): the container shader with the key's parameters. Godot's shader code sees its
        /// source_color tint as stored (sRGB: the Compatibility renderer), so _Tint holds those values as they are
        /// (SetVector: SetColor would make them linear); the texture's uv_scale / uv_offset go to _BaseMap's scale and
        /// offset as WorldMap's uv1 (V up: the V offset becomes 1 - offset - scale).
        Material ContainerMaterial(MapMaterialDef d, bool sunLit, bool fillLit)
        {
            if (containerShader == null)
                containerShader = LoadShader(ContainerShader);
            var m = new Material(containerShader) { name = d.Key };
            Texture2D albedo = Tex(d.ContainerTexture);
            if (albedo != null)
                m.SetTexture("_BaseMap", albedo);
            m.SetTextureScale("_BaseMap", d.UvScale);
            m.SetTextureOffset("_BaseMap", new Vector2(d.UvOffset.x, 1f - d.UvOffset.y - d.UvScale.y));
            m.SetVector("_Tint", new Vector4(d.Tint.r, d.Tint.g, d.Tint.b, d.Tint.a));
            m.SetFloat("_InstanceColors", d.InstanceColors ? 1f : 0f);
            m.SetFloat("_Roughness", d.Roughness);
            m.SetFloat("_Metallic", d.Metallic);
            m.SetFloat("_Specular", d.Specular);
            m.SetFloat("_Rib", d.Rib);
            m.SetFloat("_OpenInside", d.OpenInside ? 1f : 0f);
            m.SetFloat("_SunLit", sunLit ? 1f : 0f);
            m.SetFloat("_FillLit", fillLit ? 1f : 0f);
            return m;
        }

        /// Whether a key's material reads the vertex colour (a prop set's instance colour): vertex_color_use_as_albedo,
        /// or the container shader with instance_colors.
        public static bool ReadsVertexColor(string key)
        {
            MapMaterialDef d = Def(key);
            return d.VertexColorAsAlbedo || (d.Shader == "container" && d.InstanceColors);
        }

        /// Whether a key's material is the container shader, which reads the vertex's place and normal in its prop.
        public static bool IsContainer(string key) => Def(key).Shader == "container";

        // ---------------------------------------------------------------- the library (map_kit.gd _make)

        static Dictionary<string, MapMaterialDef> defs;
        static MapStyle defsStyle;

        /// Every key map_kit.gd _make() knows, with Godot's values and the paints of the map that is being built
        /// (MapStyle.Current).
        public static IReadOnlyDictionary<string, MapMaterialDef> Defs
        {
            get
            {
                MapStyle style = MapStyle.Current;
                if (defs == null || !ReferenceEquals(defsStyle, style))
                {
                    defs = MakeDefs(style);
                    defsStyle = style;
                }
                return defs;
            }
        }

        /// The definition of a key; an unknown key gets _make's default (a plain grey StandardMaterial3D).
        public static MapMaterialDef Def(string key)
        {
            if (Defs.TryGetValue(key, out MapMaterialDef d))
                return d;
            MapMaterialDef g = Std(key, new Color(0.6f, 0.6f, 0.6f));
            return g;
        }

        /// _std(): the map's StandardMaterial3D (metallic_specular 0.45, 4x anisotropic filtering).
        static MapMaterialDef Std(string key, Color color, float rough = 0.8f, float metal = 0f) => new MapMaterialDef
        {
            Key = key, Albedo = color, Roughness = rough, Metallic = metal, Specular = 0.45f, TextureFilter = 5,
        };

        static MapMaterialDef SetTex(MapMaterialDef m, string albedo, string normal = null, float nscale = 1f)
        {
            m.AlbedoTexture = albedo;
            if (normal != null)
            {
                m.NormalTexture = normal;
                m.NormalScale = nscale;
            }
            return m;
        }

        /// _emissive(): a dark base lit by its emission.
        static MapMaterialDef Emissive(string key, Color color, float energy)
        {
            MapMaterialDef m = Std(key, new Color(0.08f, 0.08f, 0.08f), 0.5f);
            m.EmissionEnabled = true;
            m.Emission = color;
            m.EmissionEnergy = energy;
            return m;
        }

        static MapMaterialDef Uv(MapMaterialDef m, float sx, float sy, float ox = 0f, float oy = 0f)
        {
            m.Uv1Scale = new Vector3(sx, sy, 1f);
            m.Uv1Offset = new Vector3(ox, oy, 0f);
            return m;
        }

        /// _container_material(): the container paint ShaderMaterial (the prop sets' containers).
        static MapMaterialDef Container(string key, string albedo, Color tint, Vector2 uvScale, Vector2 uvOffset,
            bool instanceColors, float rough, float metal, bool openInside) => new MapMaterialDef
        {
            Key = key, Class = "ShaderMaterial", Shader = "container", ContainerTexture = albedo, Tint = tint,
            UvScale = uvScale, UvOffset = uvOffset, InstanceColors = instanceColors, Roughness = rough, Metallic = metal,
            Specular = 0.45f, Rib = instanceColors ? 0.22f : 0f, OpenInside = openInside,
        };

        static Dictionary<string, MapMaterialDef> MakeDefs(MapStyle s)
        {
            var list = new List<MapMaterialDef>
            {
                // polished slab concrete, UVs come from the floor mesh (1 UV = one 4 m slab)
                Slanted(SetTex(Std("floor", s.Floor, 0.6f), "floor_concrete", "floor_concrete_n", 0.55f)),
                // container paint: near-white texture x per-instance colour (MultiMesh colours), the rib slopes shaded a
                // little darker. Box-projected prop UVs are in metres (V = 1 - height): one tile = 4 m wide and exactly
                // one container height (2.591 m), top at V = 0.
                Container("paint", "container_paint", Color.white, new Vector2(0.25f, (float)(1.0 / 2.591)),
                    new Vector2(0f, (float)(1.0 - 1.0 / 2.591)), true, 0.58f, 0.18f, false),
                // the walk-through container: its walls are seen from ~1 m inside, so the paint uses the finer variant
                // (1 tile = 2 m wide, spots about half the size), and the inside faces get darker away from the open ends
                Container("paint_fine", "container_paint_fine", Color.white, new Vector2(0.5f, (float)(1.0 / 2.591)),
                    new Vector2(0f, (float)(1.0 - 1.0 / 2.591)), true, 0.58f, 0.18f, true),
                // plank floor of the walk-through container (as wood_floor, darker inside)
                Container("wood_open", "wood_planks", s.WoodOpen, new Vector2(0.6f, 0.6f), Vector2.zero,
                    false, 0.8f, 0f, true),
                BarrelPaint(),
                // one bay = 6 x 9 m (bay UVs in metres, centred on the bay, V = 1 - height)
                WallLower(s),
                Uv(SetTex(Std("wall_upper", s.WallUpper, 0.68f, 0.05f), "wall_grime"), 1f / 6f, 1f / 9f, 0.5f, 8f / 9f),
                // flat cladding (lintels, gables): the grime texture carries the baked ribs
                Uv(SetTex(Std("header", s.Header, 0.68f, 0.05f), "wall_grime"), 1f / 6f, 1f / 9f),
                Std("steel", s.Steel, 0.45f, 0.55f),
                Std("frame", s.Frame, 0.5f, 0.35f),
                Window(s),
                Roof(s),
                Std("truss", s.Truss, 0.65f, 0.3f),
                Std("purlin", s.Purlin, 0.65f, 0.3f),
                Emissive("lamp", s.Lamp, s.LampEnergy),
                Std("lamp_housing", new Color(0.9f, 0.92f, 0.94f), 0.4f, 0.25f),
                Uv(SetTex(Std("crate", s.Crate, 0.8f), "crate_wood"), 0.8f, 0.8f),
                Uv(SetTex(Std("crate_dark", s.CrateDark, 0.85f), "crate_wood"), 0.8f, 0.8f),
                Uv(SetTex(Std("pallet", s.Pallet, 0.82f), "crate_wood"), 1.4f, 1.4f),
                Uv(SetTex(Std("pallet_dark", s.PalletDark, 0.85f), "crate_wood"), 1.4f, 1.4f),
                Uv(SetTex(Std("wood_floor", s.WoodFloor, 0.8f), "wood_planks"), 0.6f, 0.6f),
                Std("metal", new Color(0.56f, 0.59f, 0.62f), 0.4f, 0.7f),
                Std("metal_dark", s.Iron, 0.5f, 0.55f),
                Std("rubber", s.Rubber, 0.9f),
                Std("yellow", s.Post, 0.5f, 0.1f),
                Std("black", s.Black, 0.65f),
                Std("red_paint", s.FireBox, 0.45f, 0.25f),
                Std("glass_small", new Color(0.55f, 0.68f, 0.78f), 0.1f, 0.3f),
                Uv(SetTex(Std("shutter", s.Shutter, 0.5f, 0.35f), "metal_painted"), 0.5f, 0.5f),
                Uv(SetTex(Std("diamond", s.RampPlate, 0.42f, 0.6f), "diamond_plate", "diamond_plate_n", s.RampBump),
                    s.RampTile, s.RampTile),
                // the ramps' side plates and, over a start's mouth and on the floor, the river gauge boards (the Godot game's
                // safety stripes); geometry UVs are in metres, the 1024 x 256 texture covers 4 m x 1 m (square texels)
                Uv(SetTex(Std("ramp_side", s.RampSide, 0.6f, 0.05f), s.RampSidePicture), 1f / s.RampSideTile.x, 1f / s.RampSideTile.y),
                Uv(SetTex(Std("hazard", new Color(1f, 1f, 1f), 0.6f, 0.05f), "hazard_stripes"), 0.25f, 1f),
                // (the same for a box: MapKit.Box, as Godot's, shows a picture the wrong way round on its sides, and the boards
                // have numbers)
                Uv(SetTex(Std("hazard_box", new Color(1f, 1f, 1f), 0.6f, 0.05f), "hazard_stripes"), -0.25f, 1f),
                Hatch(s),
                Way(),
                Decals(),
                Std("pipe_red", s.Pipe, 0.45f, 0.3f),
                Std("conduit", new Color(0.62f, 0.64f, 0.66f), 0.45f, 0.6f),
                Std("elec_box", new Color(0.7f, 0.72f, 0.7f), 0.55f, 0.3f),
                Emissive("lamp_warm", new Color(1.0f, 0.92f, 0.75f), 3.0f),
                Std("line_paint", s.FloorLine, 0.6f),
                Signs(),
                Unshaded(Std("void", new Color(0.1f, 0.11f, 0.13f), 1.0f)),
                // top of the walls, only seen by the top-down minimap camera (white outline)
                Unshaded(Std("white_cap", new Color(0.96f, 0.97f, 0.98f), 0.9f)),
                Std("tank", new Color(0.8f, 0.83f, 0.86f), 0.3f, 0.75f),
                Std("fork_body", s.Forklift, 0.5f, 0.2f),
                new MapMaterialDef
                {
                    Key = "barrier", Class = "ShaderMaterial", Shader = "barrier_wall", Tint = s.GateCurtain,
                    Amount = s.GateCurtainAmount, Drift = s.GateDrift,
                },
                new MapMaterialDef
                {
                    Key = "barrier_floor", Class = "ShaderMaterial", Shader = "barrier_floor", Tint = s.GateLine,
                    Amount = s.GateLineAmount,
                },
                BarrierFog(s),
            };
            var d = new Dictionary<string, MapMaterialDef>(StringComparer.Ordinal);
            foreach (MapMaterialDef m in list)
                d.Add(m.Key, m);
            return d;
        }

        /// A material's emission as WorldMap draws it: Godot's srgb_to_linear (its cubic) of emission x
        /// emission_energy_multiplier (the Compatibility renderer converts the product); zero when emission is off.
        public static Vector3 EmissionLinear(MapMaterialDef d) => d.EmissionEnabled
            ? MapLook.SrgbToLinear(new Vector3(d.Emission.r, d.Emission.g, d.Emission.b) * d.EmissionEnergy)
            : Vector3.zero;

        static MapMaterialDef BarrelPaint()
        {
            MapMaterialDef m = Std("barrel_paint", new Color(1f, 1f, 1f), 0.45f, 0.3f);
            m.VertexColorAsAlbedo = true;
            m.VertexColorIsSrgb = true;
            return m;
        }

        /// "underside of the roof sheets: faces away from the sun, so a little self-light keeps it a light warehouse
        /// grey instead of a dark lid"
        static MapMaterialDef Roof(MapStyle s)
        {
            // (our own is glass: the row's picture of the sky by its own light, one texture where the sheets have two and three lights. The
            // roof's UVs are half its metres, counted from the hall's middle: each truss stands under a sheet of the picture's white metal)
            if (s.RoofPicture != null)
                return Unshaded(Uv(SetTex(Std("roof", s.RoofLight, 1f), s.RoofPicture), 2f / ROOF_ALONG, 2f / ROOF_UP));
            MapMaterialDef m = SetTex(Std("roof", s.Roof, 0.6f, 0.1f), "metal_painted", "corrugated_n", 1f);
            m.EmissionEnabled = true;
            m.Emission = s.RoofGlow;
            m.EmissionEnergy = 1f;
            return m;
        }

        /// How many metres along the hall and up the slope one picture of the glass roof goes.
        public const float ROOF_ALONG = 24f, ROOF_UP = 12f;

        /// How many wall bays one picture of what lies outside goes along (MapKit moves each bay's windows on along it), and
        /// where it hangs: from a little under the panes to a little over them (6.1 to 7.7 m, the UVs' V being 1 - the height).
        public const int WINDOW_BAYS = 3;

        /// The wall bays' windows: the row's picture as it is painted, by its own daylight (no lamp and no sun lights it), or the
        /// Godot game's white glow.
        static MapMaterialDef Window(MapStyle s) => s.WindowPicture == null
            ? Emissive("window", new Color(0.86f, 0.93f, 1.0f), 1.7f)
            : Unshaded(Uv(SetTex(Std("window", s.WindowLight, 1f), s.WindowPicture),
                (float)(1.0 / (MapBuilder.BAY * WINDOW_BAYS)), 1f / 1.6f, 0f, 6.7f / 1.6f));

        static MapMaterialDef Hatch(MapStyle s)
        {
            MapMaterialDef m = SetTex(Std("hatch", new Color(1f, 1f, 1f), 0.7f), "floor_hatch");
            m.Transparency = 1;
            m.DepthDrawMode = 2;
            m.CullMode = 0;
            // the picture is two, side by side: the frame, and the hall's number, which takes its paint from its vertices (as what is
            // painted on the ramps does: MapBuilder.RampPaint)
            m = Uv(m, s.HatchPart.x, s.HatchPart.y);
            m.VertexColorAsAlbedo = s.MarksArePainted;
            return m;
        }

        /// The lower part of the walls. In our own hall its two ends have two colours, so the paint comes with each bay (its placement's
        /// colour, as a container's: MapBuilder.WallRun): one material and one draw call for both.
        static MapMaterialDef WallLower(MapStyle s)
        {
            MapMaterialDef m = Uv(SetTex(Std("wall_lower", s.MarksArePainted ? Color.white : s.WallLower, 0.68f, 0.05f), "wall_grime"),
                1f / 6f, 1f / 9f, 0.5f, 8f / 9f);
            m.VertexColorAsAlbedo = s.MarksArePainted;
            return m;
        }

        /// The ways painted on the floor (MapBuilder.Ways; this game's own). See-through where the paint is worn off, and drawn before
        /// everything else that is: the dark round the boxes' and the fighters' feet lies on the paint (UNDER_THE_SHADE_QUEUE).
        static MapMaterialDef Way()
        {
            MapMaterialDef m = SetTex(Std(WAY, new Color(1f, 1f, 1f), 0.7f), "floor_way");
            m.Transparency = 1;
            m.DepthDrawMode = 2;
            return m;
        }

        public const string WAY = "way";

        /// "contact shadows, oil stains, grime, tyre marks (floor_decals atlas); vertex alpha = strength. Black stays
        /// black under any light: no specular."
        static MapMaterialDef Decals()
        {
            MapMaterialDef m = SetTex(Std("decals", new Color(1f, 1f, 1f), 1.0f), "floor_decals");
            m.Specular = 0f;
            m.Transparency = 1;
            m.DepthDrawMode = 2;
            m.VertexColorAsAlbedo = true;
            m.DisableReceiveShadows = true;
            return m;
        }

        static MapMaterialDef Signs()
        {
            MapMaterialDef m = SetTex(Std("signs", new Color(1f, 1f, 1f), 0.55f), "signs");
            m.Transparency = 2;
            m.AlphaScissor = 0.5f;
            return m;
        }

        static MapMaterialDef Unshaded(MapMaterialDef m)
        {
            m.ShadingMode = 0;
            return m;
        }

        static MapMaterialDef Slanted(MapMaterialDef m)
        {
            m.Slanted = true;
            return m;
        }

        /// A plain StandardMaterial3D (not _std: Godot's default specular 0.5 and filter): the air inside a closed start.
        static MapMaterialDef BarrierFog(MapStyle s) => new MapMaterialDef
        {
            Key = "barrier_fog", ShadingMode = 0, Transparency = 1, Albedo = s.GateAir,
            CullMode = 2, DepthDrawMode = 2, DisableReceiveShadows = true,
        };

        // ---------------------------------------------------------------- the barrier shaders' maths (WorldBarrier.shader's twin)

        /// map_kit.gd _barrier_shader's fragment, the floor strip's (`floorStrip`) or the wall's, for Godot's UV at shader time
        /// `time`, in the colours and strengths of the current map's row (MapStyle's Gate...): the linear scene colour
        /// WorldBarrier.shader gives the fog and the tone, its ALBEDO (sRGB on Godot's Compatibility renderer, the game's) made
        /// linear with the renderer's srgb_to_linear (MapLook.SrgbToLinear). Tests/Game/World/ZoneWallTests.cs checks it, with
        /// Godot's own row, against Godot's frame (Goldens/World/zone_dump.json); keep the two the same.
        public static Vector3 BarrierColor(bool floorStrip, Vector2 uv, float time)
        {
            MapMaterialDef d = Def(floorStrip ? "barrier_floor" : "barrier");
            Vector3 tint = new Vector3(d.Tint.r, d.Tint.g, d.Tint.b), albedo;
            Vector4 amount = d.Amount;
            if (floorStrip)
            {
                float edge = Smooth(0f, 0.35f, uv.y) * Smooth(1f, 0.65f, uv.y);
                float pulse = 1f - amount.z + amount.z * Mathf.Sin(time * 5f);
                albedo = tint * ((amount.x + amount.y * edge) * pulse);
            }
            else
            {
                // UV.y = 0 at the floor, 1 at the top of the barrier
                float h = uv.y;
                float bands = 0.5f + 0.5f * Mathf.Sin(h * 40f - time * 3f);
                float grid = Smooth(0.85f, 1f, Mathf.Sin(uv.x * 120f) * 0.5f + 0.5f) * 0.35f;
                float drift = 0.5f + 0.5f * Mathf.Sin(uv.x * 7f + time * 0.6f + 2f * Mathf.Sin(h * 4f - time * 0.37f));
                float foot = Mathf.Exp(-h * 6f);
                float k = (amount.x + amount.y * bands + amount.z * grid + d.Drift * drift) * Smooth(1f, 0.55f, h) + amount.w * foot;
                albedo = tint * k;
            }
            return new Vector3(MapLook.SrgbToLinear(albedo.x), MapLook.SrgbToLinear(albedo.y), MapLook.SrgbToLinear(albedo.z));
        }

        static float Smooth(float edge0, float edge1, float x) => ZoneWall.GodotSmoothstep(edge0, edge1, x);
    }
}
