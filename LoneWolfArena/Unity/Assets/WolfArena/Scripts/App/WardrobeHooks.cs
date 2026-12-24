// Wardrobe lane: lobby.gd's side of WARDROBE on main (63d87e2) for the Lobby scene. LobbyHooks.OpenWardrobe
// (lobby.gd _open_wardrobe) opens the lane's screen (UI/Screens/Wardrobe) on the lobby's stage: the hero
// (lobby.model, lobby.wear) and the camera (LobbyStage.Wardrobe.cs). The frame is the lobby's own (lobby.gd _process and
// _input, from the lobby's start): LobbyEntry moves the camera on and follows the screen's size, its HeroDrag turns
// the hero (in WARDROBE's zone while it is open) and Lobby.Process draws EQUIP's sweep again. Set before the first
// scene loads, from here (AppRoot.cs stays as it is). STEP 2: LobbyHooks.WearAura (lobby.gd _dress_stage at the
// lobby's start) dresses the Lobby scene's stage for the hero's outfit (LobbyStage.DressStage: NIGHT ALPHA's aura and
// the stage's cyan), and each wear dresses it again.
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;
using WolfArena.UI;

namespace WolfArena.App
{
    /// <summary>WARDROBE's hooks: LobbyHooks.OpenWardrobe opens it on the Lobby scene's stage; LobbyHooks.WearAura
    /// dresses that stage for the hero's outfit.</summary>
    public static class WardrobeHooks
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BeforeTheFirstScene() => Install();

        /// <summary>The hooks (a test that reset LobbyHooks sets them again with this).</summary>
        public static void Install()
        {
            LobbyHooks.OpenWardrobe = Open;
            LobbyHooks.WearAura = Dress;
        }

        /// <summary>lobby.gd _dress_stage at the lobby's start (Lobby.Ready: LobbyHooks.WearAura): the Lobby scene's stage
        /// dresses for the outfit its hero wears (LobbyStage.DressStage). A lobby with no scene (a test's) has no stage.</summary>
        public static void Dress(Lobby lobby)
        {
            if (lobby == null)
                return;
            var entry = EntryOf(lobby);
            if (entry != null && entry.Stage != null)
                entry.Stage.DressStage();
        }

        /// <summary>
        /// lobby.gd _open_wardrobe (wardrobe_ui.open()): the lobby's WARDROBE opens; on the Lobby scene it works on that
        /// scene's stage (LobbyEntry.Stage). A lobby with no scene (a test's) opens it with no stage.
        /// </summary>
        public static void Open(Lobby lobby)
        {
            if (lobby == null)
                return;
            var w = Wardrobe.Of(lobby);
            var entry = EntryOf(lobby);
            if (entry != null && entry.Stage != null && (!(w.Stage is LobbyWardrobeStage s) || s.Stage != entry.Stage))
                w.Stage = new LobbyWardrobeStage(entry.Stage);
            w.Open();
        }

        /// <summary>The Lobby scene's entry whose screen `lobby` is (null: none).</summary>
        static LobbyEntry EntryOf(Lobby lobby)
        {
            foreach (var e in Object.FindObjectsByType<LobbyEntry>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (e.View == lobby)
                    return e;
            return null;
        }
    }

    /// <summary>
    /// The lobby's stage as WARDROBE uses it (IWardrobeStage): the hero (LobbyStage.Hero: the chars lane's
    /// CharacterModel, or the capsule standing in) and the camera (LobbyStage.MoveCamera).
    /// </summary>
    public sealed class LobbyWardrobeStage : IWardrobeStage
    {
        public LobbyWardrobeStage(LobbyStage stage)
        {
            Stage = stage;
        }

        /// <summary>The stage it works on.</summary>
        public LobbyStage Stage { get; }

        /// <summary>model.bundle: the outfit the hero wears (null: no hero).</summary>
        public string Worn => Stage.HeroBundle();

