// COACH SHED's picture: the models of Resources/Art/map/coach_shed, each where shed_layout.json puts it, drawn with the
// world shader. The models are made by LoneWolfArena/tools/map/coach_shed on exactly the hall's solid boxes; boxes, spawns,
// light and rules are the map's own, not this file's.
// The models' corner colours ARE their paint (one nearly neutral picture for the whole hall), so every material here
// reads the vertex colour. A model names its materials; four of them draw everything:
//   Shed       the atlas, lit                     ShedFloor  the first hall's concrete with its normal map, lit
//   ShedGlow   the atlas, unshaded (roof glass, lamps, what is seen outside)
//   ShedMarks  the marks sheet, blended (numbers, water lines, soft shade under the things)
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WolfArena.Game.World
{
    public sealed class CoachShedArt : IDisposable
    {
        /// Resources folder of the models, the two pictures and the layout.
        public const string FOLDER = "Art/map/coach_shed/";
        /// Unshaded glass and lamps: how much brighter than their paint (above 1 the bloom of HIGH takes them).
        public const float GLOW = 1.25f;

        [Serializable]
        sealed class Layout
        {
            public Piece[] pieces;
        }

        [Serializable]
        sealed class Piece
        {
            public string model, low, layer;
            public float[] at;
            public float turn;
            public bool shadow;
        }

        sealed class Drawn
        {
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public Mesh High, Low;
            public bool Shadow;
        }

        readonly List<Drawn> drawn = new List<Drawn>();
        readonly Dictionary<string, Material> materials = new Dictionary<string, Material>(StringComparer.Ordinal);

        public GameObject Root { get; private set; }

        /// Builds the whole hall under parent. Godot's space in the layout (x right, y up, z south), Unity's here.
        public static CoachShedArt Build(Transform parent)
        {
            var art = new CoachShedArt();
            art.Root = new GameObject("CoachShedArt");
            art.Root.transform.SetParent(parent, false);
            TextAsset text = Resources.Load<TextAsset>(FOLDER + "shed_layout");
            if (text == null)
                throw new InvalidOperationException("WolfArena: Resources/" + FOLDER + "shed_layout.json is not in this build");
            foreach (Piece p in JsonUtility.FromJson<Layout>(text.text).pieces)
                art.Add(p);
            return art;
        }

        void Add(Piece p)
        {
            MeshFilter high = Model(p.model), low = Model(p.low);
            var go = new GameObject("Shed_" + p.model, typeof(MeshFilter), typeof(MeshRenderer));
            go.layer = p.layer == "roof" ? Layers.Roof : Layers.World;
            go.transform.SetParent(Root.transform, false);
            go.transform.localPosition = new Vector3(p.at[0], p.at[1], -p.at[2]);
            // glTFast mirrors glTF's x; GlbTurn and Godot's z mirror undo that (WorldContracts.cs)
            go.transform.localRotation = Quaternion.Euler(0f, -p.turn, 0f) * GodotSpace.GlbTurn;
            var d = new Drawn
            {
                Filter = go.GetComponent<MeshFilter>(),
                Renderer = go.GetComponent<MeshRenderer>(),
                High = high.sharedMesh,
                Low = low.sharedMesh,
                Shadow = p.shadow,
            };
            d.Filter.sharedMesh = d.High;
            Material[] own = high.GetComponent<MeshRenderer>().sharedMaterials;
            var mats = new Material[own.Length];
            for (int i = 0; i < own.Length; i++)
                mats[i] = Of(own[i].name);
            d.Renderer.sharedMaterials = mats;
            d.Renderer.shadowCastingMode = p.shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            d.Renderer.receiveShadows = true;
            d.Renderer.lightProbeUsage = LightProbeUsage.Off;
            d.Renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            go.isStatic = false;
            drawn.Add(d);
        }

        static MeshFilter Model(string name)
        {
            GameObject g = Resources.Load<GameObject>(FOLDER + name);
            MeshFilter mf = g != null ? g.GetComponentInChildren<MeshFilter>(true) : null;
            if (mf == null)
                throw new InvalidOperationException("WolfArena: Resources/" + FOLDER + name + ".glb is not in this build");
            return mf;
        }

        /// The simple models on LOW (level 0), the full ones above it. (A model's two versions have the same materials in
        /// the same order.)
        public void ApplyQuality(int level)
        {
            foreach (Drawn d in drawn)
                d.Filter.sharedMesh = level == 0 ? d.Low : d.High;
        }

        Material Of(string name)
        {
            if (materials.TryGetValue(name, out Material m))
                return m;
            var d = new MapMaterialDef { Key = name, VertexColorAsAlbedo = true, Roughness = 0.85f, Specular = 0.3f };
            Texture2D albedo, normal = null;
            switch (name)
            {
                case "Shed":
                    albedo = Picture("shed_atlas");
                    break;
                case "ShedFloor":
                    albedo = Resources.Load<Texture2D>("Art/Textures/floor_concrete");
                    normal = Resources.Load<Texture2D>("Art/Textures/floor_concrete_n");
                    d.NormalScale = 0.6f;
                    d.Roughness = 0.9f;
                    break;
                case "ShedGlow":
                    albedo = Picture("shed_atlas");
                    d.Albedo = new Color(GLOW, GLOW, GLOW, 1f);
                    d.ShadingMode = 0;
                    break;
                case "ShedMarks":
                    albedo = Picture("shed_marks");
                    d.Specular = 0f;
                    d.Transparency = 1;
                    break;
                default:
                    throw new InvalidOperationException("WolfArena: COACH SHED has no material " + name);
            }
            m = MapMaterials.Standard(d, albedo, normal);
            materials[name] = m;
            return m;
        }

        static Texture2D Picture(string name)
        {
            Texture2D t = Resources.Load<Texture2D>(FOLDER + name);
            if (t == null)
                throw new InvalidOperationException("WolfArena: Resources/" + FOLDER + name + ".png is not in this build");
            t.anisoLevel = 4;               // the walls are seen at a flat angle, as the first hall's
            return t;
        }

        /// Destroys what Build made. The models and pictures are assets and stay.
        public void Dispose() => Dispose(null);

        /// Dispose, but the materials in keep stay (the shader warm-up's).
        public void Dispose(ICollection<Material> keep)
        {
            foreach (Material m in materials.Values)
                if (keep == null || !keep.Contains(m))
                    Kill(m);
            materials.Clear();
            drawn.Clear();
            Kill(Root);
        }

        static void Kill(UnityEngine.Object o)
        {
            if (o == null)
                return;
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(o);
            else
                UnityEngine.Object.DestroyImmediate(o);
        }
    }
}
