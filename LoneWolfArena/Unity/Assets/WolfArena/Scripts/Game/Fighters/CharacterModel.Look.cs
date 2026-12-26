// Chars lane: what a fighter looks like (scripts/character_model.gd: apply_bundle's meshes, _fix_materials, the ENEMY
// OUTLINE, set_glow; scripts/bundle_body.gd: a bundle's own body). One SkinnedMeshRenderer per model ("Body", on the
// rig): a bundle of character.glb wears its shown pieces baked into one mesh on the GLB's one skin (Look: made once per
// bundle and shared by every model wearing it; one submesh per material, then the enemy outline's hull) and shows the
// pictures of those pieces (PicturePrefix: loaded when they are first worn), a bundle with a body of its own wears that
// body's mesh (assets/character/meshy, BundleBody: loaded once, shared, let go with the last model wearing it). The
// surfaces' materials (Character.shader) are _fix_materials' (rim 0.25 / tint 0.6, a roughness
// under 0.35 made 0.55, the hair's HAIR_SPECULAR, the ROOKIE tee's TEE_GROW_M and TEE_CLOTH; MASK and BLEND made alpha scissor 0.45
// and two-sided) or the body's own (no rim; its ORM, normal and glow maps), one set per look and state (outlined, glow)
// shared by every model in it. In a match one's own side has an edge light in its colour (Side, EdgeCover: Unity only).
// Outlined (CharacterModel.Line.cs says when), every surface writes OUTLINE_STENCIL and the skin and outfit
// surfaces (outline_mesh_ok, opaque) are drawn again with the one shared outline material (CharacterOutline.shader,
// OUTLINE_COLOR). The glow (set_glow: graphics MEDIUM and up) lights a body's glow map, loaded
// the first time it is lit; in a match weaker and only near, alike for all (MATCH_GLOW, GLOW_OFF_M: Unity only).
// A far fighter's simpler meshes: CharacterModel.Detail.cs.
// Not ported: the wolf's skins (_apply_skins: his textures on his pieces of character.glb, only worn when NIGHT ALPHA's
// body cannot load or while BodiesEnabled is false, which only the tests do); the see-through of player.gd _update_fade
// (GeometryInstance3D.transparency, which the game's Compatibility renderer ignores: the Godot game draws its own body
// opaque).
using System;
using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;
using WolfArena.Game.World;

namespace WolfArena.Game
{
    /// <summary>Whose side a fighter is on, as the player sees it: nobody has said (the lobby, the shop), his own (himself
    /// and his team), the other.</summary>
    public enum FighterSide { None, Own, Enemy }

    public sealed partial class CharacterModel
    {
        public const float RIM = 0.25f;                 // _fix_materials: rim (rim_enabled)
        public const float RIM_TINT = 0.6f;
        public const float TEE_GROW_M = 0.006f;         // the ROOKIE tee's grow

        /// <summary>The ROOKIE tee's cloth (sRGB), Unity only: an off-white from MEDIUM up, which keeps its folds under the lobby's lamp
        /// as the GLB's near-white did not, and white on LOW, which shows the same light darker. Its folds, seams and stripe are a
        /// picture of our own (TEE_PICTURE: tools/character/cloth_pictures.py); the GLB gives it a colour alone.</summary>
        public static readonly Color TEE_CLOTH = new Color(0xD9 / 255f, 0xD6 / 255f, 0xCC / 255f), TEE_CLOTH_LOW = new Color(1f, 1f, 0.97f);
        public const string TEE_PICTURE = "default_Top";

        // The edge light of a match (Character.shader CharacterEdge), on one's own side alone: its colour (sRGB: teal), how much of
        // a fighter's rim it takes near and far, and from where to where it grows (m).
        public static readonly Color EDGE_OWN = new Color(0x0F / 255f, 0xA6 / 255f, 0x9B / 255f);
        public const float EDGE_NEAR = 0.08f, EDGE_FAR = 0.6f;
        public const float EDGE_FROM_M = 5f, EDGE_TO_M = 25f;

        /// <summary>The darkest that anything on a fighter is painted (linear): of a darker paint half its own steps are left above it
        /// (Character.shader; Unity only).</summary>
        public static readonly Vector3 DARKEST = new Vector3(0.018f, 0.020f, 0.022f);
        public static Vector3 Cloth(Vector3 paint) => Vector3.Max(paint, paint * 0.5f + DARKEST);

        /// <summary>The light in a look's clothes in a match: this part of what it is in the lobby, and nothing this far off (m).
        /// The same for every look and for both sides, and under the edge light: nobody is easier or harder to see for what he
        /// wears.</summary>
        public const float MATCH_GLOW = 0.4f, GLOW_OFF_M = 40f;
        /// <summary>OUTLINE_SKIP: meshes that never carry the hull (they still write the stencil).</summary>
        public static readonly string[] OutlineSkip = { "Eyes", "Eyebrows", "Eyelashes", "Hair", "Teeth", "Tongue" };