        /// <summary>lobby.wear(id): the hero puts the outfit on, then _dress_stage (the aura behind the hero and the
        /// stage's cyan for an outfit with one: LobbyStage.DressStage).</summary>
        public void Wear(string bundleId)
        {
            if (Worn == null)
                return;
            Stage.Hero.ApplyBundle(bundleId ?? "");
            Stage.DressStage();
        }

        /// <summary>model.pose_choice = clip (the capsule has no poses).</summary>
        public void SetPoseChoice(string clip)
        {
            if (Stage.Hero is CharacterModel m && m != null)
                m.PoseChoice = clip;
        }

        /// <summary>model.play_lobby(cheer).</summary>
        public void PlayLobby(bool cheer)
        {
            bowTo = 0.0;
            if (bow != 0.0 && Stage.Hero is CharacterModel m && m != null)
                Bow(m, 0.0);
            if (Worn != null)
                Stage.Hero.PlayLobby(cheer);
        }

        /// <summary>model.play_victory(clip).</summary>
        public void PlayVictory(string clip)
        {
            if (Worn != null)
                Stage.Hero.PlayVictory(clip);
        }

        /// <summary>model.anim.play(clip, blend) when the model has the clip (anim.has_animation).</summary>
        public bool PlayClip(string clip, double blend)
        {
            if (!(Stage.Hero is CharacterModel m) || m == null)
                return false;
            int c = CharacterClips.ClipOf(clip);
            if (c < 0 || !m.Playback.Has(c))
                return false;
            m.Playback.Play(c, blend);
            return true;
        }

        /// <summary>He stands tall and still. The lobby's idle ends (PlayLobby starts it again), so none of its gestures, cheers and
        /// looks round comes into it.</summary>
        public void Stand(double blend)
        {
            if (Stage.Hero is CharacterModel m && m != null)
                Play(m, m.Playback.Has(CharacterClips.LobbyStance) ? CharacterClips.LobbyStance : CharacterClips.Idle, blend);
        }

        /// <summary>He looks down at what he wears: the clip turns him to his own shoulder with a hand's move, and his head and a
        /// little of his chest bow (Step).</summary>
        public void LookAtHimself(double blend)
        {
            if (Stage.Hero is CharacterModel m && m != null && m.Playback.Has(CharacterClips.LobbyLook))
            {
                Play(m, CharacterClips.LobbyLook, blend);
                bowTo = LOOK_DOWN;
            }
        }

        void Play(CharacterModel m, int clip, double blend)
        {
            m.Playback.EndLobby();
            m.Playback.Play(clip, blend);
            bowTo = 0.0;
        }

        // how far he bows to look at himself (rad, as an aim: most of it the head's: CharacterModel.LookHead), how fast the bow
        // comes and goes and a head turned aside goes back to the front (1/s)
        const double LOOK_DOWN = -0.8, HEAD_EASE = 6.0;
        double bow, bowTo;

        /// <summary>One frame: the bow comes and goes, and a head that the lobby's idle had turned aside goes back to the front (the
        /// clips' EndLobby leaves it to the model's owner).</summary>
        public void Step(double delta)
        {
            if (!(Stage.Hero is CharacterModel m) || m == null || m.Playback.InLobby)
                return;
            double part = 1.0 - System.Math.Exp(-HEAD_EASE * delta);
            if (m.Twist != 0.0)
                m.Twist = Eased(m.Twist, 0.0, part);
            if (bow != bowTo)
                Bow(m, Eased(bow, bowTo, part));
        }

        static double Eased(double from, double to, double part) =>
            System.Math.Abs(to - from) < 0.001 ? to : GMath.Lerp(from, to, part);

        void Bow(CharacterModel m, double to)
        {
            bow = to;
            m.SetAim((float)bow, m.transform.forward);
        }

        /// <summary>lobby._move_camera(_ward_view()) or (_main_view()).</summary>
        public void MoveCamera(bool wardrobe) => Stage.MoveCamera(wardrobe);
    }
}
