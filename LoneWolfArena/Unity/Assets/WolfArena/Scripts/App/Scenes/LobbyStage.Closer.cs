// WARDROBE's nearer views, this game's own (the Godot game's wardrobe has one view, _ward_view): a tap on the hero brings the
// camera to his head and chest, another one takes it back to the whole of him; the magnifier beside him goes on to his shoes as
// well (UI/Screens/Wardrobe: HeroDrag, Wardrobe.TapHero, Wardrobe.NextView). The way is MoveCamera's (LobbyStage.Wardrobe.cs):
// CAM_MOVE_S, easing out.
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

        /// <summary>The view of his shoes: from 1.5 m away and knee-high, a little down, 1 m of him from the floor up.</summary>
        public const float CAM_SHOES_DIST = 1.5f;
        public const float CAM_SHOES_Y = 0.55f;
        public const float CAM_SHOES_LOOK_Y = 0.35f;

        enum NearView { Whole, Chest, Shoes }

        NearView nearView;

        /// <summary>The camera is at his head and chest, or on its way there.</summary>
        public bool CameraCloser => CameraOnWardrobe && nearView == NearView.Chest;

        /// <summary>The camera is at his shoes, or on its way there.</summary>
        public bool CameraAtShoes => CameraOnWardrobe && nearView == NearView.Shoes;

        /// <summary>The closer view for the screen's aspect, in Godot's space like WardView: the hero stays at WARD_X of the width,
        /// clear of the cards.</summary>
        public static (GVec3 pos, GVec3 look) CloserView(double aspect) => BesideTheCards(aspect, CAM_CLOSE_DIST, CAM_CLOSE_Y, CAM_CLOSE_Y);

        /// <summary>The view of his shoes for the screen's aspect, at the same place of the width.</summary>
        public static (GVec3 pos, GVec3 look) ShoesView(double aspect) => BesideTheCards(aspect, CAM_SHOES_DIST, CAM_SHOES_Y, CAM_SHOES_LOOK_Y);

        static (GVec3 pos, GVec3 look) BesideTheCards(double aspect, float dist, float y, float lookY)
        {
            float x = (float)CamX(WardrobeRules.WARD_X, dist, aspect);
            return (new GVec3(x, y, dist), new GVec3(x, lookY, 0f));
        }

        /// <summary>WARDROBE's view as it is chosen now.</summary>
        (GVec3 pos, GVec3 look) WardrobeView() => nearView == NearView.Chest ? CloserView(Aspect())
            : nearView == NearView.Shoes ? ShoesView(Aspect()) : WardView(Aspect());

        /// <summary>From where the camera looks now to his head and chest, or back to WARDROBE's own view.</summary>
        public void MoveCloser(bool to) => MoveNear(to ? NearView.Chest : NearView.Whole);

        /// <summary>From where the camera looks now down to his shoes.</summary>
        public void MoveToShoes() => MoveNear(NearView.Shoes);

        void MoveNear(NearView to)
        {
            if (nearView == to)
                return;
            nearView = to;
            if (!CameraOnWardrobe)
                return;
            MoveCamera(true);
            FollowViewport();                   // (its way's end: the view chosen now)
        }
    }
}