        /// <summary>BundleBody.PREFIX: the name of a body's mesh is this and its key.</summary>
        public const string BodyPrefix = "Char_";
        /// <summary>BundleBody.DIR: the bodies, their maps and their manifest (Resources).</summary>
        public const string BodyDir = "Art/character/meshy/";
        /// <summary>
        /// The pictures of character.glb's materials (Resources), files of their own as Godot's import writes them: the
        /// material M_Skin_Body shows character_skin_body. The GLB here has none inside (Editor/Import/CharacterPictures.cs),
        /// so only what somebody wears is in memory.
        /// </summary>
        public const string PicturePrefix = "Art/character/character_";

        /// <summary>
        /// BundleBody.enabled: false, every outfit wears its pieces of character.glb, one with a body of its own
        /// too (the tests' switch: tests/bundle_unit.gd measures NIGHT ALPHA so, tests/perf_bodies.gd plays TODAY
        /// so; the game never turns it off). A model takes it at its next ApplyBundle.
        /// </summary>
        public static bool BodiesEnabled { get; set; } = true;

        /// <summary>BundleBody.key_of: the body an outfit wears ("" = none: its pieces of character.glb; also while
        /// BodiesEnabled is false).</summary>
        public static string BodyOf(string bundleId) => BodiesEnabled ? CharacterBundles.Body(bundleId) : "";

        public const string SurfaceShader = "Character";
        public const string OutlineShader = "CharacterOutline";

        // a surface's rule group (_fix_materials by the mesh's name)
        const int GroupAny = 0, GroupHair = 1, GroupTee = 2;

        // ------------------------------------------------------------------ shared by every model

        static Shader surfaceShader;
        static Material outlineMaterial;
        static readonly Dictionary<string, Look> outfitLooks = new Dictionary<string, Look>(StringComparer.Ordinal);
        static readonly Dictionary<string, Look> bodyLooks = new Dictionary<string, Look>(StringComparer.Ordinal);
        static GDict bodyManifest;
        static bool bodyManifestLoaded;

        /// <summary>What a model wears: one mesh on the rig's bones and its materials, shared by every model wearing it.</summary>
        sealed class Look
        {
            public string Key;                          // the bundle's id (an outfit of character.glb) or the body's key
            public bool IsBody;
            public Mesh Mesh;
            public string[] Bones;                      // the skin's joints by name, in its order
            public string RootBone;
            public readonly List<string> Pieces = new List<string>();     // the meshes shown (glTF node names)
            public int Surfaces;                        // the submeshes drawn with the look's own materials
            public bool Hull;                           // outlined, the skin and outfit drawn again (an outfit: its last submesh)
            public Material[] Sources;                  // an outfit's surfaces: the GLB's materials
            public int[] Groups;
            public bool Tee;                            // it shows the ROOKIE tee: another set of materials on LOW (TEE_CLOTH_LOW)
            public readonly Material[][] Sets = new Material[8][];         // by side (FighterSide; 3: an enemy with the line) x 2, glowing + 1
            // a body's material, as Godot imports its GLB
            public Color Color = Color.white;
            public Texture2D Albedo, Normal, Orm, Glow;
            public float Roughness = 1f, Metallic, NormalScale = 1f, GlowEnergy = 1f;
            public bool DoubleSided;
            public string GlowMap;                      // its glow map's Resources path, null without one
            public LookGlow Light;                      // the light of one of our own looks: its map is grey (null: the map has the colours)
            public int Wearers;
            // its simpler meshes for a far fighter (CharacterModel.Detail.cs), and how far off each is (m)
            public Mesh[] Far;
            public float[] FarEdges;
            public string Path;                         // a body's GLB (Resources)
            public readonly List<Part> Parts = new List<Part>();        // an outfit's pieces in its mesh
        }

        // ------------------------------------------------------------------ this model

        SkinnedMeshRenderer body;
        Look look;
        Look bodyLook;              // bundle_body: the body worn (null: the model wears an outfit of character.glb)
        bool glow;

        /// <summary>Whose side he is on (SetOutline): the edge light on one's own, the line round the other's (Outlined).</summary>
        public FighterSide Side { get; private set; }

        /// <summary>Whether the outfit's glow is lit (set_glow).</summary>
        public bool Glowing => glow;

        /// <summary>The one renderer that draws the model's body and outfit (null before setup).</summary>
        public SkinnedMeshRenderer BodyRenderer => body;

        /// <summary>BundleBody.key: the body worn ("" = none: an outfit of character.glb).</summary>
        public string BodyKey => bodyLook != null ? bodyLook.Key : "";

        /// <summary>The meshes the model shows, by their glTF node names (a body's: Char_ and its key).</summary>
        public IReadOnlyList<string> Worn => look != null ? look.Pieces : (IReadOnlyList<string>)Array.Empty<string>();

