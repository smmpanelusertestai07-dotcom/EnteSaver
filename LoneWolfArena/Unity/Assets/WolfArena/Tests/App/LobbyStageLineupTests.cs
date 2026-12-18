// sp-lineup lane, tests only (PlayMode, WolfArena.App.Tests): the group's line-up on the lobby's 3D stage
// (App/Scenes/LobbyStage.Lineup.cs) as lobby.gd has it: _build_lineup (LineUp, hidden: Platform_0 under the hero and
// Platform_1 .. 3 on the member spots, each with its disc, ring, top ring and pool), _build_member_lights (MemberLight_1 .. 3
// under GroupMembers, each lighting its own member only), show_group_members' models (_add_member: GroupModel_<n> on his
// spot, turned toward the middle, scaled in to MEMBER_SCALE with TRANS_BACK; _drop_member: GroupModelGone scaled out,
// then freed; an outfit worn in place; no shadow), _sync_member_lights (on while the place is taken, from MEDIUM up),
// _sync_lineup (the hex podium and the yard's emblem out, the hero down onto his platform, the key light's cone and the
// fill light for the row, each platform scaled in or out) and _main_view's frame for the row (CAM_GROUP_*), the plates'
// anchors on the lobby's panel, and a frame of the row that allocates nothing. The hero and the members are the capsule
// stand-ins (LobbyStage.NewHero and NewMember left null).
using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    public class LobbyStageLineupTests
    {
        const double FRAME = 1.0 / 60.0;

        Func<Transform, ICharacterModel> heroWas;
        Func<Transform, string, ICharacterModel> memberWas;
        float yawWas;
        Material skyWas;
        bool fogWas;
        AmbientMode ambientModeWas;
        Color ambientWas;
        SphericalHarmonicsL2 probeWas;
        GameObject parent;
        Camera camera;
        LobbyStage stage;

        [SetUp]
        public void SetUp()
        {
            heroWas = LobbyStage.NewHero;
            memberWas = LobbyStage.NewMember;
            yawWas = LobbyStage.HeroYaw;
            skyWas = RenderSettings.skybox;
            fogWas = RenderSettings.fog;
            ambientModeWas = RenderSettings.ambientMode;
            ambientWas = RenderSettings.ambientLight;
            probeWas = RenderSettings.ambientProbe;
            LobbyStage.NewHero = null;
            LobbyStage.NewMember = null;
            LobbyStage.HeroYaw = LobbyStage.MODEL_YAW;
            parent = new GameObject("LobbyStageLineupTests");
            camera = new GameObject("LineupCamera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(parent.transform, false);
            camera.aspect = 16f / 9f;
        }

        [TearDown]
        public void TearDown()
        {
            stage?.Dispose();
            stage = null;
            Object.DestroyImmediate(parent);
            RenderSettings.skybox = skyWas;
            RenderSettings.fog = fogWas;
            RenderSettings.ambientMode = ambientModeWas;
            RenderSettings.ambientLight = ambientWas;
            RenderSettings.ambientProbe = probeWas;
            LobbyStage.NewHero = heroWas;
            LobbyStage.NewMember = memberWas;
            LobbyStage.HeroYaw = yawWas;
        }

        void Build(int graphics = 2) => stage = LobbyStage.Build(parent.transform, camera, "", graphics, true);

        static List<(string id, int slot, string bundle)> Row(params (string id, int slot, string bundle)[] members) =>
            new List<(string id, int slot, string bundle)>(members);

        /// <summary>show_group_members' 3D part and _sync_lineup(true), as the lobby asks for them on a group change.</summary>
        void Show(params (string id, int slot, string bundle)[] members)
        {
            stage.ShowMembers(Row(members));
            stage.SyncLineup(stage.MemberCount > 0, true);
        }

        void Steps(double seconds)
        {
            int n = (int)Math.Ceiling(seconds / FRAME) + 1;
            for (int i = 0; i < n; i++)
                stage.StepLineup(FRAME, true);
        }

        Transform Platform(int i) => stage.LineUp.transform.Find("Platform_" + i);

        static Color Col(GColor c) => new Color(c.r, c.g, c.b, c.a);

        Light LightNamed(string name) => Array.Find(stage.Lights, l => l != null && l.name == name);

        static void Near(Vector3 got, Vector3 want, string what) =>
            Assert.That(Vector3.Distance(got, want), Is.LessThan(1e-4f), what + ": " + got + " against " + want);

        // ---------------------------------------------------------------- built once, hidden

        [Test]
        public void TheRowIsBuiltHiddenWithItsPlatformsAndTheMembersLights()
        {
            Build();
            Assert.That(stage.LineUp, Is.Not.Null);
            Assert.That(stage.LineUp.name, Is.EqualTo("LineUp"));
            Assert.That(stage.LineUp.activeSelf, Is.False, "hidden until the row stands");
            Assert.That(stage.LineupOn, Is.False);
            for (int i = 0; i <= LineupRules.SPOTS; i++)
            {
                Transform p = Platform(i);
                Assert.That(p, Is.Not.Null, "Platform_" + i);
                Assert.That(p.gameObject.activeSelf, Is.False, "Platform_" + i + " hidden");
                foreach (string part in new[] { "Disc", "Ring", "TopRing" })
                    Assert.That(p.Find(part), Is.Not.Null, "Platform_" + i + " " + part);
                GVec3 spot = i == 0 ? GVec3.ZERO : LineupRules.MEMBER_SPOTS[i - 1];
                Near(p.localPosition, GodotSpace.ToUnity(new GVec3(spot.x, 0f, spot.z)), "Platform_" + i + " on its spot");
                foreach (Renderer r in p.GetComponentsInChildren<Renderer>(true))
                    Assert.That(r.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), r.name + ": a low disc casts no shadow");
            }
            Assert.That(stage.GroupView, Is.Not.Null);
            Assert.That(stage.GroupView.name, Is.EqualTo("GroupMembers"));
            for (int i = 0; i < LineupRules.SPOTS; i++)
            {
                Light l = stage.MemberLights[i];
                Assert.That(l, Is.Not.Null);
                Assert.That(l.name, Is.EqualTo("MemberLight_" + (i + 1)));
                Assert.That(l.transform.parent, Is.SameAs(stage.GroupView.transform));
                Assert.That(l.gameObject.activeSelf, Is.False, "built once and hidden until his place is taken");
                Assert.That(l.type, Is.EqualTo(LightType.Spot));
                Assert.That(l.color, Is.EqualTo(Col(LineupRules.MEMBER_COLORS[i])), "his spot's colour");
                Assert.That(l.spotAngle, Is.EqualTo(LineupRules.MEMBER_LIGHT_ANGLE * 2f), "Godot's spot_angle is half the cone");
                Assert.That(l.range, Is.EqualTo(LineupRules.MEMBER_LIGHT_RANGE));
                Assert.That(l.shadows, Is.EqualTo(LightShadows.None), "unshadowed");
                Assert.That(l.cullingMask, Is.EqualTo(1 << (LobbyStage.MEMBER_LAYER + i)), "it lights his member alone");
                GVec3 at = LineupRules.MemberLightAt(i);
                Near(l.transform.localPosition, GodotSpace.ToUnity(at), "MemberLight_" + (i + 1) + " outside his spot");
            }
            Assert.That(stage.MemberCount, Is.Zero);
        }

        // ---------------------------------------------------------------- joining

        [Test]
        public void AMemberWhoJoinsStandsOnHisSpotScaledInAndTheRowStands()
        {
            Build();
            Transform hexPodium = stage.Root.transform.Find("HexPodium");
            Assert.That(hexPodium, Is.Not.Null);
            Assert.That(hexPodium.gameObject.activeSelf, Is.True, "alone: the hexagonal podium");
            Transform hero = stage.Hero.Root.transform.parent;
            Assert.That(hero.localPosition.y, Is.EqualTo(LobbyStage.PODIUM_TOP), "on the podium");

            Show(("ann", 0, "default"));
            Assert.That(stage.MemberCount, Is.EqualTo(1));
            Transform ann = stage.MemberHolder("ann");
            Assert.That(ann, Is.Not.Null);
            Assert.That(ann.name, Is.EqualTo("GroupModel_1"));
            Assert.That(ann.parent, Is.SameAs(stage.GroupView.transform));
            Near(ann.localPosition, GodotSpace.ToUnity(LineupRules.MEMBER_SPOTS[0]), "the first spot: on the hero's right");
            Assert.That(Quaternion.Angle(ann.localRotation, Quaternion.Euler(0f, GodotSpace.YawToUnityDeg(LineupRules.MEMBER_YAWS[0]), 0f)),
                Is.LessThan(0.01f), "turned a little toward the middle");
            Assert.That(ann.localScale.x, Is.EqualTo(LineupRules.GONE_SCALE).Within(1e-6f), "scaled in from 0.01");
            var model = stage.MemberModel("ann") as CapsuleHero;
            Assert.That(model, Is.Not.Null, "the capsule stands in without the character's GLB");
            Assert.That(model.Bundle, Is.EqualTo("default"), "in his outfit");
            Assert.That(model.LobbyPlays, Is.EqualTo(1), "play_lobby");
            foreach (Renderer r in ann.GetComponentsInChildren<Renderer>(true))
            {
                Assert.That(r.gameObject.layer, Is.EqualTo(LobbyStage.MEMBER_LAYER), r.name + ": his light's layer");
                Assert.That(r.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), r.name + ": no shadow (the phone's budget)");
            }

            // _sync_lineup: the row stands
            Assert.That(stage.LineupOn, Is.True);
            Assert.That(stage.LineUp.activeSelf, Is.True);
            Assert.That(hexPodium.gameObject.activeSelf, Is.False, "the hexagonal podium gives way to the round platforms");
            Transform emblem = stage.Backdrop != null ? stage.Backdrop.transform.Find("YardEmblem") : null;
            if (emblem != null)
                Assert.That(emblem.gameObject.activeSelf, Is.False, "the yard's emblem steps out of the gap beside the hero");
            Assert.That(hero.localPosition.y, Is.EqualTo(LineupRules.LINEUP_TOP), "the hero steps down onto his platform");
            Light key = LightNamed("KeyLight"), fill = LightNamed("FillLight");
            Assert.That(key, Is.Not.Null);
            Assert.That(key.spotAngle, Is.EqualTo(LineupRules.KEY_ANGLE[1] * 2f), "the key's cone takes the whole row");
            Assert.That(fill, Is.Not.Null);
            GVec3 fp = LineupRules.FILL_POS[1];
            Near(fill.transform.localPosition, GodotSpace.ToUnity(fp), "the fill in front of the row's middle");
            Assert.That(fill.range, Is.EqualTo(LineupRules.FILL_RANGE[1]));
            Assert.That(Platform(0).gameObject.activeSelf && Platform(1).gameObject.activeSelf, Is.True, "the hero's and ANN's");
            Assert.That(Platform(2).gameObject.activeSelf || Platform(3).gameObject.activeSelf, Is.False, "the free places stay empty");
            Assert.That(Platform(1).localScale, Is.EqualTo(new Vector3(LineupRules.GONE_SCALE, 1f, LineupRules.GONE_SCALE)),
                "scaled in across");
            Assert.That(stage.MemberLights[0].gameObject.activeSelf, Is.True, "his light from MEDIUM up");
            Assert.That(stage.MemberLights[1].gameObject.activeSelf || stage.MemberLights[2].gameObject.activeSelf, Is.False);

            Steps(LineupRules.MEMBER_IN_S);
            Assert.That(ann.localScale.x, Is.EqualTo(LineupRules.MEMBER_SCALE).Within(1e-6f), "a touch smaller than the hero");
            Assert.That(Platform(1).localScale, Is.EqualTo(Vector3.one), "the platform at full size");
            Assert.That(stage.GroupView.activeSelf, Is.True);
        }

        [Test]
        public void TheMembersLightsFollowTheGraphicsLevel()
        {
            Build(graphics: 0);
            Show(("ann", 0, "default"), ("bob", 2, "default"));
            Assert.That(Array.TrueForAll(stage.MemberLights, l => !l.gameObject.activeSelf), Is.True,
                "LOW: the row keeps its platforms' colours only");
            stage.SetQuality(1, true);
            Assert.That(stage.MemberLights[0].gameObject.activeSelf, Is.True, "MEDIUM: ANN's place is taken");
            Assert.That(stage.MemberLights[1].gameObject.activeSelf, Is.False, "nobody on the second spot");
            Assert.That(stage.MemberLights[2].gameObject.activeSelf, Is.True, "BOB on the third");
            Transform bob = stage.MemberHolder("bob");
            Assert.That(bob.name, Is.EqualTo("GroupModel_3"));
            foreach (Renderer r in bob.GetComponentsInChildren<Renderer>(true))
                Assert.That(r.gameObject.layer, Is.EqualTo(LobbyStage.MEMBER_LAYER + 2), "MemberLight_3's layer");
            stage.SetQuality(0, true);
            Assert.That(stage.MemberLights[0].gameObject.activeSelf || stage.MemberLights[2].gameObject.activeSelf, Is.False);
            Assert.That(stage.GraphicsLevel, Is.Zero);
        }

        // ---------------------------------------------------------------- leaving

        [UnityTest]
        public IEnumerator AMemberWhoLeavesScalesOutAndTheOthersKeepTheirPlaces()
        {
            Build();
            Show(("ann", 0, "default"), ("bob", 1, "default"), ("cat", 2, "default"));
            Steps(0.5);
            Transform bob = stage.MemberHolder("bob");
            Transform cat = stage.MemberHolder("cat");
            Assert.That(Platform(2).gameObject.activeSelf, Is.True, "BOB's platform");

            // BOB leaves (or goes offline and the group drops him)
            Show(("ann", 0, "default"), ("cat", 2, "default"));
            Assert.That(stage.MemberCount, Is.EqualTo(2), "out of the row at once");
            Assert.That(stage.LeavingCount, Is.EqualTo(1));
            Assert.That(bob.name, Is.EqualTo("GroupModelGone"));
            Assert.That(stage.MemberHolder("cat"), Is.SameAs(cat), "CAT keeps his model and his spot");
            Assert.That(stage.MemberSlot("cat"), Is.EqualTo(2));
            Assert.That(stage.MemberLights[1].gameObject.activeSelf, Is.False, "BOB's light off");
            Assert.That(Platform(2).gameObject.activeSelf, Is.True, "his platform scales out first");
            stage.StepLineup(LineupRules.MEMBER_OUT_S * 0.3, true);
            Assert.That(bob.localScale.x, Is.GreaterThan(LineupRules.MEMBER_SCALE), "TRANS_BACK in: a little swell first");
            stage.StepLineup(LineupRules.MEMBER_OUT_S * 0.5, true);
            Assert.That(bob.localScale.x, Is.LessThan(LineupRules.MEMBER_SCALE).And.GreaterThan(LineupRules.GONE_SCALE),
                "then on his way out");
            Steps(LineupRules.MEMBER_OUT_S * 0.3);
            Assert.That(stage.LeavingCount, Is.Zero);
            Assert.That(Platform(2).gameObject.activeSelf, Is.False, "then hidden");
            Assert.That(Platform(3).gameObject.activeSelf, Is.True, "CAT's stays");
            yield return null;
            Assert.That(bob == null, Is.True, "freed once scaled out (tween_callback(cm.queue_free))");
            Assert.That(cat != null && cat.gameObject.activeInHierarchy, Is.True);

            // everyone leaves: the row goes down at once, the models scale out
            Show();
            Assert.That(stage.LineupOn, Is.False);
            Assert.That(stage.LineUp.activeSelf, Is.False, "the round platforms go");
            Assert.That(stage.Root.transform.Find("HexPodium").gameObject.activeSelf, Is.True, "the hexagonal podium is back");
            Assert.That(stage.Hero.Root.transform.parent.localPosition.y, Is.EqualTo(LobbyStage.PODIUM_TOP), "the hero on it");
            Assert.That(LightNamed("KeyLight").spotAngle, Is.EqualTo(LineupRules.KEY_ANGLE[0] * 2f), "the key's cone for the hero alone");
            Near(LightNamed("FillLight").transform.localPosition, GodotSpace.ToUnity(LineupRules.FILL_POS[0]), "the fill back");
            Assert.That(LightNamed("FillLight").range, Is.EqualTo(LineupRules.FILL_RANGE[0]));
            Assert.That(stage.LeavingCount, Is.EqualTo(2));
            Steps(LineupRules.MEMBER_OUT_S);
            Assert.That(stage.LeavingCount, Is.Zero);
            yield return null;
            Assert.That(stage.GroupView.transform.childCount, Is.EqualTo(LineupRules.SPOTS), "only the three lights are left");
        }

        [Test]
        public void AMemberWhoComesBackWhileScalingOutGetsANewModel()
        {
            Build();
            Show(("ann", 0, "default"));
            Steps(0.5);
            Transform first = stage.MemberHolder("ann");
            Show();
            Show(("ann", 0, "default"));
            Assert.That(stage.MemberHolder("ann"), Is.Not.SameAs(first), "_add_member again: the old one goes on scaling out");
            Assert.That(stage.LeavingCount, Is.EqualTo(1));
            Assert.That(stage.MemberHolder("ann").localScale.x, Is.EqualTo(LineupRules.GONE_SCALE).Within(1e-6f));
        }

        // ---------------------------------------------------------------- an outfit, one to four

        [Test]
        public void AMembersOutfitIsWornInPlace()
        {
            Build();
            Show(("ann", 0, "default"));
            Steps(0.5);
            Transform ann = stage.MemberHolder("ann");
            Show(("ann", 0, "neon"));
            Assert.That(stage.MemberHolder("ann"), Is.SameAs(ann), "apply_bundle on the same model");
            Assert.That(stage.MemberBundle("ann"), Is.EqualTo("neon"));
            Assert.That(((CapsuleHero)stage.MemberModel("ann")).Bundle, Is.EqualTo("neon"));
            Assert.That(ann.localScale.x, Is.EqualTo(LineupRules.MEMBER_SCALE).Within(1e-6f), "no scale-in again");
            foreach (Renderer r in ann.GetComponentsInChildren<Renderer>(true))
                Assert.That(r.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), "still no shadow");
        }

        [Test]
        public void OneToThreeMembersStandOnTheirOwnSpots()
        {
            Build();
            var all = new (string id, int slot, string bundle)[] { ("ann", 0, "default"), ("bob", 1, "default"), ("cat", 2, "default") };
            for (int n = 0; n <= LineupRules.SPOTS; n++)
            {
                var some = new (string id, int slot, string bundle)[n];
                Array.Copy(all, some, n);
                Show(some);
                Assert.That(stage.MemberCount, Is.EqualTo(n));
                Assert.That(stage.LineupOn, Is.EqualTo(n > 0));
                for (int i = 1; i <= LineupRules.SPOTS; i++)
                    Assert.That(Platform(i).gameObject.activeSelf, Is.EqualTo(i <= n), n + " members: Platform_" + i);
                for (int i = 0; i < n; i++)
                    Assert.That(stage.MemberHolder(all[i].id).name, Is.EqualTo("GroupModel_" + (i + 1)));
                Assert.That(stage.LineUp.activeSelf, Is.EqualTo(n > 0), "the row with the hero and " + n);
            }
        }

        // ---------------------------------------------------------------- the camera's frame

        [Test]
        public void TheCameraFramesTheRowAndTheHeroAloneAgain()
        {
            Build();
            double aspect = stage.Aspect();
            Show(("ann", 0, "default"));
            stage.FrameMainView();
            Assert.That(stage.CameraMoving, Is.True, "over 0.45 s");
            Near(stage.CameraToPos, GodotSpace.ToUnity(LineupRules.GroupView(aspect, LobbyStage.CAM_FOV).pos), "CAM_GROUP_*");
            Near(stage.CameraToLook, GodotSpace.ToUnity(LineupRules.GroupView(aspect, LobbyStage.CAM_FOV).look), "looking a little down");
            stage.StepCamera(1.0);
            Near(camera.transform.position, stage.CameraToPos, "there");
            stage.FrameMainView();
            Assert.That(stage.CameraMoving, Is.False, "the same view: no move");
            stage.FollowViewport();
            Near(camera.transform.position, GodotSpace.ToUnity(LineupRules.GroupView(aspect, LobbyStage.CAM_FOV).pos),
                "a resize keeps the row's frame");
            // the wardrobe's view stays while it is open
            stage.MoveCamera(true);
            stage.StepCamera(1.0);
            Vector3 ward = camera.transform.position;
            Show();
            stage.FrameMainView();
            Assert.That(stage.CameraMoving, Is.False, "no re-frame while WARDROBE is open");
            Assert.That(camera.transform.position, Is.EqualTo(ward));
            stage.MoveCamera(false);
            Near(stage.CameraToPos, GodotSpace.ToUnity(LobbyStage.MainView(aspect).pos), "alone again: the hero's own view");
        }

        // ---------------------------------------------------------------- the wardrobe, the plates' anchors

        [Test]
        public void GroupMembersHideWhileTheWardrobeIsOpen()
        {
            Build();
            Show(("ann", 0, "default"));
            stage.StepLineup(FRAME, false);
            Assert.That(stage.GroupView.activeSelf, Is.False, "the wardrobe's view is the hero's alone");
            stage.SyncLineup(false, false);
            Assert.That(stage.LineupOn, Is.False);
            Assert.That(stage.Root.transform.Find("HexPodium").gameObject.activeSelf, Is.True, "on the hexagonal podium");
            Assert.That(stage.MemberCount, Is.EqualTo(1), "the member still in the group");
            stage.StepLineup(FRAME, true);
            stage.SyncLineup(true, false);
            Assert.That(stage.GroupView.activeSelf && stage.LineupOn, Is.True, "the row stands again");
        }

        [UnityTest]
        public IEnumerator ThePlatesAnchorsAreTheCharactersFeetOnThePanel()
        {
            Build();
            Show(("ann", 0, "default"));
            Steps(0.5);
            stage.FrameMainView();
            stage.StepCamera(1.0);
            var host = new GameObject("LineupPanel");
            host.SetActive(false);
            host.transform.SetParent(parent.transform, false);
            var doc = host.AddComponent<UIDocument>();
            doc.panelSettings = UiRoot.Settings;       // (the app's: a new PanelSettings in the Editor writes a theme asset)
            host.SetActive(true);
            yield return null;
            IPanel panel = doc.rootVisualElement.panel;
            Assert.That(panel, Is.Not.Null);
            Assert.That(stage.PlatePoints("nobody", LineupRules.PLATFORM_R_MEMBER, panel, out _, out _, out _), Is.False,
                "no character by that id");
            Assert.That(stage.PlatePoints(null, LineupRules.PLATFORM_R, null, out _, out _, out _), Is.False, "no panel");
            Assert.That(stage.PlatePoints(null, LineupRules.PLATFORM_R, panel, out Vector2 hl, out Vector2 hf, out Vector2 hr), Is.True,
                "the hero");
            Assert.That(stage.PlatePoints("ann", LineupRules.PLATFORM_R_MEMBER, panel, out Vector2 al, out Vector2 af, out Vector2 ar),
                Is.True, "ANN");
            Assert.That(hl.y, Is.LessThan(hf.y), "lifted: over his feet on the screen");
            Assert.That(hr.y, Is.GreaterThan(hf.y), "his platform's front rim: under his feet (nearer the camera)");
            Assert.That(af.x, Is.GreaterThan(hf.x), "ANN on the hero's right");
            Assert.That(af.y, Is.LessThan(hf.y), "a little behind him: higher on the screen");
            Assert.That(ar.y, Is.GreaterThan(af.y));
            stage.StepLineup(FRAME, false);
            Assert.That(stage.PlatePoints("ann", LineupRules.PLATFORM_R_MEMBER, panel, out _, out _, out _), Is.False,
                "hidden (is_visible_in_tree): no plate");
        }

        // ---------------------------------------------------------------- no allocation

        [Test]
        public void AFrameOfTheRowAllocatesNothing()
        {
            Build();
            Show(("ann", 0, "default"), ("bob", 1, "default"));
            stage.StepLineup(FRAME, true);
            Show(("ann", 0, "default"), ("cat", 2, "default"));     // (one scaling in, one out, two platforms moving)
            stage.StepLineup(FRAME, true);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10; i++)
            {
                stage.StepLineup(FRAME, true);
                stage.SyncLineup(true, false);
            }
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(after - before, Is.EqualTo(0L), "bytes allocated by 10 frames of the row while it moves");
        }
    }
}
