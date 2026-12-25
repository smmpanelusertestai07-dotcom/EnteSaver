// WHAT IS LEFT OUT OF A MAN AT THE LENS. With a wall at his back the camera stands close behind one's own man; whole he would fill
// the picture and hide what he aims at. He keeps his clothes and his colours, and single pixels of him are not drawn, in a fixed
// pattern (Shaders/Resources/Thinned.shader). Thinning says when and which:
//  - THE NEARER TO THE LENS, THE FEWER: all of a place's pixels from FROM_M on, LEAST of them at FULL_M. That takes his head and
//    his shoulders first; his hips and legs, a metre away, are whole.
//  - NO CLOTH OVER THE WHOLE PICTURE: what is nearer than CLOTH_M goes altogether, down to nothing at NONE_M: with a wall at his
//    back and one at his right shoulder the lens is at his neck, and his arms and his gun are seen before him.
//  - THE CROSSHAIR'S LINE IS FREE (PlayerCamera.ShoulderIn: a wall at his right shoulder brings him on it): LEAST within LINE_M
//    of it, all from LINE_END_M on, however far away he is. The rest of him stays whole.
//  - NEVER WITHIN ONE PICTURE: from all to LEAST and back takes THIN_S, and five pictures at least. The lens is in front of a wall
//    after two pictures, so it is not his distance that counts but Seen, which follows it at SPEED; and there is no threshold at
//    which he could tremble.
// One of these for each man near the lens, one's own and the ones watched; Share is the twin of the shader's. Nothing is allocated.
//
// HOW HE IS DRAWN THEN (CharacterModel.SetThinned): himself, his gun, the gun on his back and the kit in his hand, each with the
// materials it has, by Thinned.shader. A material of that shader is made once from each of his own and takes all its numbers and
// pictures, so he costs what he costs whole: the same meshes, one pass, among the solid things. SetThinned is called with every
// picture of one's own view: it allocates nothing but at a change of outfit or gun.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Game.World;

namespace WolfArena.Game
{
    public struct Thinning
    {
        /// <summary>The fewest pixels of a place that are drawn (but for CLOTH_M).</summary>
        public const float LEAST = 0.35f;

        /// <summary>All of them from this far from the lens on (m), and LEAST from here in.</summary>
        public const float FROM_M = 1.2f, FULL_M = 0.6f;

        /// <summary>Nearer than this (m) even fewer than LEAST are drawn, and none at NONE_M.</summary>
        public const float CLOTH_M = 0.32f, NONE_M = 0.04f;

        /// <summary>LEAST within this of the crosshair's line (m), and all from LINE_END_M on.</summary>
        public const float LINE_M = 0.1f, LINE_END_M = 0.2f;

        /// <summary>From all to LEAST and back takes this long (s).</summary>
        public const float THIN_S = 0.12f;

        /// <summary>A picture that takes longer than this (s) changes him as if it had taken this long: an eighth of him
        /// in one, and what the lens' own way brings with it.</summary>
        public const float PICTURE_S = THIN_S / 5f;

        /// <summary>How fast Seen follows his distance (m/s): THIN_S from FROM_M to FULL_M.</summary>
        public const float SPEED = (FROM_M - FULL_M) / THIN_S;

        /// <summary>Farther than this (m) he is drawn as ever: the gun on his back and his elbows come nearer to the lens than what is
        /// measured of him.</summary>
        public const float REST_M = FROM_M + 0.3f;

        /// <summary>He is not in the picture at all (a scope): as if the lens had gone this far through him (m). So his hands and his gun
        /// come in from nothing too, once the scope is down.</summary>
        public const float HIDDEN_M = -0.5f;

        bool any;

        /// <summary>His distance to the lens as the picture shows it (m), REST_M at most.</summary>
        public float Seen { get; private set; }

        /// <summary>How much of the crosshair's line is freed now, 0 to 1.</summary>
        public float OnLine { get; private set; }

        /// <summary>Some of his pixels may be left out: he is drawn with Thinned.shader. Else with his own materials.</summary>
        public bool On { get; private set; }