        // the renderer, on the rig: its bones come with each look
        void MakeBody()
        {
            var go = new GameObject("Body") { layer = Layers.Actors };
            go.transform.SetParent(rootScene, false);
            body = go.AddComponent<SkinnedMeshRenderer>();
            // a box round every pose (prone, a jump's tuck) instead of per-frame bounds from the bones: a cheap cull
            body.updateWhenOffscreen = false;
            body.skinnedMotionVectors = false;
            body.shadowCastingMode = ShadowCastingMode.On;
            body.lightProbeUsage = LightProbeUsage.Off;
            body.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderers.Add(body);
        }

        // apply_bundle()'s meshes: the look on the renderer, its bones found on the rig by name
        void Wear(Look worn)
        {
            look = worn;
            var bones = new Transform[worn.Bones.Length];
            for (int i = 0; i < bones.Length; i++)
                bones[i] = Bone(worn.Bones[i]);
            body.sharedMesh = worn.Mesh;
            body.bones = bones;
            Transform root = (worn.RootBone != null ? Bone(worn.RootBone) : null) ?? (bones.Length > 0 ? bones[0] : rootScene);
            body.rootBone = root;
            poseBox = PoseBox(root);
            body.localBounds = poseBox;
            Detail = 0;
            if (DetailEnabled && AnotherFighters() && !HasFar(worn))
                MakeFar(worn);                                          // (with the model, while the match loads: not at its first far frame)
            ApplyMaterials();
            body.enabled = Visible;
        }

        void ApplyMaterials()
        {
            if (body == null || look == null)
                return;
            if (Side == FighterSide.Enemy)
                MaterialsOf(look, Side, !line, glow);                   // (his other set is made now: not in the fight, when the line goes or comes)
            body.sharedMaterials = MaterialsOf(look, Side, line, glow);
        }

        /// <summary>
        /// set_outline(on): whether he is on the other side (arena.gd apply_outlines). A match tells every fighter, so off means
        /// one's own side here: the edge light is on. An enemy may carry the line (LineNow): then every surface writes the
        /// stencil, and the skin and the outfit carry the hull (the gun and the kit stay plain).
        /// </summary>
        public void SetOutline(bool on)
        {
            FighterSide side = on ? FighterSide.Enemy : FighterSide.Own;
            if (side == Side)
                return;
            Side = side;
            line = LineNow();
            ApplyMaterials();
        }

        /// <summary>
        /// How much of a point of a fighter the edge light takes (Character.shader CharacterEdge's twin): `facing` is how
        /// straight its surface looks at the camera (1: at it, 0: his silhouette), `up` how far it looks up (-1 .. 1),
        /// `distance` the metres to the camera.
        /// </summary>
        public static float EdgeCover(float facing, float up, float distance)
        {
            float away = Mathf.Clamp01((distance - EDGE_FROM_M) / (EDGE_TO_M - EDGE_FROM_M));
            float rim = Mathf.Pow(Mathf.Max(1f - Mathf.Clamp01(facing), 0.001f), Mathf.Lerp(3f, 1.2f, away));
            return rim * Mathf.Lerp(EDGE_NEAR, EDGE_FAR, away) * (0.7f + 0.3f * up);
        }

        /// <summary>set_glow(on): the outfit's glow (a body's glow map) lit or put out (graphics MEDIUM and up).</summary>
        public void SetGlow(bool on)
        {
            glow = on;
            ApplyMaterials();
        }

        /// <summary>glow_wanted(): whether outfits glow at the graphics level: off on LOW.</summary>
        public static bool GlowWanted() => Player.Setting("graphics", 1.0) >= 1.0;

        /// <summary>outline_mesh_ok(): a mesh of the fighter's outer silhouette (skin, outfit, a body) that may carry the hull.</summary>
        public static bool OutlineMeshOk(string mesh)
        {
            foreach (string k in OutlineSkip)
                if (mesh.StartsWith(k, StringComparison.Ordinal))
                    return false;
            return mesh.StartsWith("Body_", StringComparison.Ordinal) || mesh.StartsWith("Outfit_", StringComparison.Ordinal)
                || mesh.StartsWith(BodyPrefix, StringComparison.Ordinal);
        }

        /// <summary>outline_material(): the one hull material of every enemy.</summary>
        public static Material OutlineMaterial()
        {
            if (outlineMaterial == null)
            {
                outlineMaterial = new Material(MapMaterials.LoadShader(OutlineShader)) { name = "Character Outline" };
                outlineMaterial.SetFloat("_WidthPx", OUTLINE_PX);
                outlineMaterial.SetFloat("_WidthLowPx", OUTLINE_LOW_PX);
                outlineMaterial.SetFloat("_GrowM", 0f);
                outlineMaterial.SetVector("_Color", OUTLINE_COLOR);
                outlineMaterial.renderQueue = OUTLINE_QUEUE;
            }
            return outlineMaterial;
        }

