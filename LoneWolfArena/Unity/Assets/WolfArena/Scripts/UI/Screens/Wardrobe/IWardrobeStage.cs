// Wardrobe lane: the lobby's 3D half as WARDROBE uses it (lobby.gd's model, wear and _move_camera). The lobby's stage
// is the App's (LobbyStage); App/WardrobeHooks.cs gives the wardrobe one over it, tests a recording one.
namespace WolfArena.UI
{
    /// <summary>
    /// What WARDROBE does on the lobby's stage: the hero (lobby.model) puts an outfit on, takes a pose or plays a clip,
    /// and the camera moves to the wardrobe's view and back.
    /// </summary>
    public interface IWardrobeStage
    {
        /// <summary>lobby.model.bundle: the outfit the hero wears now; null when no hero stands on the stage
        /// (lobby.model == null).</summary>
        string Worn { get; }

        /// <summary>lobby.wear(id): the hero puts the outfit on, and the stage dresses for it.</summary>
        void Wear(string bundleId);

        /// <summary>model.pose_choice = clip (CharacterModel.STANCE, a gesture, or "" for a gesture now and then).</summary>
        void SetPoseChoice(string clip);

        /// <summary>model.play_lobby(cheer).</summary>
        void PlayLobby(bool cheer);

        /// <summary>model.play_victory(clip).</summary>
        void PlayVictory(string clip);

        /// <summary>Not in the Godot game: he makes emote `emote` (Core.Rules' Emotes) once, or till it is ended; Emotes.None ends
        /// the one he makes. False: he cannot.</summary>
        bool PlayEmote(int emote) => false;

        /// <summary>model.anim.play(clip, blend) when the model has the clip (anim.has_animation); false when it has
        /// not.</summary>
        bool PlayClip(string clip, double blend);

        /// <summary>He stands tall and still, within `blend` s. From now on nothing moves him but WARDROBE: the lobby's own
        /// gestures and looks round wait until PlayLobby.</summary>
        void Stand(double blend);

        /// <summary>He plays a clip once, within `blend` s, and holds its end until Stand; nothing of the lobby's as in Stand.</summary>
        void Act(string clip, double blend);

        /// <summary>EQUIP took what he shows: he nods once, and the plate under him gets brighter for a moment.</summary>
        void Confirm() { }

        /// <summary>He looks down at what he wears, within `blend` s, until Stand; nothing of the lobby's as in Stand.</summary>
        void LookAtHimself(double blend);

        /// <summary>The hall gets dark and he turns round once, as the others see him in a match: without what only the lobby shows
        /// of his outfit. It ends by itself after WardrobeRules.EYE_S; not `on`: at once.</summary>
        void ShowInMatch(bool on);

        /// <summary>One frame of WARDROBE, `delta` s long.</summary>
        void Step(double delta);

        /// <summary>lobby._move_camera to the wardrobe's view (_ward_view) when `wardrobe`, else to the main view
        /// (_main_view), over the next 0.45 s.</summary>
        void MoveCamera(bool wardrobe);

        /// <summary>From WARDROBE's view the camera comes to his head and chest when `closer`, else it goes back to the whole of him,
        /// over the same time.</summary>
        void MoveCloser(bool closer);

        /// <summary>From where it is in WARDROBE the camera comes down to his shoes, over the same time; MoveCloser leads away from
        /// there.</summary>
        void MoveToShoes() { }
    }
}
