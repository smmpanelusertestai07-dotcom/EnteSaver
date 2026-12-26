// The way into a match is one page on two scenes (not in the Godot game, whose match loads under its card): the match card over the
// page that started it (Loading.StartMatch) goes with its scene, and in the match's scene the same page stands again over the match
// until the player can be seen in it (StartCover; App's OnlineScreens.Cover shows it, OnlineCurtain takes it away). What the card
// said is kept (Page), so nothing on the screen changes with the scene: the same lesson, the same tip, the same match, and the
// percent goes on from where it stood. The card's own time brings it to CARD_SHARE, then each thing that came one step further
// (COVER_STEPS). Nothing is allocated by a frame of it, no picture is loaded or made: the card's are kept.
using System;
using System.Collections.ObjectModel;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI
{
    public sealed partial class Loading
    {
        /// <summary>Mode of the page in the match's own scene.</summary>
        public const string COVER = "cover";

        /// <summary>How far the card brings the percent of a match of the match server; one on this phone has its whole way there.</summary>
        public const double CARD_SHARE = 0.6;

        /// <summary>The percent of each step of the join (OnlineCurtain.Reached): the scene is there; the server said who the player is;
        /// the room's first words are all read; his own body stands there.</summary>
        public static readonly ReadOnlyCollection<double> COVER_STEPS = Array.AsReadOnly(new[] { CARD_SHARE, 0.7, 0.85, 0.95 });

        /// <summary>The lesson of a match that had no card (one gone back to after the app was opened again).</summary>
        public const string FIRST_LESSON = "rounds";

        /// What a match's page says, read from the game once (ReadPage).
        sealed class Page
        {
            /// The match it is about: the very GameState.TeamMatch.
            public GDict Match;
            public string Topic, Tip, Arena, Desc;
            /// MatchInfo or TeamInfo: the mode, the badge, the chips.
            public GDict Info;
            public int Rounds;
            /// How far the card's own time brings the percent, and how far it was.
            public double Share = 1.0, Shown;
        }

        static Page last;               // the last card's
        Page page;                      // this one's (null at boot)

        /// <summary>How far the join is (OnlineCurtain.Reached), set by the cover's owner before each frame.</summary>
        public int Reached;

        /// <summary>The match card's page again, on `host` in the match's own scene, for a canvas of `viewport`: as the card of this match
        /// left it, or, where it had none, read anew with the first lesson. Its owner sets Reached and runs its frames
        /// (Process).</summary>
        public static Loading StartCover(VisualElement host, Vector2 viewport)
        {
            var l = new Loading { Mode = COVER, name = "MatchLoading" };
            host.Add(l);
            l.Ready(null, viewport);
            return l;
        }

        Page PageAgain()
        {
            GDict match = Services.TryGet<GameState>(out var game) ? game.TeamMatch : null;
            Page p = last != null && last.Match != null && ReferenceEquals(last.Match, match) ? last : ReadPage(FIRST_LESSON);
            Progress = p.Shown;
            return p;
        }

        void ProcessCover(double delta) => Follow(COVER_STEPS[Math.Clamp(Reached, 0, COVER_STEPS.Count - 1)], delta);

        /// The shown percent one frame on toward `goal`, never back.
        void Follow(double goal, double delta)
        {
            Progress = StepProgress(Progress, goal, delta, 8.0);
            page.Shown = Progress;
            string p = PctText(Progress);
            if (!string.Equals(pct.text, p, StringComparison.Ordinal))
                pct.text = p;
        }

        /// <summary>Tests only: no card was there since the app began.</summary>
        public static void ForgetTheCardForTests()
        {
            last = null;
            turn = 0;
        }
    }
}