        // a look's materials in a state, made once (the hull's last: an outfit's hull submesh, or a body's one surface
        // drawn again)
        static Material[] MaterialsOf(Look l, FighterSide side, bool outlined, bool glow)
        {
            bool hull = outlined && l.Hull;
            bool lit = glow && (l.GlowMap != null || l.Tee);
            int k = ((int)side + (outlined ? 1 : 0)) * 2 + (lit ? 1 : 0);
            if (Alive(l.Sets[k]))
                return l.Sets[k];
            var set = new Material[l.Surfaces + (hull ? 1 : 0)];
            for (int s = 0; s < l.Surfaces; s++)
            {
                set[s] = l.IsBody ? BodyMaterial(l, side, outlined, lit) : SurfaceMaterial(l.Sources[s], l.Groups[s], outlined, lit);
                SetEdge(set[s], side);
            }
            if (hull)
                set[l.Surfaces] = OutlineMaterial();
            l.Sets[k] = set;
            return set;
        }

        // the edge light on a surface: one's own side's; an enemy has none (the line is all that marks him), nor has a man in the lobby
        static void SetEdge(Material m, FighterSide side)
        {
            bool own = side == FighterSide.Own;
            Vector3 c = own ? MapLook.SrgbToLinear(new Vector3(EDGE_OWN.r, EDGE_OWN.g, EDGE_OWN.b)) : Vector3.zero;
            m.SetVector("_Edge", new Vector4(c.x, c.y, c.z, own ? 1f : 0f));
            m.SetVector("_EdgeShape", new Vector4(EDGE_NEAR, EDGE_FAR, EDGE_FROM_M, 1f / (EDGE_TO_M - EDGE_FROM_M)));
        }

        // a set made before whose materials are all there (a test's teardown may have destroyed one)
        static bool Alive(Material[] set)
        {
            if (set == null)
                return false;
            foreach (Material m in set)
                if (m == null)
                    return false;
            return true;
        }

        static Material NewSurface(string name, bool outlined)
        {
            if (surfaceShader == null)
                surfaceShader = MapMaterials.LoadShader(SurfaceShader);
            var m = new Material(surfaceShader) { name = name };
            // _stencil(): an outlined fighter's surfaces mark its silhouette
            m.SetFloat("_StencilPass", (float)(outlined ? StencilOp.Replace : StencilOp.Keep));
            return m;
        }

        // _fix_materials on a surface of character.glb: the GLB's material as Godot imports it (albedo colour sRGB, its
        // texture, normal map, roughness, metallic, two-sided as the glTF says), MASK and BLEND made alpha scissor 0.45
        // and two-sided, the rim, a roughness under 0.35 made 0.55, the hair's sheen, the tee's grow and its cloth (`lit`: MEDIUM and up)
        static Material SurfaceMaterial(Material src, int group, bool outlined, bool lit)
        {
            Material m = NewSurface((src != null ? src.name : "surface") + (outlined ? " (outlined)" : ""), outlined);
            float roughness = 1f, metallic = 0f, normalScale = 1f;
            Texture2D normal = null;
            bool scissor = false, twoSided = false;
            Vector4 color = Vector4.one;
            if (src != null)
            {
                // glTFast stores the glTF factor's sRGB (baseColorLinear.gamma): Godot's albedo_color (linear_to_srgb)
                if (src.HasProperty("baseColorFactor"))
                    color = src.GetVector("baseColorFactor");
                if (Picture(src) is Texture2D albedo)
                    m.SetTexture("_BaseMap", albedo);
                if (src.HasProperty("normalTexture"))
                    normal = src.GetTexture("normalTexture") as Texture2D;
                if (normal != null && src.HasProperty("normalTexture_scale"))
                    normalScale = src.GetFloat("normalTexture_scale");
                if (src.HasProperty("metallicFactor"))
                    metallic = src.GetFloat("metallicFactor");
                if (src.HasProperty("roughnessFactor"))
                    roughness = src.GetFloat("roughnessFactor");
                scissor = Scissored(src);
                twoSided = TwoSided(src);
            }
            if (group == GroupTee)
                color = lit ? TEE_CLOTH : TEE_CLOTH_LOW;
            m.SetVector("_BaseColor", color);
            m.SetFloat("_BumpScale", normal != null ? normalScale : 0f);
            if (normal != null)
                m.SetTexture("_BumpMap", normal);
            // (GDScript compares the float roughness as a double: 0.35 stored as a float is below 0.35)
            if ((double)roughness < 0.35)
                roughness = 0.55f;
            float specular = 0.5f;
            if (group == GroupHair)
            {
                specular = HAIR_SPECULAR;
                roughness = Math.Max(roughness, 0.75f);
            }
            m.SetFloat("_Roughness", roughness);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Specular", specular);
            m.SetFloat("_Rim", RIM);
            m.SetFloat("_RimTint", RIM_TINT);
            m.SetFloat("_Grow", group == GroupTee ? TEE_GROW_M : 0f);
            SetScissor(m, scissor, 0.45f);
            m.SetFloat("_Cull", (float)(scissor || twoSided ? CullMode.Off : CullMode.Back));
            return m;
        }

