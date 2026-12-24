// One's own man seen through: a chalk drawing of him, his gun, the gun on his back and the kit in his hand, instead of the whole
// man (PlayerCamera.OwnChalk says when: the camera is close to him at a wall, or he stands on the crosshair's line). He used to
// be gone altogether then, or his head filled a third of the picture. Shaders/Resources/OwnChalk.shader draws it: his nearest
// surface alone, so nothing of the inside shows. The same renderers with other materials, and the body with its surfaces as one
// (an outfit of character.glb has a handful): two draws for him and two for the gun, and nothing is skinned twice.
// SetChalk is called with every picture of one's own view: it allocates nothing but at a change of outfit or gun.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Game.World;

namespace WolfArena.Game
{
    public sealed partial class CharacterModel
    {
        /// <summary>The see-through own man's shader under Resources.</summary>
        public const string ChalkShader = "OwnChalk";

        /// <summary>The chalk: the picture's cream (sRGB).</summary>
        public static readonly Color CHALK = new Color32(0xF3, 0xEB, 0xD8, 0xFF);

        /// <summary>How much of it covers, from CHALK_FROM on and with the camera nearly in his head.</summary>
        public const float CHALK_FILL = 0.34f, CHALK_FILL_NEAR = 0.2f;

        /// <summary>... and at his edge.</summary>
        public const float CHALK_EDGE = 0.9f, CHALK_EDGE_NEAR = 0.8f;

        // after the puffs, the flash and the outlines: what he covers is all there when he is drawn over it
        const int ChalkQueue = (int)RenderQueue.Transparent + 100;

        // one of the things on him (the gun, the gun on the back, the kit) with its renderers' own materials and the chalk's
        sealed class Chalked
        {
            public Transform Of;
            public bool On;
            public readonly List<Renderer> Parts = new List<Renderer>();
            public readonly List<Material[]> Own = new List<Material[]>();
            public readonly List<Material[]> Drawn = new List<Material[]>();
        }

        static Material chalkDepth, chalkVeil, chalkSolid;
        static Material[] chalkTwo;                 // the depth, then the veil: a mesh of one surface is drawn with both
        static float chalkNear = -1f;
        static Mesh chalkOf, chalkMesh;             // the last outfit drawn so, and it with its surfaces as one
        readonly Chalked chalkGun = new Chalked(), chalkBack = new Chalked(), chalkKit = new Chalked();

        /// <summary>He is a chalk drawing now.</summary>
        public bool IsChalk { get; private set; }

        /// <summary>
        /// The own man of this picture: whole, or (`on`) a chalk drawing, the fainter the nearer the camera is (`near`: 0 to 1).
        /// The first call makes what the drawing needs, so that the first wall costs nothing.
        /// </summary>
        public void SetChalk(bool on, float near)
        {
            if (body == null || look == null)
                return;
            MakeChalk(look);
            if (on && Mathf.Abs(near - chalkNear) > 0.01f)
            {
                chalkNear = near;
                float fill = Mathf.Lerp(CHALK_FILL, CHALK_FILL_NEAR, near), edge = Mathf.Lerp(CHALK_EDGE, CHALK_EDGE_NEAR, near);
                chalkVeil.SetFloat("_Fill", fill);
                chalkVeil.SetFloat("_Edge", edge);
                chalkSolid.SetFloat("_Fill", fill);
                chalkSolid.SetFloat("_Edge", edge);
            }
            // (an outfit put on, another side's edge light: they give the body its own materials back)
            bool drawn = body.sharedMaterial == chalkDepth;
            if (on && !drawn)
            {
                body.sharedMesh = chalkMesh;
                body.sharedMaterials = chalkTwo;
            }
            else if (!on && drawn)
            {
                body.sharedMesh = Detail == 0 ? look.Mesh : look.Far[Detail - 1];
                ApplyMaterials();
            }
            IsChalk = on;
            Draw(chalkGun, weapon, on);
            Draw(chalkBack, holster, on);
            Draw(chalkKit, kit, on);
        }

        // a thing on him in his way of being drawn; another gun in his hands brings renderers of its own
        static void Draw(Chalked c, Transform thing, bool on)
        {
            if (c.Of != thing)
            {
                c.Of = thing;
                c.On = false;
                c.Parts.Clear();
                c.Own.Clear();
                c.Drawn.Clear();
                if (thing != null)
                    thing.GetComponentsInChildren(true, c.Parts);
                foreach (Renderer r in c.Parts)
                {
                    Material[] own = r.sharedMaterials, drawn = chalkTwo;
                    if (own.Length > 1)
                    {
                        drawn = new Material[own.Length];
                        for (int i = 0; i < drawn.Length; i++)
                            drawn[i] = chalkSolid;
                    }
                    c.Own.Add(own);
                    c.Drawn.Add(drawn);
                }
            }
            if (c.On == on)
                return;
            c.On = on;
            for (int i = 0; i < c.Parts.Count; i++)
                if (c.Parts[i] != null)
                    c.Parts[i].sharedMaterials = on ? c.Drawn[i] : c.Own[i];
        }

        // the three materials, and the outfit's mesh with its surfaces as one (the hull of an outline is not among them)
        static void MakeChalk(Look worn)
        {
            if (chalkDepth == null || chalkVeil == null || chalkSolid == null)
            {
                chalkDepth = ChalkMaterial("Depth", ChalkQueue, "SRPDefaultUnlit", "ShadowCaster");
                chalkVeil = ChalkMaterial("Chalk", ChalkQueue + 1, "UniversalForward", null);
                chalkSolid = ChalkMaterial("Solid", ChalkQueue + 1, "UniversalForwardOnly", "ShadowCaster");
                chalkTwo = new[] { chalkDepth, chalkVeil };
                chalkNear = -1f;
            }
            if (chalkOf == worn.Mesh && chalkMesh != null)
                return;
            if (chalkMesh != null && chalkMesh != chalkOf)
                Free(chalkMesh);
            chalkOf = chalkMesh = worn.Mesh;
            if (worn.Surfaces <= 1 && worn.Mesh.subMeshCount <= 1)
                return;
            var all = new List<int>();
            var part = new List<int>();
            for (int s = 0; s < worn.Surfaces; s++)
            {
                worn.Mesh.GetIndices(part, s, true);
                all.AddRange(part);
            }
            chalkMesh = Instantiate(worn.Mesh);
            chalkMesh.name = worn.Mesh.name + " as one";
            chalkMesh.subMeshCount = 1;
            chalkMesh.SetIndices(all, MeshTopology.Triangles, 0, false);
        }

        // a material that draws these of the shader's passes
        static Material ChalkMaterial(string name, int queue, string pass, string alsoPass)
        {
            var m = new Material(MapMaterials.LoadShader(ChalkShader)) { name = "Own Chalk " + name, renderQueue = queue };
            m.SetVector("_Color", new Vector4(CHALK.r, CHALK.g, CHALK.b, 1f));
            foreach (string p in new[] { "SRPDefaultUnlit", "UniversalForward", "UniversalForwardOnly", "ShadowCaster" })
                m.SetShaderPassEnabled(p, p == pass || p == alsoPass);
            return m;
        }
    }
}
