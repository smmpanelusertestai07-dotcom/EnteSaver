// The integration's social wiring (unity/integrate; the social lane's review, finding 1): the lobby's social screens
// (UI/Screens/Social/SocialOnLobby.cs) come with each lobby and go with it, as lobby.gd's friends.on_lobby_ready,
// process and on_lobby_exit run them. LobbyHooks.BackInLobby says a lobby is getting ready; once its controls are built
// (the same frame: App's Pump runs before the scene's scripts) SocialOnLobby.Build makes its SocialLobby over the game's
// Cloud (NetHost.CloudService: Game.cloud_service()), with the voice pill under the hero (the LobbyEntry's stage: its
// camera and hero, Camera3D.unproject_position as RuntimePanelUtils.CameraTransformWorldToPanel); the Pump runs its
// Process every frame, and the lobby leaving its panel (its scene unloaded: lobby.gd's _exit_tree) runs
// SocialOnLobby.Leave. FRIENDS and PROFILE open the social screens (LobbyHooks.OpenFriends / OpenProfile), and the room
// screens' link is the Cloud's rooms (RoomsHooks.Link: SocialRooms.Link) unless one is set. The wallets' payment notice
// (lobby_coins.gd PillFx._on_added: LobbyNet.toast) is the social screens' toast over that lobby (PillFx.Toast: Toast).
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;

namespace WolfArena.App
{
    public static class SocialIntegration
    {
        static Lobby waiting;           // a lobby in its Ready (BackInLobby): its social screens come once its controls are
        static Lobby lobby;             // the lobby the social screens are on
        static SocialLobby social;
        static LobbyEntry entry;        // its scene's entry (the stage: the camera and the hero)

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BeforeTheFirstScene() => Install();

        /// <summary>The hooks (a test that reset one sets them again with this).</summary>
        public static void Install()
        {
            LobbyHooks.BackInLobby -= OnBackInLobby;
            LobbyHooks.BackInLobby += OnBackInLobby;
            LobbyHooks.OpenFriends = SocialOnLobby.OpenFriends;
            LobbyHooks.OpenProfile = SocialOnLobby.OpenProfile;
            LobbyHooks.ProfileOpen = SocialOnLobby.ProfileOpen;         // Android back over PROFILE (Lobby.GoBack)
            LobbyHooks.CloseProfile = SocialOnLobby.CloseProfile;
            PillFx.Toast = Toast;
            Pump.Add(Step);
        }

        /// <summary>LobbyNet.toast(owner_lobby, text, caption, on_tap, icon_name, top) for the wardrobe lane's PillFx (a
        /// payment's "+N COINS ADDED"): the social screens' toast (SocialLobby.Toast: its slot, over the lobby's popups)
        /// when `l` is the lobby they are on; none while that lobby has no social screens.</summary>
        static void Toast(Lobby l, string text, string caption, System.Action onTap, string iconName, float top)
        {
            if (social != null && ReferenceEquals(lobby, l))
                social.Toast(text, caption, onTap, iconName, top);
        }

        /// <summary>The lobby's social screens (null: no lobby).</summary>
        public static SocialLobby Current => social;

        static void OnBackInLobby(Lobby l)
        {
            waiting = l;
            Pump.Add(Step);                     // (once: Pump.Add keeps one of each)
        }

        /// <summary>Every frame (App's Pump): a lobby whose controls are built gets its social screens; they run while
        /// the lobby is on its panel and go when it leaves.</summary>
        public static void Step(double delta)
        {
            if (waiting != null && waiting.MainUi != null)
            {
                Lobby l = waiting;
                waiting = null;
                Build(l);
            }
            if (social == null)
                return;
            if (lobby == null || lobby.panel == null)
            {
                Leave();
                return;
            }
            social.Process(delta);
        }

        static void Build(Lobby l)
        {
            Leave();
            if (!Services.TryGet(out GameState game))
                return;
            Cloud cloud = NetHost.CloudService();
            Services.TryGet(out ServerApi api);
            RoomsHooks.Link ??= SocialRooms.Link(cloud, api);
            entry = Object.FindAnyObjectByType<LobbyEntry>();
            var env = new SocialEnv
            {
                GameCloud = () => NetHost.Cloud,
                CloudService = NetHost.CloudService,
                HeroScreenPoint = () => HeroPoint(l),
            };
            social = SocialOnLobby.Build(l, game, new CloudSocialLink(cloud), env);
            lobby = l;
            l.RegisterCallback<DetachFromPanelEvent>(OnDetached);
        }

        static void OnDetached(DetachFromPanelEvent e) => Leave();

        /// <summary>on_lobby_exit's social part, once.</summary>
        public static void Leave()
        {
            SocialLobby s = social;
            Lobby l = lobby;
            social = null;
            lobby = null;
            entry = null;
            l?.UnregisterCallback<DetachFromPanelEvent>(OnDetached);
            SocialOnLobby.Leave(s);
        }

        /// <summary>voice_buttons.gd _process's point: the hero's feet + LIFT through the stage's camera, in the lobby's
        /// panel points; null without a camera or a hero, or behind the camera (Camera3D.is_position_behind).</summary>
        static Vector2? HeroPoint(Lobby l)
        {
            LobbyStage stage = entry != null ? entry.Stage : null;
            Camera cam = stage != null ? stage.Camera : null;
            GameObject hero = stage != null && stage.Hero != null ? stage.Hero.Root : null;
            IPanel panel = l.panel;
            if (cam == null || hero == null || panel == null)
                return null;
            Vector3 p = hero.transform.position + new Vector3(0f, VoiceButtons.LIFT, 0f);
            if (cam.WorldToViewportPoint(p).z <= 0f)
                return null;
            return RuntimePanelUtils.CameraTransformWorldToPanel(panel, p, cam);
        }

        /// <summary>Tests: the social screens let go and the hooks taken back (LobbyHooks.ResetForTests resets the rest).</summary>
        public static void ResetForTests()
        {
            Leave();
            waiting = null;
            LobbyHooks.BackInLobby -= OnBackInLobby;
            Pump.Remove(Step);
        }
    }
}