        // the picture of a material of character.glb, null for one that has only a colour (Resources takes a name in any case)
        static Texture2D Picture(Material src) => src.name.StartsWith("M_", StringComparison.Ordinal)
            ? Resources.Load<Texture2D>(PicturePrefix + src.name.Substring(2)) : null;

        // a body's material: its GLB's as Godot imports it (no _fix_materials), the glow map lit or not
        static Material BodyMaterial(Look l, FighterSide side, bool outlined, bool lit)
        {
            Material m = NewSurface("M_" + BodyPrefix + l.Key + (outlined ? " (outlined)" : "") + (lit ? " (glow)" : ""), outlined);
            m.SetVector("_BaseColor", new Vector4(l.Color.r, l.Color.g, l.Color.b, l.Color.a));
            if (l.Albedo != null)
                m.SetTexture("_BaseMap", l.Albedo);
            m.SetFloat("_BumpScale", l.Normal != null ? l.NormalScale : 0f);
            if (l.Normal != null)
                m.SetTexture("_BumpMap", l.Normal);
            if (l.Orm != null)
                m.SetTexture("_OrmMap", l.Orm);
            m.SetFloat("_Roughness", l.Roughness);
            m.SetFloat("_Metallic", l.Metallic);
            m.SetFloat("_Specular", 0.5f);
            m.SetFloat("_Rim", 0f);
            m.SetFloat("_Grow", 0f);
            if (lit)
            {
                // BundleBody.set_glow: the map loaded while lit; emission WHITE x the map x the entry's energy
                if (l.Glow == null)
                    l.Glow = Resources.Load<Texture2D>(l.GlowMap);
                if (l.Glow != null)
                {
                    bool match = side != FighterSide.None;
                    m.SetTexture("_EmissionMap", l.Glow);
                    m.SetFloat("_EmissionEnergy", l.GlowEnergy * (match ? MATCH_GLOW : 1f));
                    if (l.Light != null)
                        m.SetVector("_EmissionTint", new Vector4(l.Light.Color.r, l.Light.Color.g, l.Light.Color.b, 1f));
                    m.SetVector("_EmissionBand", new Vector4(l.Light?.Bands ?? 0f, l.Light?.Speed ?? 0f, l.Light?.Depth ?? 0f,
                        match ? 8f / GLOW_OFF_M : 0f));
                }
            }
            SetScissor(m, false, 0.5f);
            m.SetFloat("_Cull", (float)(l.DoubleSided ? CullMode.Off : CullMode.Back));
            return m;
        }

        static void SetScissor(Material m, bool on, float threshold)
        {
            MapMaterials.SetCutOut(m, on, threshold);
            m.renderQueue = on ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry;
            m.SetOverrideTag("RenderType", on ? "TransparentCutout" : "Opaque");
        }

        // transparency != TRANSPARENCY_DISABLED in Godot's import: the glTF's MASK or BLEND
        static bool Scissored(Material src) =>
            src != null && (src.IsKeywordEnabled("_ALPHATEST_ON") || src.renderQueue == (int)RenderQueue.AlphaTest
                || src.renderQueue >= (int)RenderQueue.Transparent);

        // the glTF's doubleSided: glTFast's URP material culls nothing (_Cull 0; it marks every material doubleSidedGI)
        static bool TwoSided(Material src) => src != null && src.HasProperty("_Cull") && src.GetFloat("_Cull") == 0f;

        // ------------------------------------------------------------------ the outfits of character.glb

