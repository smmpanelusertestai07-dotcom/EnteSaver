// WARDROBE's closer view, this game's own (the Godot game's wardrobe has one view, _ward_view): a tap on the hero brings the
// camera to his head and chest, another one takes it back to the whole of him (UI/Screens/Wardrobe: HeroDrag, Wardrobe.TapHero).
// The way is MoveCamera's (LobbyStage.Wardrobe.cs): CAM_MOVE_S, easing out.
// Tests: Tests/App/WardrobeCloserTests.cs.
using WolfArena.Core;
using WolfArena.UI;

namespace WolfArena.App
{
    public sealed partial class LobbyStage
    {
        /// <summary>The closer view: how far from him the camera stands, and how high it stands and looks (m): 1.2 m of him from the
        /// belt up, his face in the upper third, his hair below the page's title.</summary>
        public const float CAM_CLOSE_DIST = 1.74f;
        public const float CAM_CLOSE_Y = 1.65f;

        bool closer;

        /// <summary>The camera is at the closer view, or on its way there.</summary>
        public bool CameraCloser => CameraOnWardrobe && closer;

        /// <summary>The closer view for the screen's aspect, in Godot's space like WardView: the hero stays at WARD_X of the width,
        /// clear of the cards.</summary>
        public static (GVec3 pos, GVec3 look) CloserView(double aspect, float listEnd = WardrobeRules.COL_RIGHT)
        {
            float x = (float)CamX(WardrobeRules.WardX(aspect, listEnd), CAM_CLOSE_DIST, aspect);
            return (new GVec3(x, CAM_CLOSE_Y, CAM_CLOSE_DIST), new GVec3(x, CAM_CLOSE_Y, 0f));
        }

        /// <summary>WARDROBE's view as it is chosen now.</summary>
        (GVec3 pos, GVec3 look) WardrobeView() => closer ? CloserView(Aspect(), listEnd) : WardView(Aspect(), listEnd);

        /// <summary>From where the camera looks now to the closer view, or back to WARDROBE's own.</summary>
        public void MoveCloser(bool to)
        {
            if (closer == to)
                return;
            closer = to;
            if (!CameraOnWardrobe)
                return;
            MoveCamera(true);
            FollowViewport();                   // (its way's end: the view chosen now)
        }
    }
}
