// The warm-up behind a page that is seen (the start's next page: App StartWatch), Unity's own: the same stage and the same twelve
// pictures of it, but the work before them is spread over the page's frames, so that the page goes on meanwhile. One frame builds
// the hall, each of the next ones a fighter. Then the stage's things are drawn one by one, from the third of the twelve views, which
// has the whole hall in it: a frame makes the GPU programs of one thing. The others leave their shadows meanwhile, and all lights
// are on, as in a match: which program a thing gets hangs on both. When everything is drawn together after that, twelve times as
// ever, hardly a program is left to make. Once something hides the page (Prepare: a match's card), the rest is done at once.
// The tests: Tests/Game/World/ShaderWarmupTests.Gentle.cs.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WolfArena.Game.World
{
    public sealed partial class ShaderWarmup
    {
        // something on the stage that is drawn, and whether it throws a shadow
        struct Thing
        {
            public Renderer Of;
            public ShadowCastingMode Shadow;
        }

        bool gentle;                        // the spread work goes on (false: a warm-up as Godot's, or that work is over)
        Action built;                       // told when the hall is built, before the next picture
        int fighter = -1;                   // the fighter to build next (-1: the hall is not there yet)
        readonly List<Thing> things = new List<Thing>();
        readonly List<int> alone = new List<int>();     // the ones that are drawn by themselves: one of each material and make of mesh
        int turn = -1;                      // which of them this is
        int before;                         // the pictures before the twelve

        /// The warm-up with its work spread. `built` is told in the frame in which the hall is built: the hall's look is on from there
        /// (MapLook), and a page with a look of its own takes its back before the next picture. (Which programs are made does not
        /// hang on the look: StageLight.Follow.)
        public static ShaderWarmup CreateGently(Action built = null)
        {
            ShaderWarmup warm = Create();
            warm.gentle = true;
            warm.built = built;
            return warm;
        }

        /// What a frame's Update does (tests step it): a step of the spread work, or the count of the pictures. (Counted is one that
        /// was drawn: a warm-up made in a LateUpdate, the lobby's, has its first draw a frame later than the boot's.)
        public void Tick()
        {
            if (gentle)
                Step();
            else if (draws - before > frames)
                Process();
        }

        /// All that is left of the spread work, now: the twelve pictures come next.
        public void DoTheRest()
        {
            while (gentle && !finished)
                Step();
        }

        void Step()
        {
            if (finished)
            {
                gentle = false;
                return;
            }
            try
            {
                if (fighter < 0)
                {
                    BuildHall();
                    PlanFighters();
                    fighter = 0;
                    built?.Invoke();
                }
                else if (fighter < looks.Count)
                {
                    BuildFighter(fighter++);
                }
                else if (!ready)
                {
                    OpenStage();
                    ready = true;
                    HideTheThings();
                    FromAbove();
                }
                else
                {
                    TheNextOne();
                }
            }
            catch (Exception e)
            {
                GiveUp(e);
            }
        }

        // the first picture has nothing but the sky and the shadows
        void HideTheThings()
        {
            var seen = new HashSet<(Material, int)>();
            var materials = new List<Material>();
            foreach (Renderer r in stage.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r.forceRenderingOff || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly)
                    continue;
                r.GetSharedMaterials(materials);
                int make = MakeOf(r);
                bool first = false;
                foreach (Material m in materials)
                    first |= m != null && seen.Add((m, make));
                if (first)
                    alone.Add(things.Count);
                things.Add(new Thing { Of = r, Shadow = r.shadowCastingMode });
                Show(things[things.Count - 1], false);
            }
        }

        // what a mesh's corners hold, as one number: the same material may need another program for another make
        static int MakeOf(Renderer r)
        {
            Mesh mesh = r is SkinnedMeshRenderer skinned ? skinned.sharedMesh : r.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
            int make = 17;
            if (mesh == null)
                return make;
            foreach (VertexAttributeDescriptor a in mesh.GetVertexAttributes())
                make = unchecked(make * 31 + ((int)a.attribute << 12 | (int)a.format << 6 | a.dimension << 2 | a.stream));
            return make;
        }

        // seen, or its shadow alone (who throws none: nothing of it)
        static void Show(Thing t, bool seen)
        {
            if (t.Of == null)
                return;
            if (t.Shadow == ShadowCastingMode.Off)
                t.Of.forceRenderingOff = !seen;
            else
                t.Of.shadowCastingMode = seen ? t.Shadow : ShadowCastingMode.ShadowsOnly;
        }

        // the next one instead of the last; after all of them everything, and the twelve begin with this frame's picture
        void TheNextOne()
        {
            if (turn >= 0)
                Show(things[alone[turn]], false);
            if (++turn < alone.Count)
            {
                Show(things[alone[turn]], true);
                return;
            }
            foreach (Thing t in things)
                Show(t, true);
            things.Clear();
            alone.Clear();
            Look(map.SpawnA);
            before = draws;
            gentle = false;
        }
    }
}