        // A bundle's look: the pieces it shows (every body mesh, no outfit mesh, then the bundle's meshes on and the body
        // parts it encloses off) baked into one mesh on the GLB's skin, a submesh per material (and rule group), the hull
        // of the skin and outfit last.
        static Look OutfitLook(string bundleId)
        {
            if (outfitLooks.TryGetValue(bundleId, out Look l) && l.Mesh != null)
                return l;
            GameObject src = Glb();
            BundleDef def = Def(bundleId) ?? Def(BundleIds[0]);
            l = new Look { Key = bundleId };
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var perVertex = new List<byte>();
            var weights = new List<BoneWeight1>();
            var boneNames = new List<string>();
            var bindposes = new List<Matrix4x4>();
            var boneIndex = new Dictionary<string, int>(StringComparer.Ordinal);
            var sources = new List<Material>();
            var groups = new List<int>();
            var surfaces = new List<List<int>>();
            var hull = new List<int>();
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var tri = new List<int>();
            var remap = new List<int>();
            foreach (SkinnedMeshRenderer piece in src.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Mesh mesh = piece.sharedMesh;
                string name = PieceName(piece.transform, src.transform);
                if (mesh == null || !Shown(name, def))
                    continue;
                mesh.GetVertices(v);
                int count = v.Count;
                NativeArray<byte> bpv = mesh.GetBonesPerVertex();
                NativeArray<BoneWeight1> bw = mesh.GetAllBoneWeights();
                if (count == 0 || bpv.Length != count)
                    continue;
                // its joints on the one skin (by name: character.glb's meshes share one)
                Transform[] pieceBones = piece.bones;
                Matrix4x4[] pieceBinds = mesh.bindposes;
                remap.Clear();
                for (int b = 0; b < pieceBones.Length; b++)
                {
                    string bone = pieceBones[b] != null ? pieceBones[b].name : "";
                    if (!boneIndex.TryGetValue(bone, out int u))
                    {
                        u = boneNames.Count;
                        boneIndex.Add(bone, u);
                        boneNames.Add(bone);
                        bindposes.Add(b < pieceBinds.Length ? pieceBinds[b] : Matrix4x4.identity);
                    }
                    remap.Add(u);
                }
                if (l.RootBone == null && piece.rootBone != null)
                    l.RootBone = piece.rootBone.name;
                int baseVertex = vertices.Count;
                vertices.AddRange(v);
                mesh.GetNormals(n);
                for (int i = 0; i < count; i++)
                    normals.Add(i < n.Count ? n[i] : Vector3.up);
                mesh.GetUVs(0, uv);
                for (int i = 0; i < count; i++)
                    uvs.Add(i < uv.Count ? uv[i] : Vector2.zero);
                for (int i = 0; i < count; i++)
                    perVertex.Add(bpv[i]);
                for (int i = 0; i < bw.Length; i++)
                {
                    BoneWeight1 w = bw[i];
                    w.boneIndex = w.boneIndex < remap.Count ? remap[w.boneIndex] : 0;
                    weights.Add(w);
                }
                l.Pieces.Add(name);
                int group = name.StartsWith("Hair", StringComparison.Ordinal) ? GroupHair
                    : name.StartsWith("Outfit_default_Top", StringComparison.Ordinal) ? GroupTee : GroupAny;
                bool hullOk = OutlineMeshOk(name);
                Material[] mats = piece.sharedMaterials;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    if (mesh.GetTopology(s) != MeshTopology.Triangles)
                        continue;
                    Material m = s < mats.Length ? mats[s] : null;
                    int k = 0;
                    while (k < sources.Count && !(sources[k] == m && groups[k] == group))
                        k++;
                    if (k == sources.Count)
                    {
                        sources.Add(m);
                        groups.Add(group);
                        surfaces.Add(new List<int>());
                    }
                    mesh.GetIndices(tri, s, true);
                    for (int i = 0; i < tri.Count; i++)
                        tri[i] += baseVertex;
                    surfaces[k].AddRange(tri);
                    bool inHull = hullOk && !Scissored(m);
                    if (inHull)
                        hull.AddRange(tri);
                    l.Parts.Add(new Part { Name = piece.name, Mesh = mesh, Submesh = s, BaseVertex = baseVertex, Surface = k, Hull = inHull });
                }
            }
            var combined = new Mesh { name = "Character " + bundleId };
            combined.indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            combined.SetVertices(vertices);
            combined.SetNormals(normals);
            combined.SetUVs(0, uvs);
            using (var pv = new NativeArray<byte>(perVertex.ToArray(), Allocator.Temp))
            using (var ws = new NativeArray<BoneWeight1>(weights.ToArray(), Allocator.Temp))
                combined.SetBoneWeights(pv, ws);
            combined.bindposes = bindposes.ToArray();
            combined.subMeshCount = surfaces.Count + (hull.Count > 0 ? 1 : 0);
            for (int s = 0; s < surfaces.Count; s++)
                combined.SetIndices(surfaces[s], MeshTopology.Triangles, s, false);
            if (hull.Count > 0)
                combined.SetIndices(hull, MeshTopology.Triangles, surfaces.Count, false);
            combined.RecalculateBounds();
            l.Mesh = combined;
            l.Bones = boneNames.ToArray();
            l.Surfaces = surfaces.Count;
            l.Hull = hull.Count > 0;
            l.Sources = sources.ToArray();
            l.Groups = groups.ToArray();
            l.Tee = groups.Contains(GroupTee);
            outfitLooks[bundleId] = l;
            return l;
        }

        // apply_bundle: whether a bundle shows a mesh of character.glb
        static bool Shown(string mesh, BundleDef def)
        {
            bool on = !mesh.StartsWith("Outfit_", StringComparison.Ordinal);
            if (def != null)
            {
                if (def.Meshes.Contains(mesh))
                    on = true;
                if (def.Hide.Contains(mesh))
                    on = false;
            }
            return on;
        }

        // The glTF mesh node a renderer of the GLB draws (a child of its Armature): the name Godot's meshes{} and the
        // manifest use.
        static string PieceName(Transform t, Transform root)
        {
            while (t.parent != null && t.parent != root && t.parent.name != "Armature")
                t = t.parent;
            return t.name;
        }

