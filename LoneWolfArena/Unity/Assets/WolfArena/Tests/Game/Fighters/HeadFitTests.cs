// The head's hit zone sits on the head that is drawn, in every outfit: tests/head_share_check.gd (main e54f2ce2)
// _check_head_fit, _dress, head_fit, fits_ends and fits_width, and more than they measure. Godot's check puts each outfit on
// a bot that stands. Here each bot also aims, runs every way, jumps, crouches, crawls and lies, and the head is measured as
// it is drawn (the vertices on the bones CharacterModel.UpdateSkeleton leaves: the lean and the hands are in them), its
// middle too:
// - the skin and hair skinned to the head bone (or an outfit's body of its own, BODY_TIP_SHARE of it left out at the chin,
//   at the crown, in front and behind), more than FIT_MIN_VERTICES of them: the zone's ball ends within FIT_END_M of the
//   chin and of the crown, is at most FIT_SPARE_M wider than the head on either side, and its centre is within
//   FIT_MIDDLE_M of the head's middle
// - in a sprint, which leans the body forward, the head's middle is inside the ball
// - a cap, a helmet and a mask: the middle of each is inside the ball, its top at most FIT_GEAR_M over the ball's
// - StandInSkeleton's zone (a fighter with no posed model yet) of a fighter who keeps still: within FIT_STILL_M of the
//   head's middle with the gun up, the head's middle inside the ball with the gun down
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public sealed class HeadFitTests
    {
        const double Frame = 1.0 / 60.0;
        const int SettleFrames = 90, Samples = 6, SampleFrames = 7;    // (a pose is blended in within 1.5 s; the run's strides)

        // head_share_check.gd
        const float FIT_END_M = 0.02f, FIT_SPARE_M = 0.04f, BODY_TIP_SHARE = 0.01f;
        const int FIT_MIN_VERTICES = 1000;

        // Unity's own
        const float FIT_MIDDLE_M = 0.02f, FIT_STILL_M = 0.025f, FIT_GEAR_M = 0.025f;

        readonly struct Pose
        {
            public readonly string Name;
            public readonly GVec2 V;
            public readonly Stance Stance;
            public readonly bool Aiming, OnFloor, Sprint;

            public Pose(string name, float right, float forward, Stance stance = Stance.Stand, bool aiming = false, bool onFloor = true,
                bool sprint = false)
            {
                Name = name;
                V = new GVec2(right, forward);
                Stance = stance;
                Aiming = aiming;
                OnFloor = onFloor;
                Sprint = sprint;
            }
        }

        static readonly Pose[] Poses =
        {
            new Pose("standing", 0f, 0f), new Pose("aiming", 0f, 0f, aiming: true),
            new Pose("running", 0f, (float)FighterMotion.RUN_SPEED), new Pose("running, aiming", 0f, 3.2f, aiming: true),
            new Pose("running to the side", (float)FighterMotion.RUN_SPEED, 0f),
            new Pose("running back", 0f, -(float)FighterMotion.RUN_SPEED),
            new Pose("in the air", 0f, (float)FighterMotion.RUN_SPEED, onFloor: false),
            new Pose("crouching", 0f, 0f, Stance.Crouch), new Pose("crouching, aiming", 0f, 0f, Stance.Crouch, true),
            new Pose("walking in a crouch", 0f, (float)FighterMotion.CROUCH_SPEED, Stance.Crouch),
            new Pose("lying", 0f, 0f, Stance.Prone), new Pose("lying, aiming", 0f, 0f, Stance.Prone, true),
            new Pose("crawling", 0f, (float)FighterMotion.PRONE_SPEED, Stance.Prone),
        };

        static readonly Pose Sprint = new Pose("sprinting", 0f, (float)FighterMotion.SPRINT_SPEED, sprint: true);

        GameObject parent;
        MotionWorld world;

        sealed class Quiet : IAudio
        {
            public void Play(string soundName, double volumeDb = 0.0, double pitch = 1.0) { }
            public void PlayAt(string soundName, GVec3 godotPos, double volumeDb = 0.0, double pitch = 1.0, double maxDistance = 90.0) { }
            public void PlayMusic(string soundName, double volumeDb = -3.0) { }
            public void StopMusic() { }
            public void DuckMusic(double db) { }
            public void PlayAmbience(string soundName, double volumeDb = -10.0) { }
            public void StopAmbience() { }
        }

        public static IEnumerable<string> Outfits() => CharacterModel.BundleIds;

        [SetUp]
        public void MakeTheStage()
        {
            Services.Reset();
            Services.Register<IAudio>(new Quiet());
            parent = new GameObject(nameof(HeadFitTests));
            world = GreyboxMap.NewMotionWorld();
        }

        [TearDown]
        public void RemoveTheStage()
        {
            foreach (CharacterModel m in parent.GetComponentsInChildren<CharacterModel>(true))
                m.ReleaseGraph();
            Object.DestroyImmediate(parent);
            Physics.SyncTransforms();
            Services.Reset();
        }

        // _dress: a bot in the outfit, standing at the origin; the gun it holds up for half a second of the wall clock after
        // a round's start (CharacterLocomotion.Revive) is down again, as in ZonesOnBonesTests
        Bot Dressed(string outfit)
        {
            Bot b = Bot.Create(parent.transform, world, outfit, CharacterModel.GunModel(Weapons.DEFAULT_PICK));
            Assert.That(b.Model, Is.Not.Null, "the bot drawn as the character model (Resources/Art/character)");
            Assert.That(b.Model.Bundle, Is.EqualTo(outfit));
            b.ResetForRound(Vector3.zero, 0.0);
            System.Threading.Thread.Sleep(600);
            return b;
        }

        // One physics tick of the model and its frame (ZonesOnBonesTests.Play), the aim straight ahead
        static void Play(CharacterModel m, in Pose p, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                m.Tick(p.V, p.Stance, p.OnFloor, p.Sprint, p.Aiming, Frame);
                m.Animate((float)Frame);
                m.EvaluateGraph();
                m.UpdateSkeleton();                             // (the zones go on the bones with it: CharacterModel.Posed)
            }
        }

        // --- head_fit -------------------------------------------------------------------------------------------------

        /// <summary>The span of some vertices from a point along an axis: the least, the most, and the middle of both.</summary>
        readonly struct Span
        {
            public readonly float Lo, Hi;
            public float Middle => (Lo + Hi) * 0.5f;

            public Span(List<float> sorted, int cut)
            {
                sorted.Sort();
                Lo = sorted[cut];
                Hi = sorted[sorted.Count - 1 - cut];
            }
        }

        /// <summary>One piece of a head (or a body of its own) against a point: up the head, across it, to its front.</summary>
        readonly struct Fit
        {
            public readonly Span Up, Side, Front;
            public float Half => Mathf.Max(-Side.Lo, Side.Hi);
            /// <summary>How far the piece's middle is from the point.</summary>
            public float Off => new Vector3(Side.Middle, Up.Middle, Front.Middle).magnitude;

            public Fit(Span up, Span side, Span front)
            {
                Up = up;
                Side = side;
                Front = front;
            }
        }

        /// <summary>The vertices of the drawn mesh that belong to the head (their strongest weight is the head bone's), by
        /// what they are: the head itself (an outfit's own body, or Body_* and Hair*), and each thing on it (Outfit_*).</summary>
        sealed class Head
        {
            public readonly List<int> Skin = new List<int>();
            public readonly Dictionary<string, List<int>> Gear = new Dictionary<string, List<int>>();
            readonly CharacterModel model;
            readonly bool ownBody;
            readonly Vector3[] places;
            readonly BoneWeight1[] weights;
            readonly int[] from;
            readonly Transform[] bones;
            readonly Matrix4x4[] binds, pose;
            readonly List<float> up = new List<float>(), side = new List<float>(), front = new List<float>();

            public Head(CharacterModel m)
            {
                model = m;
                ownBody = m.BodyKey != "";
                Mesh mesh = m.BodyRenderer.sharedMesh;
                places = mesh.vertices;
                NativeArray<byte> per = mesh.GetBonesPerVertex();
                weights = mesh.GetAllBoneWeights().ToArray();
                bones = m.BodyRenderer.bones;
                binds = mesh.bindposes;
                pose = new Matrix4x4[binds.Length];
                from = new int[places.Length + 1];
                for (int i = 0; i < places.Length; i++)
                    from[i + 1] = from[i] + per[i];
                int v = 0;
                foreach ((string piece, int count) in Pieces(m, places.Length))
                {
                    List<int> into = null;
                    if (ownBody || piece.StartsWith("Body_", StringComparison.Ordinal) || piece.StartsWith("Hair", StringComparison.Ordinal))
                        into = Skin;
                    else if (piece.StartsWith("Outfit_", StringComparison.Ordinal))
                        into = new List<int>();
                    for (int end = v + count; v < end; v++)
                        if (into != null && Strongest(v) == "head")
                            into.Add(v);
                    if (into != null && into != Skin && into.Count > 0)
                        Gear[piece] = into;
                }
                Assert.That(v, Is.EqualTo(places.Length), "the outfit's pieces make up the whole mesh");
            }

            // The drawn mesh is the outfit's pieces one after the other, in the GLB's order (CharacterModel.Look)
            static IEnumerable<(string, int)> Pieces(CharacterModel m, int all)
            {
                if (m.BodyKey != "")
                {
                    yield return (m.BodyKey, all);
                    yield break;
                }
                Transform root = Resources.Load<GameObject>(CharacterModel.GlbPath).transform;
                foreach (SkinnedMeshRenderer r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    Transform t = r.transform;
                    while (t.parent != null && t.parent != root && t.parent.name != "Armature")
                        t = t.parent;
                    if (m.Shows(t.name))
                        yield return (t.name, r.sharedMesh.vertexCount);
                }
            }

            string Strongest(int v)
            {
                int best = -1;
                float w = 0f;
                for (int k = from[v]; k < from[v + 1]; k++)
                    if (weights[k].weight > w)
                    {
                        w = weights[k].weight;
                        best = weights[k].boneIndex;
                    }
                return best < 0 || bones[best] == null ? "" : bones[best].name;
            }

            /// <summary>Where `vertices` are drawn now, from `point`: head_fit's lo, hi and half, and front and back.</summary>
            public Fit Measure(List<int> vertices, Vector3 point)
            {
                for (int i = 0; i < pose.Length; i++)
                    pose[i] = bones[i] == null ? Matrix4x4.identity : bones[i].localToWorldMatrix * binds[i];
                Quaternion turn = model.Bone("head").rotation;
                Vector3 u = turn * Vector3.up, s = turn * Vector3.right, f = turn * Vector3.forward;
                up.Clear();
                side.Clear();
                front.Clear();
                foreach (int v in vertices)
                {
                    Vector3 at = Vector3.zero;
                    float sum = 0f;
                    for (int k = from[v]; k < from[v + 1]; k++)
                    {
                        at += weights[k].weight * pose[weights[k].boneIndex].MultiplyPoint3x4(places[v]);
                        sum += weights[k].weight;
                    }
                    Vector3 d = at / Mathf.Max(sum, 1e-6f) - point;
                    up.Add(Vector3.Dot(d, u));
                    side.Add(Vector3.Dot(d, s));
                    front.Add(Vector3.Dot(d, f));
                }
                int cut = ownBody ? (int)(vertices.Count * BODY_TIP_SHARE) : 0;
                return new Fit(new Span(up, cut), new Span(side, 0), new Span(front, cut));
            }
        }

        static float Radius(HitZone zone)
        {
            var ball = zone.GetComponent<SphereCollider>();
            Assert.That(ball, Is.Not.Null, "the head's zone is a ball");
            return ball.radius;
        }

        static string Cm(float metres) => (metres * 100f).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " cm";

        // --- _check_head_fit ------------------------------------------------------------------------------------------

        [TestCaseSource(nameof(Outfits))]
        public void TheHeadZoneFitsTheHeadOfEveryOutfit(string outfit)
        {
            Bot b = Dressed(outfit);
            var head = new Head(b.Model);
            Assert.That(head.Skin.Count, Is.GreaterThan(FIT_MIN_VERTICES), outfit + ": the vertices of its head");
            HitZone zone = b.ZoneAt(HitZone.HeadIndex);
            float r = Radius(zone);
            Assert.That(r, Is.EqualTo((float)FighterRules.HEAD_RADIUS).Within(1e-6f));
            var bad = new List<string>();
            float chin = 0f, crown = 0f, spare = 0f, off = 0f, lean = 0f;
            foreach (Pose pose in Poses)
            {
                Play(b.Model, pose, SettleFrames);
                for (int i = 0; i < Samples; i++)
                {
                    Play(b.Model, pose, SampleFrames);
                    Fit f = head.Measure(head.Skin, zone.transform.position);
                    chin = Mathf.Max(chin, Mathf.Abs(-r - f.Up.Lo));
                    crown = Mathf.Max(crown, Mathf.Abs(r - f.Up.Hi));
                    spare = Mathf.Max(spare, r - f.Half);
                    off = Mathf.Max(off, f.Off);
                    if (Mathf.Abs(-r - f.Up.Lo) > FIT_END_M || Mathf.Abs(r - f.Up.Hi) > FIT_END_M || r - f.Half > FIT_SPARE_M || f.Off > FIT_MIDDLE_M)
                        bad.Add(pose.Name + ": the ball ends " + Cm(-r - f.Up.Lo) + " off the chin and " + Cm(r - f.Up.Hi)
                            + " off the crown, is " + Cm(r - f.Half) + " wider than the head, the head's middle is " + Cm(f.Off) + " off its centre");
                }
            }
            Play(b.Model, Sprint, SettleFrames);
            for (int i = 0; i < Samples; i++)
            {
                Play(b.Model, Sprint, SampleFrames);
                lean = Mathf.Max(lean, head.Measure(head.Skin, zone.transform.position).Off);
            }
            Debug.Log("WolfArena test: HEAD FIT " + outfit + ": " + head.Skin.Count + " vertices; at most " + Cm(chin) + " off the chin, " + Cm(crown)
                + " off the crown, " + Cm(spare) + " wider on a side, the middle " + Cm(off) + " off; sprinting " + Cm(lean));
            Assert.That(bad, Is.Empty, outfit + "\n  " + string.Join("\n  ", bad) + "\n");
            Assert.That(lean, Is.LessThan(r), outfit + ", sprinting: the head's middle is inside its zone");
        }

        [TestCaseSource(nameof(Outfits))]
        public void ACapAHelmetAndAMaskAreInTheHeadsZone(string outfit)
        {
            Bot b = Dressed(outfit);
            var head = new Head(b.Model);
            string[] worn = outfit == "desert" ? new[] { "Outfit_desert_Cap" } : outfit == "neon" ? new[] { "Outfit_neon_Mask" }
                : outfit == "shadow" ? new[] { "Outfit_shadow_Helmet" } : new string[0];       // (manifest.json; a body of its own has all of it in one)
            Assert.That(head.Gear.Keys, Is.EquivalentTo(worn), outfit + ": what it wears on its head");
            HitZone zone = b.ZoneAt(HitZone.HeadIndex);
            float r = Radius(zone);
            foreach (Pose pose in worn.Length == 0 ? new Pose[0] : Poses)
            {
                Play(b.Model, pose, SettleFrames);
                foreach (KeyValuePair<string, List<int>> g in head.Gear)
                {
                    Fit f = head.Measure(g.Value, zone.transform.position);
                    string who = g.Key + ", " + pose.Name;
                    Debug.Log("WolfArena test: HEAD GEAR " + who + ": from " + Cm(f.Up.Lo) + " to " + Cm(f.Up.Hi) + " along the head's up, its middle "
                        + Cm(f.Off) + " from the zone's centre");
                    Assert.That(f.Off, Is.LessThan(r), who + ": its middle is inside the zone");
                    Assert.That(f.Up.Hi, Is.LessThan(r + FIT_GEAR_M), who + ": its top");
                }
            }
        }

        [TestCaseSource(nameof(Outfits))]
        public void TheStillZoneOfAFighterWhoKeepsStillIsOnItsHeadToo(string outfit)
        {
            Bot b = Dressed(outfit);
            var head = new Head(b.Model);
            foreach (Pose pose in Poses)
            {
                if (pose.V.x != 0f || pose.V.y != 0f)
                    continue;
                Play(b.Model, pose, SettleFrames);
                StandInSkeleton.Zone(pose.Stance, HitZone.HeadIndex, out GVec3 centre, out _, out float r, out _);
                Fit f = head.Measure(head.Skin, b.transform.TransformPoint(GodotSpace.ToUnity(centre)));
                bool gunDown = pose.Stance == Stance.Stand && !pose.Aiming;
                Debug.Log("WolfArena test: HEAD STILL " + outfit + ", " + pose.Name + ": the head's middle " + Cm(f.Off) + " from the still zone's");
                Assert.That(f.Off, Is.LessThan(gunDown ? r : FIT_STILL_M), outfit + ", " + pose.Name);
            }
        }
    }
}
