// The integration's hooks (unity/integrate): where one lane's seam takes another lane's piece. They are set before the
// first scene loads, as a lane registers its scene's entry (SceneEntry), so AppRoot.cs stays as it is. The lobby's hero
// is the chars lane's CharacterModel (LobbyStage.NewHero); the coins lane's pages and popups open in the lobby's own
// popup stack (CoinsFrame.LobbyFrame: LobbyDialogs is an IPopupFrame, Godot's one lobby.dialogs), and the lobby calls
// them through its seams (LobbyHooks.OpenCoins, BareLobby, ServerFull).
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;
using WolfArena.Save;
using WolfArena.UI;

namespace WolfArena.App
{
    public static class IntegrationHooks
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BeforeTheFirstScene() => Install();

        /// <summary>Every hook (a test that reset one sets them again with this).</summary>
        public static void Install()
        {
            InstallHero();
            InstallPopups();
        }

        /// <summary>The lobby's hero is the chars lane's character model (LobbyStage.NewHero).</summary>
        public static void InstallHero() => LobbyStage.NewHero = NewLobbyHero;

        /// <summary>
        /// One popup stack: the coins pages open in the lobby's LobbyDialogs (CoinsFrame.LobbyFrame); the COINS pills
        /// open the COINS page (lobby_coins.gd open_page), the bare lobby says COINS RESTORED and the WELCOME BONUS
        /// (CoinsPopups.BareLobby) and SERVER IS FULL (CoinsPopups.FullNotice).
        /// </summary>
        public static void InstallPopups()
        {
            CoinsFrame.LobbyFrame = host => (host as Lobby)?.Dialogs;
            LobbyHooks.OpenCoins = (lobby, focus) => CoinsPage.Open(lobby, focus);
            LobbyHooks.BareLobby = (lobby, busy) => CoinsPopups.BareLobby(lobby, busy);
            LobbyHooks.ServerFull = lobby => CoinsPopups.FullNotice(lobby);
        }

        /// <summary>
        /// lobby.gd _ready's hero: CharacterModel.new() in the profile's outfit with no gun, pose_choice =
        /// Game.lobby_pose_clip(profile.lobby_pose); LobbyStage then calls setup(bundle, false) and play_lobby(true), and
        /// its SetQuality set_glow(g >= 1) as _apply_quality does. Null without the character's GLB: the stage's capsule
        /// stands in.
        /// </summary>
        public static ICharacterModel NewLobbyHero(Transform holder)
        {
            CharacterModel model = CharacterModel.Create(holder, Player.ProfileBundle(), false);
            if (model == null)
                return null;
            string pose = Services.TryGet<GameState>(out var game) ? GV.Str(game.Profile.Get("lobby_pose", "")) : "";
            model.PoseChoice = LobbyPoseClip(pose);
            return model;
        }

        /// <summary>game.gd lobby_pose_clip(v): "" (STAND TALL) the stance, "random" a gesture now and then (""), else
        /// the clip itself.</summary>
        public static string LobbyPoseClip(string v)
        {
            if (string.IsNullOrEmpty(v))
                return CharacterClips.STANCE;
            return v == "random" ? "" : v;
        }
    }
}