        // ------------------------------------------------------------------ the bodies (bundle_body.gd)

        // wear(): the body on the model (true), or, for "" or a body that cannot load, any body taken off (false: the
        // caller dresses it in character.glb's meshes)
        bool WearBody(string key)
        {
            if (bodyLook != null && key == bodyLook.Key)
                return true;
            Look worn = key.Length > 0 ? LoadBody(key) : null;
            TakeOffBody();
            if (worn == null)
                return false;
            worn.Wearers++;
            bodyLook = worn;
            SetupFit(worn);
            glow = GlowWanted();
            Wear(worn);
            return true;
        }

        // take_off(): the body and its fit go (its data with the last model wearing it)
        void TakeOffBody()
        {
            if (bodyLook == null)
                return;
            Look worn = bodyLook;
            bodyLook = null;
            fitOn = false;
            if (--worn.Wearers <= 0)
                ReleaseBody(worn);
        }

        // the weak cache's end: the body's materials and maps let go (the mesh stays with its GLB)
        static void ReleaseBody(Look l)
        {
            bodyLooks.Remove(l.Key);
            FreeMaterials(l);
            FreeFar(l);
            foreach (Texture2D t in new[] { l.Albedo, l.Normal, l.Orm, l.Glow })
                if (t != null)
                    Resources.UnloadAsset(t);
        }

        static void FreeMaterials(Look l)
        {
            for (int k = 0; k < l.Sets.Length; k++)
            {
                Material[] set = l.Sets[k];
                if (set == null)
                    continue;
                foreach (Material m in set)
                    if (m != null && m != outlineMaterial)
                        Free(m);
                l.Sets[k] = null;
            }
        }

        static void Free(UnityEngine.Object made)
        {
            if (Application.isPlaying)
                Destroy(made);
            else
                DestroyImmediate(made);
        }

        /// <summary>How many of character.glb's outfits are ready to wear now, each with its mesh, materials and pictures.</summary>
        public static int Outfits => outfitLooks.Count;