        /// <summary>The shader's numbers: metres to the lens x x + y, 0 at FULL_M and 1 at FROM_M; x z + w, 0 at NONE_M and 1 at CLOTH_M.</summary>
        public Vector4 Near { get; private set; }

        /// <summary>x how many are left out on the line, 0 to 1 - LEAST; y minus metres from it x z: 1 at LINE_M, 0 at LINE_END_M.</summary>
        public Vector4 Line { get; private set; }

        /// <summary>
        /// One picture, `delta` seconds after the one before: the nearest of him is `metres` from the lens, and he lies on the
        /// crosshair's line or not. `cut`: another view altogether, he is as he should be in it at once (as in the first).
        /// </summary>
        public void Step(float metres, bool onLine, float delta, bool cut = false)
        {
            float to = Mathf.Min(metres, REST_M), line = onLine ? 1f : 0f;
            bool atOnce = cut || !any;
            any = true;
            delta = Mathf.Min(delta, PICTURE_S);
            Seen = atOnce ? to : Mathf.MoveTowards(Seen, to, SPEED * delta);
            OnLine = atOnce ? line : Mathf.MoveTowards(OnLine, line, delta / THIN_S);
            On = Seen < REST_M || OnLine > 0f;
            float shift = Seen < REST_M ? Seen - metres : 0f;
            const float near = 1f / (FROM_M - FULL_M), cloth = 1f / (CLOTH_M - NONE_M), soft = 1f / (LINE_END_M - LINE_M);
            Near = new Vector4(near, (shift - FULL_M) * near, cloth, (shift - NONE_M) * cloth);
            Line = new Vector4(OnLine * (1f - LEAST), LINE_END_M * soft, soft, 0f);
        }

        /// <summary>How many pixels of a place of him are drawn, 0 to 1: `metres` from the lens, `fromLine` metres beside the
        /// crosshair's line.</summary>
        public float Share(float metres, float fromLine = float.MaxValue)
        {
            if (!On)
                return 1f;
            float near = 1f - Mathf.Clamp01(metres * Near.x + Near.y), gone = 1f - Mathf.Clamp01(metres * Near.z + Near.w);
            float on = Mathf.Clamp01(Line.y - Mathf.Min(fromLine, 100f) * Line.z);
            return 1f - Mathf.Max(near * (1f - LEAST), on * Line.x) - gone * LEAST;
        }

        /// <summary>Of a man at rest `metres` from the lens (the warm-up's, the tests').</summary>
        public static Thinning At(float metres, bool onLine = false)
        {
            var t = new Thinning();
            t.Step(metres, onLine, 0f, true);
            return t;
        }
    }

    public sealed partial class CharacterModel
    {
        /// <summary>The shader of a man at the lens, under Resources.</summary>
        public const string ThinShader = "Thinned";

        static readonly int ThinNearId = Shader.PropertyToID("_ThinNear"), ThinLineId = Shader.PropertyToID("_ThinLine");
        static Shader thinShader;

        // a renderer of his with its own materials and the thinned ones made from them (a hull keeps its own)
        sealed class ThinPart
        {
            public Renderer Of;
            public Material[] Own, Thin;
        }

        // one of the things on him: another gun in his hands brings renderers of its own
        sealed class ThinThing
        {
            public Transform Of;
            public readonly List<ThinPart> Parts = new List<ThinPart>();
        }

        readonly ThinPart thinBody = new ThinPart();
        readonly ThinThing thinGun = new ThinThing(), thinBack = new ThinThing(), thinKit = new ThinThing();
        Vector4 thinNear, thinLine;

        /// <summary>Pixels of him are left out now.</summary>
        public bool IsThinned { get; private set; }

