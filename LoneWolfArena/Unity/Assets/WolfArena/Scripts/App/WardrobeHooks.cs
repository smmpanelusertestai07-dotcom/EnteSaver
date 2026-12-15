// Wardrobe lane: lobby.gd's side of WARDROBE on main (63d87e2) for the Lobby scene. LobbyHooks.OpenWardrobe
// (lobby.gd _open_wardrobe) opens the lane's screen (UI/Screens/Wardrobe) on the lobby's stage: the hero
// (lobby.model, lobby.wear) and the camera (LobbyStage.Wardrobe.cs). Each frame (lobby.gd _process and _input with
// the wardrobe open) the camera moves on, follows the screen's size, EQUIP's sweep is drawn again and a drag right of
// the items turns the hero. Set before the first scene loads, from here (AppRoot.cs stays as it is). STEP 2:
// LobbyHooks.WearAura (lobby.gd _dress_stage at the lobby's start) dresses the Lobby scene's stage for the hero's outfit
// (LobbyStage.DressStage: NIGHT ALPHA's aura and the stage's cyan), and each wear dresses it again.
using UnityEngine;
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
        /// scene's stage (LobbyEntry.Stage), whose frame (WardrobeDriver) runs from then on. A lobby with no scene (a
        /// test's) opens it with no stage.
        /// </summary>
        public static void Open(Lobby lobby)
        {
            if (lobby == null)
                return;
            var w = Wardrobe.Of(lobby);
            var entry = EntryOf(lobby);
            if (entry != null && entry.Stage != null)
            {
                if (!(w.Stage is LobbyWardrobeStage s) || s.Stage != entry.Stage)
                    w.Stage = new LobbyWardrobeStage(entry.Stage);
                if (!entry.TryGetComponent(out WardrobeDriver driver))
                    driver = entry.gameObject.AddComponent<WardrobeDriver>();
                driver.Follow(entry, w);
            }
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

        /// <summary>lobby._move_camera(_ward_view()) or (_main_view()).</summary>
        public void MoveCamera(bool wardrobe) => Stage.MoveCamera(wardrobe);
    }

    /// <summary>
    /// WARDROBE's frame on the Lobby scene (added to its entry the first time WARDROBE opens): lobby.gd _input's drag
    /// with the wardrobe open (only in its zone right of the items, WardrobeRules.InDragZone, with nothing over the
    /// page; LobbyEntry's own drag waits while a page is open), _on_viewport_resized, _process's camera move and
    /// wardrobe_ui.process() (EQUIP's sweep). Allocates nothing per frame.
    /// </summary>
    public sealed class WardrobeDriver : MonoBehaviour
    {
        const int NONE = -1;
        const int MOUSE = 1000;

        LobbyEntry entry;
        Wardrobe wardrobe;
        int dragId = NONE;          // the touch (or the mouse: MOUSE) that turns the hero, NONE when none
        Vector2 dragLast;
        int screenW, screenH;       // the screen's size the camera last followed

        /// <summary>The scene's entry and its lobby's WARDROBE this frame runs for.</summary>
        public void Follow(LobbyEntry lobbyEntry, Wardrobe w)
        {
            entry = lobbyEntry;
            wardrobe = w;
            screenW = Screen.width;
            screenH = Screen.height;
        }

        void Update()
        {
            if (entry == null || wardrobe == null || entry.Stage == null)
                return;
            var stage = entry.Stage;
            if (Screen.width != screenW || Screen.height != screenH)
            {
                screenW = Screen.width;
                screenH = Screen.height;
                stage.FollowViewport();
            }
            Drag(stage);
            stage.StepCamera(Time.unscaledDeltaTime);
            wardrobe.Process();
        }

        // lobby.gd _input with the wardrobe open, as LobbyEntry.Drag: a touch (or the mouse in the editor) that starts in
        // the wardrobe's zone turns the hero as it moves, until it lifts.
        void Drag(LobbyStage stage)
        {
            var vs = new Vector2(Screen.width, Screen.height);
            if (Input.touchCount > 0)
            {
                for (int i = 0; i < Input.touchCount; i++)
                {
                    var t = Input.GetTouch(i);
                    if (t.phase == TouchPhase.Began)
                        Begin(t.fingerId, t.position, vs);
                    else if (t.fingerId == dragId && (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled))
                        dragId = NONE;
                    else if (t.fingerId == dragId && t.phase == TouchPhase.Moved)
                        Move(stage, t.position, vs);
                }
                return;
            }
            if (Input.GetMouseButtonDown(0))
                Begin(MOUSE, Input.mousePosition, vs);
            else if (dragId == MOUSE && !Input.GetMouseButton(0))
                dragId = NONE;
            else if (dragId == MOUSE)
                Move(stage, Input.mousePosition, vs);
        }

        void Begin(int id, Vector2 screenPos, Vector2 vs)
        {
            // (Input's y goes up from the bottom; Godot's touch positions go down from the top)
            var p = new Vector2(screenPos.x, vs.y - screenPos.y);
            if (dragId == NONE && wardrobe.DragAllowed() && WardrobeRules.InDragZone(p, vs))
            {
                dragId = id;
                dragLast = screenPos;
            }
        }

        void Move(LobbyStage stage, Vector2 screenPos, Vector2 vs)
        {
            float dx = screenPos.x - dragLast.x;
            dragLast = screenPos;
            if (dx != 0f)
                stage.TurnHero(LobbyRules.TurnYaw(LobbyStage.HeroYaw, dx, vs.x));
        }
    }
}
