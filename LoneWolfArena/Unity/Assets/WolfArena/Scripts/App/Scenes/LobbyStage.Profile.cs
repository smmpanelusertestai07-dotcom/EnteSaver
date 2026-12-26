// The camera's view of the hero on PROFILE, this game's own (the Godot game shows a blurred picture of the lobby there): the whole of
// him between the page's words and the name card, alone. The way there and home is MoveCamera's (LobbyStage.Wardrobe.cs).
// Tests: Tests/App/ProfileFigureStageTests.cs.
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.UI;

namespace WolfArena.App
{
    public sealed partial class LobbyStage : IFigureStage
    {
        /// <summary>PROFILE's view: how far from him the camera stands, how high it stands and where it looks (m): the whole of him
        /// with his plate, his head clear of the screen's edge, narrow enough for a short screen.</summary>
        public const float CAM_PROFILE_DIST = 3.55f;
        public const float CAM_PROFILE_Y = 1f;
        public const float CAM_PROFILE_LOOK_Y = 1f;

        /// <summary>How far below the yard the line-up's members and the empty places wait meanwhile (m): they are behind the words
        /// and the card.</summary>
        const float AWAY_Y = -20f;

        bool membersAway;

        /// <summary>PROFILE's view for the screen's aspect, in Godot's space like WardView: he stands at `at` of the width. On a screen
        /// less wide than 16:9 (a tablet) the camera stands further off, so that he keeps his share of the width.</summary>
        public static (GVec3 pos, GVec3 look) ProfileView(double aspect, double at)
        {
            double dist = CAM_PROFILE_DIST * Math.Max(1.0, 16.0 / 9.0 / Math.Max(aspect, 0.1));
            float x = (float)CamX(at, dist, aspect);
            return (new GVec3(x, CAM_PROFILE_Y, (float)dist), new GVec3(x, CAM_PROFILE_LOOK_Y, 0f));
        }

        /// <summary>The camera goes to PROFILE's view, and again when something sent it elsewhere meanwhile (a friend who joins, the
        /// screen's new size).</summary>
        public void ShowFigure(double at)
        {
            Away(true);
            var (pos, look) = ProfileView(Aspect(), at);
            Vector3 to = GodotSpace.ToUnity(pos);
            if ((to - camToPos).sqrMagnitude < 1e-8f)
                return;
            MoveCamera(false);
            camToPos = to;
            camToLook = GodotSpace.ToUnity(look);
        }

        public void LeaveFigure()
        {
            Away(false);
            MoveCamera(false);
        }

        void Away(bool away)
        {
            if (away == membersAway)
                return;
            membersAway = away;
            float y = away ? AWAY_Y : 0f;
            if (GroupView != null)
                GroupView.transform.localPosition = new Vector3(0f, y, 0f);
            if (Places != null)
                Places.transform.localPosition = new Vector3(0f, y, 0f);
            if (Near != null)
                Near.transform.localPosition = new Vector3(0f, y, 0f);
            for (int i = 1; i < platforms.Length; i++)
                if (platforms[i] != null)
                {
                    Vector3 p = platforms[i].localPosition;
                    platforms[i].localPosition = new Vector3(p.x, y, p.z);
                }
        }
    }
}
