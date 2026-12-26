// Lane sp-zones: the offline fighters' hit zones on the character model's bones (fighter.gd _build_hitboxes and
// _update_hitboxes: FighterBase.PlaceZonesOnBones over HitZone.OnModel; the rule itself, FighterRules.PlaceZone, is
// checked to the float under dotnet by Tests/Core.Rules/Combat/ZonePlaceGoldenTests.cs). In the Editor no Animator runs,
// so the model's frames are played by hand as its Update and LateUpdate play them in the game (Tick, Animate,
// EvaluateGraph, UpdateSkeleton):
// - a new fighter's capsules are sized on the GLB's own bones as Godot's _build_hitboxes sizes them, and until the
//   model's first pose the stand-in skeleton places the zones (the world of FighterCombatTests and HeadShareTests)
// - from the first pose on every zone stands where the rule puts it on the model's bones, every frame, at its built
//   height; the muzzle, the head's up and the bones the aim assist reads are the model's; nothing is allocated
// - a Bot's model played as Goldens/Combat/make_zones.gd plays the Godot game's (zones.json: 14 poses standing,
//   crouched and lying, still, running, sprinting, in the air, turned and reloading) puts its bones and its zones
//   where Godot's _update_hitboxes put them (Mecanim's clips against Godot's AnimationTree: within PoseNear), but for what
//   this app does otherwise on purpose (Tools/ported_from/body.txt): the weight of a man who moves is taken off for it
//   (CharacterWeight.Off; WeightTests has it on), a man with his gun low stands as Godot's who aims, and a sprint has the
//   aim's arms over Godot's legs, trunk and head
// - shot at (ZonesOnBonesShotTests): the drawn head of a sprinting body is a headshot, a lying body's calf a limb hit,
//   and the place the stand-in skeleton gives the head is no headshot when the drawn head is not there
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>Goldens/Combat/zones.json (make_zones.gd), read once.</summary>
    static class ZonesGolden
    {
        public const string FileName = "zones.json";
        static GDict loaded;

        public static GDict Load()
        {
            if (loaded != null)
                return loaded;
            string start = Directory.GetCurrentDirectory();
            string path = null;
            for (string dir = start; dir != null && path == null; dir = Path.GetDirectoryName(dir))
            {
                string p = Path.Combine(dir, "Goldens", "Combat", FileName);
                if (File.Exists(p))
                    path = p;
            }
            Assert.That(path, Is.Not.Null, "Goldens/Combat/" + FileName + " above " + start);
            bool parsed = GodotJson.TryParse(File.ReadAllText(path, Encoding.UTF8), out object data, out int line, out string error);
            Assert.That(parsed, Is.True, FileName + ": not JSON at line " + GStr.Num(line) + ": " + error);
            loaded = (GDict)data;
            return loaded;
        }

        public static GDict Obj(object o) => (GDict)o;
        public static List<object> List(object o) => (List<object>)o;
        public static float F(object o) => (float)(double)o;
        public static int I(object o) => (int)(double)o;
        public static string S(object o) => (string)o;
        public static bool B(object o) => (bool)o;

        /// <summary>A Godot-space [x, y, z] in Unity space.</summary>
        public static Vector3 U(object o)
        {
            var l = List(o);
            return GodotSpace.ToUnity(new GVec3(F(l[0]), F(l[1]), F(l[2])));
        }

        public static IEnumerable<string> CaseIds()
        {
            foreach (object c in List(Load()["cases"]))
                yield return S(Obj(c)["id"]);
        }

        public static GDict Case(string id)
        {
            foreach (object c in List(Load()["cases"]))
                if (S(Obj(c)["id"]) == id)
                    return Obj(c);
            Assert.Fail("no case " + id + " in " + FileName);
            return null;
        }
    }

    /// <summary>The zones on the bones of a Bot made in the Editor, its model's frames played by hand.</summary>
    public sealed class ZonesOnBonesTests
    {
        const double Frame = 1.0 / 60.0;            // make_zones.gd FRAME

        // make_zones.gd BONES: what bone_position() gives for the zones and the aim assist
        static readonly string[] Bones =
        {
            "head", "neck", "spine1", "spine2", "spine3", "pelvis", "upperarm_l", "upperarm_r", "lowerarm_l", "lowerarm_r",
            "hand_l", "hand_r", "thigh_l", "thigh_r", "calf_l", "calf_r", "foot_l", "foot_r", "ball_l", "ball_r",
        };

        // The GLB's own pose (the same nodes in both engines) and Unity's float32 against Godot's: a tenth of a millimetre.
        const float RestNear = 1e-4f;
        // A posed bone or zone: the same clips at the same times (CharacterAnimTree is Godot's tree to the frame), mixed by
        // Mecanim instead of Godot's AnimationMixer: 2 cm.
        const float PoseNear = 0.02f;
        // The arms of a sprint: these bones as far from the trunk's as in the aim's pose, and the hands from each other.
        static readonly string[] Arms = { "upperarm_l", "upperarm_r", "lowerarm_l", "lowerarm_r", "hand_l", "hand_r" };
        static readonly string[] Trunk = { "neck", "spine2", "spine3" };

        // A capsule's axis and the head's up: within 5 degrees of Godot's.
        const float AxisDeg = 5f;
        // Loading his gun, the head: it goes down to the gun no farther (Godot's went 30 degrees down and 7 cm off).
        const float LoadsDeg = 10f;

        // (recorded at the speeds of that day: these runs are played at them; the game's own: FighterSpeedsTests)
        IDisposable speeds;

        [OneTimeSetUp]
        public void AtTheSpeedsOfTheRecording() => speeds = FighterMotion.Speeds(4.6, 5.5, 1.6, 0.7, 0.7);

        [OneTimeTearDown]
        public void BackToTheGamesSpeeds() => speeds.Dispose();

        GameObject parent;
        MotionWorld world;
        readonly List<Bot> bots = new List<Bot>();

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

        [SetUp]
        public void MakeTheStage()
        {
            Services.Reset();
            Services.Register<IAudio>(new Quiet());
            parent = new GameObject(nameof(ZonesOnBonesTests));
            world = GreyboxMap.NewMotionWorld();
            bots.Clear();
        }

        [TearDown]
        public void RemoveTheStage()
        {
            Object.DestroyImmediate(parent);
            Physics.SyncTransforms();
            Services.Reset();
        }

        // make_zones.gd _case's bot: setup_fighter("default", DEFAULT_PICK) at the origin, reset_for_round, turned `yaw`
        Bot NewBot(double yaw)
        {
            Bot b = Bot.Create(parent.transform, world, "default", CharacterModel.GunModel(Weapons.DEFAULT_PICK));
            Assert.That(b.Model, Is.Not.Null, "the bot drawn as the character model (Resources/Art/character)");
            b.ResetForRound(Vector3.zero, yaw);
            bots.Add(b);
            return b;
        }

        // make_zones.gd's _ready_until 0: the gun carried low unless aiming. Revive (reset_for_round) holds it up for half a
        // second of the wall clock (CharacterLocomotion.Revive: the model's clock is Time.realtimeSinceStartup).
        static void LetTheGunDown() => System.Threading.Thread.Sleep(600);

        // One physics tick of the model (fighter.gd's model calls: model.sprint, model.aiming, update_locomotion), then its
        // frame (the AnimationTree's process, the skeleton's update), as CharacterModel's Update and LateUpdate play them.
        static void Play(CharacterModel m, GVec2 v, Stance stance, bool onFloor, bool sprint, bool aiming)
        {
            m.Tick(v, stance, onFloor, sprint, aiming, Frame);
            m.Animate((float)Frame);
            m.EvaluateGraph();
            m.UpdateSkeleton();
        }

        static string Mm(float metres) => (metres * 1000f).ToString("F1", CultureInfo.InvariantCulture) + " mm";

        // The angle between two directions in degrees, in doubles from the cross and dot products: exact near 0, where
        // Vector3.Angle's float acos cannot tell 0.02 deg (a dot one float step under 1) from parallel
        static float Degrees(Vector3 a, Vector3 b)
        {
            double ax = a.x, ay = a.y, az = a.z, bx = b.x, by = b.y, bz = b.z;
            double cx = ay * bz - az * by, cy = az * bx - ax * bz, cz = ax * by - ay * bx;
            return (float)(Math.Atan2(Math.Sqrt(cx * cx + cy * cy + cz * cz), ax * bx + ay * by + az * bz) * 180.0 / Math.PI);
        }

        // --- _build_hitboxes -----------------------------------------------------------------------------------------

        [Test]
        public void ANewFightersCapsulesAreSizedOnTheGlbsOwnBonesAsGodotSizesThem()
        {
            GDict built = ZonesGolden.Obj(ZonesGolden.Load()["built"]);
            GDict bones = ZonesGolden.Obj(built["bones"]);
            GDict heights = ZonesGolden.Obj(built["heights"]);
            Bot b = NewBot(0.0);
            CharacterModel m = b.Model;
            foreach (string bone in Bones)
                Assert.That((m.BonePosition(bone) - ZonesGolden.U(bones[bone])).magnitude, Is.LessThanOrEqualTo(RestNear),
                    bone + ": the GLB's own pose, as Godot's skeleton has it before any clip");
            for (int i = 0; i < FighterRules.HITBOX_DEFS.Count; i++)
            {
                HitboxDef h = FighterRules.HITBOX_DEFS[i];
                Assert.That(HitZone.BuiltHeight(m, i), Is.EqualTo(ZonesGolden.F(heights[h.Key])).Within(RestNear), h.Key + "'s height");
            }
        }

        [Test]
        public void UntilTheModelsFirstPoseTheStandInSkeletonPlacesTheZones()
        {
            Bot b = NewBot(0.0);
            Assert.That(b.Model.HasPose, Is.False, "the model not posed yet (no Animator runs in the Editor)");
            Assert.That(b.ZonesOnBones, Is.False, "no pose yet");
            for (int i = 0; i < FighterRules.HITBOX_DEFS.Count; i++)
            {
                StandInSkeleton.Zone(Stance.Stand, i, out GVec3 centre, out _, out _, out _);
                Vector3 want = b.transform.TransformPoint(GodotSpace.ToUnity(centre));
                Assert.That((b.ZoneAt(i).transform.position - want).magnitude, Is.LessThanOrEqualTo(1e-4f), b.ZoneAt(i).Key);
            }
        }

        // --- _update_hitboxes ----------------------------------------------------------------------------------------

        [Test]
        public void FromTheFirstPoseEveryZoneStandsOnTheModelsBonesEveryFrame()
        {
            Bot b = NewBot(0.4);
            CharacterModel m = b.Model;
            var built = new float[FighterRules.HITBOX_DEFS.Count];
            for (int i = 0; i < built.Length; i++)
                built[i] = HitZone.BuiltHeight(m, i);            // (the GLB's own pose, before any clip)
            LetTheGunDown();
            var run = new GVec2(0f, 4.6f);
            for (int f = 1; f <= 40; f++)
            {
                Play(m, run, Stance.Stand, true, false, true);
                Assert.That(b.ZonesOnBones, Is.True, "frame " + f + ": on the bones from the first pose on");
                for (int i = 0; i < FighterRules.HITBOX_DEFS.Count; i++)
                {
                    HitboxDef h = FighterRules.HITBOX_DEFS[i];
                    Transform t = b.ZoneAt(i).transform;
                    bool turned = HitZone.OnModel(m, i, out Vector3 centre, out Vector3 axis);
                    Assert.That((t.position - centre).magnitude, Is.LessThanOrEqualTo(1e-5f), "frame " + f + " " + h.Key + "'s centre");
                    Assert.That(turned, Is.EqualTo(!h.Sphere), h.Key);
                    if (turned)
                        Assert.That(Degrees(t.up, axis), Is.LessThanOrEqualTo(0.01f), "frame " + f + " " + h.Key + " along its bones");
                    if (!h.Sphere)
                        Assert.That(((CapsuleCollider)b.ZoneAt(i).GetComponent<Collider>()).height, Is.EqualTo(built[i]).Within(1e-5f),
                            h.Key + ": the height it was built with");
                }
            }
            // the head's sphere: HEAD_LIFT along head_up() over the head bone; head_position() and chest_position() are the zones
            Vector3 head = m.BonePosition("head") + m.HeadUp() * (float)FighterRules.HEAD_LIFT;
            Assert.That((b.HeadPosition() - head).magnitude, Is.LessThanOrEqualTo(1e-5f), "head_position()");
            Vector3 chest = (m.BonePosition("spine2") + m.BonePosition("spine3")) * 0.5f;
            Assert.That((b.ChestPosition() - chest).magnitude, Is.LessThanOrEqualTo(1e-5f), "chest_position()");
            // model.muzzle_position(), head_up() and bone_position() are the model's own now
            Assert.That(b.MuzzlePosition(), Is.EqualTo(m.MuzzlePosition()), "muzzle_position()");
            Assert.That(b.HeadUp(), Is.EqualTo(m.HeadUp()), "head_up()");
            foreach (string bone in new[] { "foot_l", "foot_r", "pelvis", "upperarm_l", "upperarm_r", "hand_r" })
                Assert.That(b.BonePosition(bone), Is.EqualTo(m.BonePosition(bone)), "bone_position(" + bone + ")");
            // the body's own turn is in the bones: a tick (its PlaceHitZones) no longer turns the zones on the body
            b.Frozen = true;                        // (no brain without an arena)
            var before = new Vector3[FighterRules.HITBOX_DEFS.Count];
            for (int i = 0; i < before.Length; i++)
                before[i] = b.transform.InverseTransformPoint(b.ZoneAt(i).transform.position);
            b.Tick();
            for (int i = 0; i < before.Length; i++)
                Assert.That((b.transform.InverseTransformPoint(b.ZoneAt(i).transform.position) - before[i]).magnitude,
                    Is.LessThanOrEqualTo(1e-5f), b.ZoneAt(i).Key + ": a tick leaves the zones on the body where the last frame put them");
        }

        [Test]
        public void TheZonesFollowTheDrawnBodyAsItRuns()
        {
            Bot b = NewBot(0.0);
            CharacterModel m = b.Model;
            LetTheGunDown();
            float lo = float.MaxValue, hi = float.MinValue, footLo = float.MaxValue, footHi = float.MinValue;
            for (int f = 1; f <= 90; f++)
            {
                Play(m, new GVec2(0f, 4.6f), Stance.Stand, true, false, true);
                if (f < 30)
                    continue;
                float y = b.HeadPosition().y;
                lo = Math.Min(lo, y);
                hi = Math.Max(hi, y);
                float z = b.transform.InverseTransformPoint(b.ZoneAt(14).transform.position).z;     // foot_l along the run
                footLo = Math.Min(footLo, z);
                footHi = Math.Max(footHi, z);
            }
            Assert.That(hi - lo, Is.GreaterThan(0.01f), "the run's bob moves the head's zone: " + Mm(hi - lo));
            Assert.That(footHi - footLo, Is.GreaterThan(0.3f), "the stride moves the foot's zone: " + Mm(footHi - footLo));
        }

        [Test]
        public void AFrameOfTheZonesOnTheBonesAllocatesNothing()
        {
            Bot b = NewBot(0.0);
            CharacterModel m = b.Model;
            var v = new GVec2(0f, 4.6f);
            for (int f = 0; f < 5; f++)
                Play(m, v, Stance.Stand, true, false, true);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
                Play(m, v, Stance.Stand, true, false, true);
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(after - before, Is.EqualTo(0L), "bytes allocated by 60 frames of the model and its zones");
        }

        // --- the Godot game's zones (make_zones.gd) ----------------------------------------------------------------

        [TestCaseSource(typeof(ZonesGolden), nameof(ZonesGolden.CaseIds))]
        public void TheBotsZonesStandWhereGodotsStandInThePose(string id)
        {
            GDict c = ZonesGolden.Case(id);
            Bot b = NewBot(ZonesGolden.F(c["yaw"]));
            CharacterModel m = b.Model;
            m.Locomotion.Weight.Off = true;
            LetTheGunDown();
            List<object> v = ZonesGolden.List(c["v"]);
            var vel = new GVec2(ZonesGolden.F(v[0]), ZonesGolden.F(v[1]));
            var stance = (Stance)ZonesGolden.I(c["stance"]);
            bool onFloor = ZonesGolden.B(c["floor"]), sprint = ZonesGolden.B(c["sprint"]), aiming = ZonesGolden.B(c["aiming"]);
            bool jump = ZonesGolden.B(c["jump"]);
            int reloadAt = ZonesGolden.I(c["reload_at"]);
            float reloadS = ZonesGolden.F(c["reload_s"]);
            var rows = new Dictionary<int, GDict>();
            int last = 0;
            // (the gun low: he stands as one who aims, no arm hangs; and so he does while his hands load it, ReloadTests)
            bool loads = id == "reload";
            foreach (object o in ZonesGolden.List((id == "stand_idle" || loads ? ZonesGolden.Case("stand_aim") : c)["rows"]))
            {
                GDict row = ZonesGolden.Obj(o);
                int frame = ZonesGolden.I(row["frame"]);
                rows[frame] = row;
                last = Math.Max(last, frame);
            }
            bool aimsArms = id == "sprint";
            GDict aimed = ZonesGolden.Obj(ZonesGolden.Obj(ZonesGolden.List(ZonesGolden.Case("stand_aim")["rows"])[0])["bones"]);
            Assert.That(rows.Count, Is.GreaterThan(0), id + ": its rows");
            float worstBone = 0f, worstZone = 0f, worstAxis = 0f, worstUp = 0f;
            string worstBoneAt = "", worstZoneAt = "";
            var failures = new List<string>();
            for (int f = 1; f <= last; f++)
            {
                if (f == 1 && jump)
                    m.OnJump();
                if (reloadAt > 0 && f == reloadAt)
                    m.PlayReload(reloadS);
                Play(m, vel, stance, onFloor, sprint, aiming);
                if (!rows.TryGetValue(f, out GDict row))
                    continue;
                string at = id + " frame " + f;
                GDict bones = ZonesGolden.Obj(row["bones"]);
                if (aimsArms)
                {
                    foreach (string arm in Arms)
                        foreach (string trunk in Trunk)
                            Assert.That(Vector3.Distance(m.BonePosition(arm), m.BonePosition(trunk)),
                                Is.EqualTo(Vector3.Distance(ZonesGolden.U(aimed[arm]), ZonesGolden.U(aimed[trunk]))).Within(PoseNear),
                                at + ": " + arm + " off " + trunk + " as in the aim's pose");
                    Assert.That(Vector3.Distance(m.BonePosition("hand_l"), m.BonePosition("hand_r")),
                        Is.EqualTo(Vector3.Distance(ZonesGolden.U(aimed["hand_l"]), ZonesGolden.U(aimed["hand_r"]))).Within(PoseNear),
                        at + ": both hands round the gun");
                }
                foreach (string bone in Bones)
                {
                    if ((aimsArms || loads) && Array.IndexOf(Arms, bone) >= 0)
                        continue;
                    float d = (m.BonePosition(bone) - ZonesGolden.U(bones[bone])).magnitude;
                    if (d > worstBone)
                    {
                        worstBone = d;
                        worstBoneAt = at + " " + bone;
                    }
                }
                worstUp = Math.Max(worstUp, Degrees(m.HeadUp(), ZonesGolden.U(row["head_up"])));
                GDict zones = ZonesGolden.Obj(row["zones"]);
                for (int i = 0; i < FighterRules.HITBOX_DEFS.Count; i++)
                {
                    HitboxDef h = FighterRules.HITBOX_DEFS[i];
                    if ((aimsArms || loads) && Array.IndexOf(Arms, h.BoneA) >= 0)
                        continue;
                    GDict z = ZonesGolden.Obj(zones[h.Key]);
                    Transform t = b.ZoneAt(i).transform;
                    float d = (t.position - ZonesGolden.U(z["centre"])).magnitude;
                    if (d > worstZone)
                    {
                        worstZone = d;
                        worstZoneAt = at + " " + h.Key;
                    }
                    if (d > PoseNear)
                        failures.Add(at + " " + h.Key + " " + Mm(d) + " off");
                    if (!h.Sphere)
                    {
                        worstAxis = Math.Max(worstAxis, Degrees(t.up, ZonesGolden.U(z["axis"])));
                        Assert.That(((CapsuleCollider)b.ZoneAt(i).GetComponent<Collider>()).height,
                            Is.EqualTo(ZonesGolden.F(z["height"])).Within(RestNear), at + " " + h.Key + ": Godot's built height");
                    }
                    Assert.That(ZonesGolden.F(z["radius"]), Is.EqualTo((float)h.Radius), at + " " + h.Key + "'s radius");
                }
                Assert.That((b.HeadPosition() - ZonesGolden.U(row["head_position"])).magnitude, Is.LessThanOrEqualTo(PoseNear),
                    at + ": head_position()");
                Assert.That((b.ChestPosition() - ZonesGolden.U(row["chest_position"])).magnitude, Is.LessThanOrEqualTo(PoseNear),
                    at + ": chest_position()");
            }
            Debug.Log("WolfArena test: ZONES " + id + ": bones at most " + Mm(worstBone) + " off Godot's (" + worstBoneAt
                + "), zones " + Mm(worstZone) + " (" + worstZoneAt + "), axes " + worstAxis.ToString("F2", CultureInfo.InvariantCulture)
                + " deg, the head's up " + worstUp.ToString("F2", CultureInfo.InvariantCulture) + " deg");
            Assert.That(failures, Is.Empty, id + ": zones more than " + Mm(PoseNear) + " off Godot's");
            Assert.That(worstAxis, Is.LessThanOrEqualTo(AxisDeg), id + ": a capsule's axis off Godot's (deg)");
            Assert.That(worstUp, Is.LessThanOrEqualTo(loads ? LoadsDeg : AxisDeg), id + ": the head's up off Godot's (deg)");
        }
    }

    /// <summary>
    /// Shots at the zones on the bones (fighter.gd perform_shot against _update_hitboxes' zones): the greybox's counted
    /// match of FighterCombatTests, the bot's model posed by hand.
    /// </summary>
    public sealed class ZonesOnBonesShotTests : ArenaFightFixture
    {
        bool ShootAt(Vector3 target)
        {
            Player p = arena.Player;
            p.Weapon().Cooldown = 0.0;
            Vector3 from = p.EyePosition();
            Vector3 dir = (target - from).normalized;
            p.FocusDir = GodotSpace.ToGodot(dir);
            p.FocusPellets = 1;
            p.FocusSpread = 0.0;
            return p.PerformShot(from, dir);
        }

        // `frames` ticks and frames of the bot's model alone (the bot stands where it is), as make_zones.gd plays it
        static void Pose(Bot b, GVec2 v, Stance stance, bool sprint, bool aiming, int frames)
        {
            CharacterModel m = b.Model;
            Assert.That(m, Is.Not.Null, "the bot drawn as the character model");
            for (int f = 0; f < frames; f++)
            {
                m.Tick(v, stance, true, sprint, aiming, 1.0 / 60.0);
                m.Animate(1f / 60f);
                m.EvaluateGraph();
                m.UpdateSkeleton();
            }
            Assert.That(b.ZonesOnBones, Is.True);
            Physics.SyncTransforms();
        }

        static HitZone Zone(FighterBase f, string key)
        {
            for (int i = 0; i < FighterRules.HITBOX_DEFS.Count; i++)
                if (f.ZoneAt(i).Key == key)
                    return f.ZoneAt(i);
            throw new KeyNotFoundException(key);
        }

        // (the Godot game's sprint took the head 25 cm away from the stand-in's; now he leans from the hips and stays where he
        // can be hit online, CharacterWeight.Centre: both places are his head)
        [Test]
        public void TheDrawnHeadOfASprintingBodyIsAHeadshotAndSoIsWhereTheStandInsHeadIs()
        {
            Player p = arena.Player;
            Bot b = BotAhead(10f);
            p.HoldFire = false;
            // facing 0: side-on to the player (who looks along +X), so the sprint's lean goes across the shot's line, not
            // along it (a body leaning at the player keeps its drawn head on the line to where the stand-in's was)
            b.ResetForRound(b.transform.localPosition, 0.0);
            b.EndlessHp = true;
            Physics.SyncTransforms();
            var hits = RecordHits();
            // the stand-in's head of a standing body, before the pose
            Vector3 standIn = b.HeadPosition();
            Pose(b, new GVec2(0f, 5.5f), Stance.Stand, true, false, 70);       // make_zones.gd "sprint": the body leans in
            Vector3 drawn = b.HeadPosition();
            Assert.That((drawn - standIn).magnitude, Is.InRange(0.01f, (float)FighterRules.HEAD_RADIUS),
                "the sprint's head is drawn within the stand-in's (" + drawn.ToString("F3") + " against " + standIn.ToString("F3") + ")");
            Assert.That(ShootAt(drawn), Is.True);
            Assert.That(hits.Count, Is.EqualTo(1), "the drawn head is hit");
            Assert.That(hits[0].Head, Is.True, "a headshot");
            hits.Clear();
            Assert.That(ShootAt(standIn), Is.True);
            Assert.That(hits.Count == 1 && hits[0].Head, Is.True, "a headshot where the server has the head too");
            hits.Clear();
            // the zone is on the drawn head: past it there is none (to the right, where the line from the muzzle passes it too)
            Vector3 past = Vector3.Cross(Vector3.up, drawn - p.EyePosition()).normalized;
            ShootAt(drawn + past * ((float)FighterRules.HEAD_RADIUS + 0.03f));
            Assert.That(hits.Count == 0 || !hits[0].Head, Is.True, "no headshot where the head is not drawn");
        }

        [Test]
        public void ALyingBodysCalfIsALimbHitAndItsHeadAHeadshot()
        {
            Player p = arena.Player;
            Bot b = BotAhead(10f);
            p.HoldFire = false;
            b.ResetForRound(b.transform.localPosition, 0.0);       // facing 0: lying side-on to the player (who looks along +X)
            b.EndlessHp = true;
            Pose(b, new GVec2(0f, 0f), Stance.Prone, false, false, 120);
            Assert.That(b.HeadPosition().y - b.transform.position.y, Is.LessThan(0.5f), "the head's zone on the ground");
            var hits = RecordHits();
            Assert.That(ShootAt(b.HeadPosition()), Is.True);
            Assert.That(hits.Count, Is.EqualTo(1));
            Assert.That(hits[0].Head, Is.True, "the lying head's zone: a headshot");
            hits.Clear();
            Physics.SyncTransforms();
            Vector3 eye = p.EyePosition();
            Vector3 calf = Zone(b, "calf_r").transform.position;
            Assert.That(p.Trace(eye, (calf - eye).normalized, 50f, Layers.HitscanMask, out RaycastHit hit), Is.True);
            HitZone first = HitZone.Of(hit.collider);
            Assert.That(first, Is.Not.Null, "the line meets a zone of the lying body");
            Assert.That(first.Owner, Is.SameAs(b));
            Assert.That(first.Zone, Is.EqualTo("limb"), "a leg's zone (" + first.Key + ")");
            Assert.That(ShootAt(calf), Is.True);
            Assert.That(hits.Count, Is.EqualTo(1));
            Assert.That(hits[0].Head, Is.False, "a limb hit");
        }
    }
}
