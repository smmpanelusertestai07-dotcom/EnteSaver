// What the fighter does by himself in WARDROBE (UI/Screens/Wardrobe/WardrobeActs.cs) on the lobby's own stage with the app's
// own hero, in each of the looks: the clips play on every body, a head turned aside comes back to the front, and the lobby's
// idle starts again as WARDROBE closes.
using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;
using WolfArena.Save;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    public class WardrobeActsStageTests
    {
        const float FRAME = 1f / 60f;

        Func<Transform, ICharacterModel> heroWas;
        float yawWas;
        Material skyWas;
        bool fogWas;
        AmbientMode ambientModeWas;
        Color ambientWas;
        SphericalHarmonicsL2 probeWas;
        GameObject parent;
        LobbyStage stage;
        LobbyWardrobeStage w;
        CharacterModel m;

        [SetUp]
        public void SetUp()
        {
            heroWas = LobbyStage.NewHero;
            yawWas = LobbyStage.HeroYaw;
            skyWas = RenderSettings.skybox;
            fogWas = RenderSettings.fog;
            ambientModeWas = RenderSettings.ambientMode;
            ambientWas = RenderSettings.ambientLight;
            probeWas = RenderSettings.ambientProbe;
            Services.Reset();
            LobbyStage.NewHero = IntegrationHooks.NewLobbyHero;
            LobbyStage.HeroYaw = LobbyStage.MODEL_YAW;
            parent = new GameObject("WardrobeActsStageTests");
            stage = LobbyStage.Build(parent.transform, null, "default", 2, true);
            w = new LobbyWardrobeStage(stage);
            m = stage.Hero as CharacterModel;
            Assert.That(m, Is.Not.Null, "the app's own hero");
        }

        [TearDown]
        public void TearDown()
        {
            if (stage != null)
            {
                if (stage.Aura != null)
                {
                    var follow = stage.Aura.GetComponent<LobbyAuraQuality>();
                    if (follow != null)
                        follow.Stop();
                    stage.Aura.Release();
                }
                if (m != null)
                    m.ReleaseGraph();
                stage.Dispose();
            }
            stage = null;
            Object.DestroyImmediate(parent);
            RenderSettings.skybox = skyWas;
            RenderSettings.fog = fogWas;
            RenderSettings.ambientMode = ambientModeWas;
            RenderSettings.ambientLight = ambientWas;
            RenderSettings.ambientProbe = probeWas;
            LobbyStage.NewHero = heroWas;
            LobbyStage.HeroYaw = yawWas;
            Services.Reset();
        }

        void Frames(double seconds)
        {
            for (double t = 0.0; t < seconds - 1e-6; t += FRAME)
            {
                w.Step(FRAME);
                m.Animate(FRAME);
            }
            m.EvaluateGraph();
            m.UpdateSkeleton();
        }

        static Transform Named(Transform under, string name)
        {
            foreach (Transform t in under.GetComponentsInChildren<Transform>(true))
                if (string.Equals(t.name, name, StringComparison.OrdinalIgnoreCase))
                    return t;
            Assert.Fail("no bone " + name);
            return null;
        }

        /// <summary>WARDROBE > EMOTES: he only stands there, without the lobby's idle, and makes the one that is tapped.</summary>
        [Test]
        public void HeMakesTheEmoteThatIsTappedAndStandsAgain()
        {
            foreach (string id in new[] { "default", "w_jugnu" })
            {
                w.Wear(id);
                w.Stand(WardrobeActs.BLEND_S);
                Frames(0.5);
                Transform hand = Named(m.transform, "hand_r"), head = Named(m.transform, "head");
                Vector3 before = hand.position;
                Assert.That(w.PlayEmote(Emotes.Wave), Is.True, id);
                float over = -1f;
                for (double t = 0.0; t < Emotes.Seconds(Emotes.Wave) + 0.5; t += FRAME)
                {
                    Frames(FRAME);
                    over = Mathf.Max(over, hand.position.y - head.position.y);
                }
                Assert.That(over, Is.GreaterThan(0.1f), id + ": his hand over his head");
                Assert.That(m.EmoteShown, Is.False, id + ": it ends by itself");
                Assert.That(Vector3.Distance(hand.position, before), Is.LessThan(0.05f), id + ": and he stands as before");
            }
        }

        [Test]
        public void HeLooksAtHimselfAndStandsAgainInEveryLook()
        {
            foreach (LookInfo look in Looks.All)
            {
                w.Wear(look.Id);
                w.Stand(WardrobeActs.BLEND_S);
                Frames(WardrobeActs.LOOK_S);
                Assert.That(m.Playback.InLobby, Is.False, look.Id + ": the lobby's own idle waits");
                Assert.That(m.Playback.Weight(CharacterClips.LobbyStance), Is.EqualTo(1f).Within(1e-4f), look.Id + ": he stands in it");
                Transform head = Named(m.transform, "head");
                Quaternion straight = head.rotation;
                w.LookAtHimself(WardrobeActs.BLEND_S);
                string way = "";
                float mostDown = 0f, mostAside = 0f;
                for (int i = 0; i < 6; i++)
                {
                    Frames((WardrobeActs.STAND_S - WardrobeActs.LOOK_S) / 6.0);
                    Vector3 to = m.transform.InverseTransformDirection(head.rotation * Quaternion.Inverse(straight) * m.transform.forward);
                    float down = -Mathf.Asin(Mathf.Clamp(to.y, -1f, 1f)) * Mathf.Rad2Deg, side = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                    way += FormattableString.Invariant($" {down:0}/{side:0}");
                    mostDown = Mathf.Max(mostDown, down);
                    mostAside = Mathf.Max(mostAside, Mathf.Abs(side));
                }
                if (look.Id == "default" || look.Id == "w_jugnu")
                    Debug.Log("LOOK " + look.Id + " head down/aside (degrees):" + way);
                Assert.That(m.Playback.Current, Is.EqualTo(CharacterClips.LobbyLook), look.Id);
                Assert.That(m.Playback.Weight(CharacterClips.LobbyLook), Is.EqualTo(1f).Within(1e-4f), look.Id + ": the clip has him");
                Assert.That(mostDown, Is.InRange(18f, 45f), look.Id + ": his head goes down");
                Assert.That(mostAside, Is.InRange(15f, 45f), look.Id + ": to his shoulder");
                w.Stand(WardrobeActs.BLEND_S);
                Frames(WardrobeActs.BLEND_S + 2.0 * FRAME);
                Assert.That(m.Playback.Current, Is.EqualTo(CharacterClips.LobbyStance), look.Id);
                Assert.That(m.Playback.Weight(CharacterClips.LobbyStance), Is.EqualTo(1f).Within(1e-4f), look.Id + ": he stands again");
                Frames(1.5);
                Assert.That(w.Bow, Is.EqualTo(0.0), look.Id);
                float left = Vector3.Angle(head.rotation * Quaternion.Inverse(straight) * m.transform.forward, m.transform.forward);
                Assert.That(left, Is.LessThan(4f), look.Id + ": his head up");
            }
        }

        [Test]
        public void HisSmallActsPlayOnEveryBody()
        {
            string[] clips = { "lobby_hip", "lobby_shift", "lobby_look" };
            string[] bones = { "head", "hand_l", "hand_r", "pelvis" };
            foreach (LookInfo look in Looks.All)
            {
                w.Wear(look.Id);
                w.Stand(WardrobeActs.BLEND_S);
                Frames(0.5);
                var on = new Transform[bones.Length];
                var stood = new Vector3[bones.Length];
                for (int i = 0; i < bones.Length; i++)
                    on[i] = Named(m.transform, bones[i]);
                foreach (string clip in clips)
                {
                    for (int i = 0; i < bones.Length; i++)
                        stood[i] = on[i].position;
                    Quaternion head = on[0].rotation;
                    w.Act(clip, WardrobeActs.BLEND_S);
                    Frames(1.3);
                    Assert.That(m.Playback.Current, Is.EqualTo(CharacterClips.ClipOf(clip)), look.Id + " " + clip);
                    float moved = Quaternion.Angle(head, on[0].rotation) / 200f;        // (20 degrees of the head count as 0.1 m)
                    for (int i = 0; i < bones.Length; i++)
                        moved = Mathf.Max(moved, Vector3.Distance(stood[i], on[i].position));
                    Assert.That(moved, Is.GreaterThan(0.05f), look.Id + " " + clip + ": it is seen");
                    w.Stand(WardrobeActs.BLEND_S);
                    Frames(0.5);
                    Assert.That(m.Playback.Weight(CharacterClips.LobbyStance), Is.EqualTo(1f).Within(1e-4f), look.Id + " " + clip + ": he stands again");
                }
            }
        }

        [Test]
        public void AHeadTurnedAsideComesBackAndTheLobbysIdleStartsAgain()
        {
            m.PoseChoice = "";                          // (RANDOM: gestures, looks round, a cheer)
            w.PlayLobby(true);
            for (int i = 0; i < 60 * 40 && Math.Abs(m.Twist) < 0.3; i++)
                m.Animate(FRAME);
            Assert.That(Math.Abs(m.Twist), Is.GreaterThanOrEqualTo(0.3), "he looks aside by himself within 40 s");
            double was = m.Twist;
            w.Stand(WardrobeActs.BLEND_S);
            Frames(FRAME);
            Assert.That(Math.Abs(m.Twist - was), Is.LessThan(0.1), "no jump of the head");
            Frames(2.0);
            Assert.That(m.Twist, Is.EqualTo(0.0), "the front again");
            Frames(20.0);
            Assert.That(m.Playback.Current, Is.EqualTo(CharacterClips.LobbyStance), "nothing of the lobby's comes into it");
            Assert.That(m.Twist, Is.EqualTo(0.0));
            w.LookAtHimself(WardrobeActs.BLEND_S);
            Frames(0.5);
            Assert.That(w.Bow, Is.GreaterThan(0.5));
            w.PlayLobby(true);
            Assert.That(m.Playback.InLobby, Is.True, "the lobby's idle again");
            Assert.That(w.Bow, Is.EqualTo(0.0), "his head up: nobody eases it once WARDROBE is closed");
        }
    }
}