        /// <summary>
        /// The man of this picture: whole, or with the pixels left out that `t` says. The first call makes what the drawing needs, so
        /// that the first wall costs nothing.
        /// </summary>
        public void SetThinned(in Thinning t)
        {
            if (body == null || look == null)
                return;
            Material[] own = MaterialsOf(look, Side, line, glow);
            if (thinBody.Own != own)               // (the first picture, an outfit put on, another side, its light lit)
            {
                Remake(thinBody, body, own);
                IsThinned &= body.sharedMaterial == thinBody.Thin[0];
            }
            bool on = t.On, news = on != IsThinned || on && body.sharedMaterial != thinBody.Thin[0];
            if (news)
                body.sharedMaterials = on ? thinBody.Thin : own;
            news |= Another(thinGun, weapon) | Another(thinBack, holster) | Another(thinKit, kit);
            if (news)
            {
                Draw(thinGun, on);
                Draw(thinBack, on);
                Draw(thinKit, on);
            }
            IsThinned = on;
            if (!on || !news && t.Near == thinNear && t.Line == thinLine)
                return;
            thinNear = t.Near;
            thinLine = t.Line;
            Tell(thinBody);
            Tell(thinGun);
            Tell(thinBack);
            Tell(thinKit);
        }

        Thinning watched;

        /// <summary>
        /// Another man in the picture of one who watches (PlayerCamera.ThinWatched): the nearest of him is `metres` from the lens, `delta` seconds
        /// after the picture before. What is near is left out as of one's own man.
        /// </summary>
        public void ThinFrom(float metres, float delta, bool cut)
        {
            watched.Step(metres, false, delta, cut);
            if (watched.On || IsThinned)           // (nothing is made for a man who never comes near the lens)
                SetThinned(watched);
        }

        // another thing there than in the picture before: its renderers, each with thinned materials of its own
        static bool Another(ThinThing thing, Transform now)
        {
            if (thing.Of == now)
                return false;
            Forget(thing);
            thing.Of = now;
            if (now == null)
                return false;
            foreach (Renderer r in now.GetComponentsInChildren<Renderer>(true))
            {
                var part = new ThinPart();
                Remake(part, r, r.sharedMaterials);
                thing.Parts.Add(part);
            }
            return true;
        }

        static void Draw(ThinThing thing, bool on)
        {
            foreach (ThinPart part in thing.Parts)
                if (part.Of != null)
                    part.Of.sharedMaterials = on ? part.Thin : part.Own;
        }

        void Tell(ThinThing thing)
        {
            foreach (ThinPart part in thing.Parts)
                Tell(part);
        }

        void Tell(ThinPart part)
        {
            for (int i = 0; i < part.Thin.Length; i++)
                if (part.Thin[i] != part.Own[i])
                {
                    part.Thin[i].SetVector(ThinNearId, thinNear);
                    part.Thin[i].SetVector(ThinLineId, thinLine);
                }
        }

        static void Remake(ThinPart part, Renderer of, Material[] own)
        {
            Forget(part);
            part.Of = of;
            part.Own = own;
            part.Thin = new Material[own.Length];
            for (int i = 0; i < own.Length; i++)
                part.Thin[i] = Thinner(own[i]);
        }

        // the same surface with pixels left out; what is no surface of him (the hull of an outline, something seen through) stays
        static Material Thinner(Material own)
        {
            if (own == null || own.renderQueue >= (int)RenderQueue.Transparent || !own.HasProperty("_BaseMap") || !own.HasProperty("_Roughness"))
                return own;
            if (thinShader == null)
                thinShader = MapMaterials.LoadShader(ThinShader);
            var m = new Material(thinShader);
            m.CopyMatchingPropertiesFromMaterial(own);
            m.name = own.name + " (thinned)";
            m.renderQueue = (int)RenderQueue.AlphaTest;        // (after the hall: what stands before him hides him first)
            m.SetOverrideTag("RenderType", "TransparentCutout");
            return m;
        }

        static void Forget(ThinPart part)
        {
            if (part.Thin == null)
                return;
            for (int i = 0; i < part.Thin.Length; i++)
                if (part.Thin[i] != null && part.Thin[i] != part.Own[i])
                    Free(part.Thin[i]);
            part.Of = null;
            part.Own = part.Thin = null;
        }

        static void Forget(ThinThing thing)
        {
            foreach (ThinPart part in thing.Parts)
                Forget(part);
            thing.Parts.Clear();
            thing.Of = null;
        }

        // the model goes: the materials made for it too
        void ForgetThinned()
        {
            Forget(thinBody);
            Forget(thinGun);
            Forget(thinBack);
            Forget(thinKit);
            IsThinned = false;
        }
    }
}
