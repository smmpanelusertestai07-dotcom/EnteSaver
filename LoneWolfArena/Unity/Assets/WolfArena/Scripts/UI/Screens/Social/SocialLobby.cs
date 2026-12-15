// Social lane: the lobby's social screens put together (the friends part of lobby_friends.gd, lobby_profile.gd,
// lobby_social.gd and lobby_net.gd's notices). The lobby makes one SocialLobby over its UI root (ISocialDialogs: its
// LobbyDialogs through an adapter), the game's Cloud (CloudSocialLink) and its own side (SocialEnv), calls Ready when it
// is up, Process every frame and Exit when it leaves; SocialHooks is what its buttons call (the FRIENDS button, the
// player card top left, the social arrow): OpenFriends, OpenProfile, OpenPlayer, OpenPanel.
using System;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>The lobby's social screens: FRIENDS, PROFILE and the player card, the social panel, the notices.</summary>
    public sealed class SocialLobby
    {
        public SocialLobby(GameState game, ISocialLink link, ISocialDialogs dialogs, SocialEnv env = null)
        {
            Game = game ?? throw new ArgumentNullException(nameof(game));
            Link = link ?? throw new ArgumentNullException(nameof(link));
            Dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
            Env = env ?? new SocialEnv();
            Friends = new SocialFriends(this);
            Profile = new SocialProfile(this);
            Panel = new SocialPanel(this);
        }

        public GameState Game { get; }
        public ISocialLink Link { get; }
        public ISocialDialogs Dialogs { get; }
        public SocialEnv Env { get; }
        public SocialFriends Friends { get; }
        public SocialProfile Profile { get; }
        public SocialPanel Panel { get; }

        /// <summary>The lobby's one notice at the top (LobbyNet.toast).</summary>
        public SocialKit.ToastSlot ToastSlot { get; } = new SocialKit.ToastSlot();

        bool ready;

        /// <summary>on_lobby_ready's social part: listen to the online service, the arrow at the right edge, and go
        /// online (friends and other players see this phone online as soon as the game is open).</summary>
        public void Ready()
        {
            if (ready)
                return;
            ready = true;
            Friends.Connect();
            Panel.Build(Dialogs.Root);
            Link.StartLobby();
        }

        /// <summary>process: every frame (nothing is allocated unless something changed or a timer is due).</summary>
        public void Process(double delta)
        {
            Friends.Process(delta);
            Profile.Process(delta);
            Panel.Process(delta);
            ToastSlot.Step(delta);
        }

        /// <summary>on_lobby_exit's social part: the service outlives the lobby: its links here go, the player cards are
        /// not wanted any more and a challenge waiting is called off (presence stays on through a match).</summary>
        public void Exit()
        {
            if (!ready)
                return;
            ready = false;
            Friends.Disconnect();
            Profile.OnLobbyExit();
            Panel.Unbuild();
            ToastSlot.Drop();
        }

        /// <summary>LobbyNet.toast: a notice at the top of the lobby (a newer one takes its place).</summary>
        public UiButton Toast(string text, string caption, Action onTap, string iconName = "v_player", float top = SocialKit.TOAST_TOP) =>
            SocialKit.Toast(ToastSlot, Dialogs.Root, text, caption, onTap, iconName, top);

        /// <summary>Audio.play(name, db, pitch).</summary>
        public void Play(string sound, double db, double pitch = 1.0)
        {
            if (Services.TryGet<IAudio>(out var audio))
                audio.Play(sound, db, pitch);
        }

        /// <summary>Input.vibrate_handheld(ms) (the callers check SETTINGS' VIBRATION themselves, as Godot's).</summary>
        public void Vibrate(int ms)
        {
            if (Services.TryGet<IPlatform>(out var platform))
                platform.Vibrate(ms);
        }

        /// <summary>Game.vibrate(ms, kind): a buzz when that kind of buzz is on and the phone can (a mobile build).</summary>
        public void VibrateKind(int ms, string kind)
        {
            if (Game.VibrationOn(kind) && Services.TryGet<IPlatform>(out var platform) && platform.HasFeature("mobile"))
                platform.Vibrate(ms);
        }

        /// <summary>LobbyNet.alert: an invite or a challenge (ui_invite and a short buzz) or a message (ui_msg).</summary>
        public void Alert(bool invite)
        {
            Play(invite ? "ui_invite" : "ui_msg", -4.0);
            if (invite)
                VibrateKind(120, "lobby");
        }
    }

    /// <summary>What the lobby's buttons call (the lobby lane's LobbyHooks.OpenFriends / OpenProfile point here): the
    /// lobby's SocialLobby while it is up (Attach / Detach).</summary>
    public static class SocialHooks
    {
        /// <summary>The lobby's social screens (null: no lobby).</summary>
        public static SocialLobby Current { get; private set; }

        public static void Attach(SocialLobby lobby) => Current = lobby;

        public static void Detach(SocialLobby lobby)
        {
            if (Current == lobby)
                Current = null;
        }

        /// <summary>lobby.friends.open(kind, back): FRIENDS on "friends", "requests" or "online" ("rooms", "room", "local":
        /// SocialEnv.OpenOther); `back` keeps the list where it was (back from a chat). The lobby lane's kind "social"
        /// (lobby.gd invite_for_duel / ADD's "invite": social.open("friends")) is the social panel's FRIENDS tab. False
        /// without a lobby.</summary>
        public static bool OpenFriends(string kind = "online", bool back = false)
        {
            if (Current == null)
                return false;
            if (kind == "social")
                Current.Panel.Open("friends");
            else
                Current.Friends.Open(kind, back);
            return true;
        }

        /// <summary>lobby.profile_ui.open(tab): PROFILE on "career", "history", "namecard" or "blocked".</summary>
        public static bool OpenProfile(string tab = "career")
        {
            if (Current == null)
                return false;
            Current.Profile.Open(tab);
            return true;
        }

        /// <summary>lobby.profile_ui.open_player(id, back): another player's card.</summary>
        public static bool OpenPlayer(string id, string back = "")
        {
            if (Current == null)
                return false;
            Current.Profile.OpenPlayer(id, back);
            return true;
        }

        /// <summary>lobby.social.open(tab): the social panel ("friends", "recent"; "" the last one).</summary>
        public static bool OpenPanel(string tab = "")
        {
            if (Current == null)
                return false;
            Current.Panel.Open(tab);
            return true;
        }
    }
}