        /// <summary>
        /// The low-memory step's part (PhoneHost): the outfits of character.glb that no model wears now go, as a body does
        /// with the last model wearing it: each one's mesh, its simpler ones for a far fighter and its materials at once, its
        /// pictures with the next sweep (Resources.UnloadUnusedAssets). Godot keeps every outfit, inside the one GLB; here one
        /// stays from its first wearing until this. Worn again it is made again. Returns how many went.
        /// </summary>
        public static int ForgetOutfits()
        {
            var worn = new HashSet<Look>();
            foreach (CharacterModel m in FindObjectsByType<CharacterModel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (m.look != null)
                    worn.Add(m.look);
            var gone = new List<Look>();
            foreach (Look l in outfitLooks.Values)
                if (!worn.Contains(l))
                    gone.Add(l);
            foreach (Look l in gone)
            {
                outfitLooks.Remove(l.Key);
                FreeMaterials(l);
                FreeFar(l);
                if (l.Mesh != null)
                    Free(l.Mesh);
            }
            return gone.Count;
        }

        /// <summary>
        /// What wearing a bundle loads beside character.glb, as Resources names. A bundle with a body of its own: the body's
        /// GLB (BundleBody.glb_path), then the maps that Godot's GLB holds, and its glow map from MEDIUM up (GlowWanted; for one
        /// of our own looks the grey picture of the light in his clothes). One
        /// of character.glb's outfits: the pictures of the pieces it shows. Nothing for no bundle ("").
        /// </summary>
        public static List<string> WornFiles(string bundleId, int graphics)
        {
            var files = new List<string>();
            if (bundleId.Length == 0)
                return files;
            bundleId = BundleId(bundleId);
            GDict e = BodyEntry(BodyOf(bundleId));
            if (e == null || GV.Str(e.Get("file", "")).Length == 0)
            {
                BundleDef def = Def(bundleId) ?? Def(BundleIds[0]);
                foreach (string piece in pieces)
                {
                    if (!Shown(piece, def))
                        continue;
                    // the skin has two pictures and the hair one; every other piece's is named after it
                    if (piece == "Body_Head")
                        AddPicture("skin_head");
                    AddPicture(piece.StartsWith("Body_", StringComparison.Ordinal) ? "skin_body"
                        : piece.StartsWith("Hair_", StringComparison.Ordinal) ? "hair"
                        : piece.StartsWith("Outfit_", StringComparison.Ordinal) ? piece.Substring("Outfit_".Length) : GStr.ToLower(piece));
                }
                return files;
            }
            Add(e, "file");
            if (e.Get("textures") is GDict maps)
            {
                Add(maps, "albedo");
                Add(maps, "normal");
                Add(maps, "orm");
            }
            if (graphics >= 1 && e.Get("glow") is GDict g)
                Add(g, "file");
            else if (graphics >= 1 && Looks.GlowOf(GV.Str(e.Get("key", ""))) != null)
                files.Add(GlowPath(GV.Str(e.Get("key", ""))));
            return files;

            void AddPicture(string name)
            {
                if ((pictures.Contains(name) || name == TEE_PICTURE) && !files.Contains(PicturePrefix + name))
                    files.Add(PicturePrefix + name);
            }

            void Add(GDict from, string key)
            {
                string f = GV.Str(from.Get(key, ""));
                if (f.Length > 0)
                    files.Add(BodyDir + Path.GetFileNameWithoutExtension(f));
            }
        }

        /// <summary>BundleBody.manifest(): the bodies' manifest (null when it is missing or unreadable).</summary>
        static GDict BodyManifest()
        {
            if (!bodyManifestLoaded)
            {
                bodyManifestLoaded = true;
                var text = Resources.Load<TextAsset>(BodyDir + "manifest");
                if (text != null)
                    bodyManifest = GodotJson.ParseString(text.text) as GDict;
            }
            return bodyManifest;
        }

        /// <summary>BundleBody.entry(): a body's entry in the manifest (null for a key it does not list).</summary>
        static GDict BodyEntry(string key)
        {
            if (key.Length == 0 || !(BodyManifest()?.Get("characters") is List<object> list))
                return null;
            foreach (object o in list)
                if (o is GDict e && GV.Str(e.Get("key", "")) == key)
                    return e;
            return null;
        }

        /// <summary>The glow picture of a body (Resources): grey, for a look with a light in the table Looks.</summary>
        public static string GlowPath(string body) => BodyDir + body + "_glow";

        // load_data(): a body's look, loaded at its first use and kept while some model wears it (null when it cannot
        // load: no entry, no GLB, not one skinned mesh)
        static Look LoadBody(string key)
        {
            if (bodyLooks.TryGetValue(key, out Look l))
                return l;
            GDict e = BodyEntry(key);
            string file = e != null ? GV.Str(e.Get("file", "")) : "";
            if (file.Length == 0)
                return null;
            FrameMarks.Set(FrameMarks.Asset);
            var src = Resources.Load<GameObject>(BodyDir + Path.GetFileNameWithoutExtension(file));
            if (src == null)
                return null;
            SkinnedMeshRenderer[] meshes = src.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (meshes.Length != 1 || meshes[0].sharedMesh == null)
                return null;
            SkinnedMeshRenderer smr = meshes[0];
            l = new Look { Key = key, IsBody = true, Mesh = smr.sharedMesh, Surfaces = 1, Hull = true, Path = BodyDir + Path.GetFileNameWithoutExtension(file) };
            Transform[] bones = smr.bones;
            l.Bones = new string[bones.Length];
            for (int i = 0; i < bones.Length; i++)
                l.Bones[i] = bones[i] != null ? bones[i].name : "";
            l.RootBone = smr.rootBone != null ? smr.rootBone.name : null;
            l.Pieces.Add(BodyPrefix + key);
            // its GLB's material, as Godot imports it: the colour and factors, two-sided or not, its maps (the folder's)
            Material gm = smr.sharedMaterial;
            if (gm != null)
            {
                if (gm.HasProperty("baseColorFactor"))
                {
                    Vector4 c = gm.GetVector("baseColorFactor");
                    l.Color = new Color(c.x, c.y, c.z, c.w);
                }
                if (gm.HasProperty("metallicFactor"))
                    l.Metallic = gm.GetFloat("metallicFactor");
                if (gm.HasProperty("roughnessFactor"))
                    l.Roughness = gm.GetFloat("roughnessFactor");
                if (gm.HasProperty("normalTexture_scale"))
                    l.NormalScale = gm.GetFloat("normalTexture_scale");
                l.DoubleSided = TwoSided(gm);
            }
            if (e.Get("textures") is GDict maps)
            {
                l.Albedo = Map(maps, "albedo");
                l.Normal = Map(maps, "normal");
                l.Orm = Map(maps, "orm");
            }
            if (e.Get("glow") is GDict g && GV.Str(g.Get("file", "")).Length > 0)
            {
                l.GlowMap = BodyDir + Path.GetFileNameWithoutExtension(GV.Str(g.Get("file", "")));
                l.GlowEnergy = (float)Math.Min(Math.Max(GV.Float(g.Get("energy", 1.0)), 0.0), 8.0);
            }
            else if (Looks.GlowOf(key) is LookGlow light)
            {
                l.Light = light;                        // (one of our own looks: a grey picture beside the body, its light in the table)
                l.GlowMap = GlowPath(key);
                l.GlowEnergy = light.Energy;
            }
            bodyLooks[key] = l;
            return l;

            static Texture2D Map(GDict maps, string kind)
            {
                string f = GV.Str(maps.Get(kind, ""));
                return f.Length > 0 ? Resources.Load<Texture2D>(BodyDir + Path.GetFileNameWithoutExtension(f)) : null;
            }
        }
    }
}
