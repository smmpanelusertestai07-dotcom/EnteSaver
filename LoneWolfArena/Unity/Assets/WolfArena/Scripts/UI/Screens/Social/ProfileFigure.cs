// The player's own figure on PROFILE, this game's own (Godot's page stands on a blurred picture of the lobby): the hero of the
// Lobby scene's stage, between the words and the name card (SocialProfile, CAREER). App's ProfileHooks sets Of before the first
// scene; the camera's view of him is App/Scenes/LobbyStage.Profile.cs.
// Tests: Tests/UI/ProfileFigureTests.cs, Tests/App/ProfileFigureStageTests.cs.
using System;
using UnityEngine;

namespace WolfArena.UI
{
    /// <summary>The lobby's stage as PROFILE uses it.</summary>
    public interface IFigureStage
    {
        /// <summary>He stands alone at `at` of the screen's width. Each frame while PROFILE is open: it allocates nothing.</summary>
        void ShowFigure(double at);

        /// <summary>PROFILE has closed: the lobby's own view.</summary>
        void LeaveFigure();
    }

    public static class ProfileFigure
    {
        /// <summary>The share of the screen's height above and below which a finger does not turn him.</summary>
        public const float TOP = 0.1f, BOTTOM = 0.97f;

        /// <summary>The stage of a lobby (null: it has none, a test's).</summary>
        public static Func<Lobby, IFigureStage> Of;

        /// <summary>From where to where across the screen he is seen (shares of its width); the same twice: a tab lies over him, or
        /// PROFILE is closed.</summary>
        public static Vector2 Across { get; internal set; }

        /// <summary>PROFILE is open over `lobby`, he is seen, and nothing else lies over the page.</summary>
        public static bool Seen(Lobby lobby) =>
            lobby != null && Across.y > Across.x && lobby.ProfileOpen() && lobby.Dialogs.Modal == null && lobby.Dialogs.SizeBox == null
            && lobby.FindSettings() == null && lobby.Match == null;

        /// <summary>A finger at `p` (px from the left and the top of a `vs` screen) is on him.</summary>
        public static bool InZone(Vector2 p, Vector2 vs) =>
            p.x > Across.x * vs.x && p.x < Across.y * vs.x && p.y > TOP * vs.y && p.y < BOTTOM * vs.y;
    }
}
