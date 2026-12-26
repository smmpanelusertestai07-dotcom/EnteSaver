// PROFILE's hook: the player's own figure on it is the hero of the Lobby scene's stage (UI/Screens/Social/ProfileFigure.cs,
// LobbyStage.Profile.cs). Set before the first scene loads, from here (AppRoot.cs stays as it is), like WardrobeHooks.
using UnityEngine;
using WolfArena.UI;

namespace WolfArena.App
{
    public static class ProfileHooks
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BeforeTheFirstScene() => Install();

        /// <summary>The hook (a test that took it away sets it again with this).</summary>
        public static void Install() => ProfileFigure.Of = StageOf;

        static IFigureStage StageOf(Lobby lobby)
        {
            var entry = WardrobeHooks.EntryOf(lobby);
            return entry != null ? entry.Stage : null;
        }
    }
}
