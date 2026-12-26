// The online match's view as a match on the big map uses it (Game/Online/OnlineBayView.cs; no Godot source: Tools/ported_from/
// unity_only.txt). It does there what it does in the halls: the room's events drawn and heard, the round's flow, the pause, the
// controls. Three things are not its own there: the walls of the players stand in that map's boxes, the hall's flood is not built,
// and what stays of the match (the record in the profile, the page at its end) is the big map's.
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Game.Online
{
    public sealed partial class OnlineArenaView
    {
        /// Who keeps the match's record and shows its end, where this view does not.
        public interface IBooks
        {
            /// RecordLeft: the player goes, or the line is lost for good.
            void Left();
            /// RecordEnded: the match was called off, or was over before this phone was back.
            void Ended();
            /// RecordDecided: the match is decided and the app goes to the background.
            void Decided();
            /// ShowResults: the time of the match's last words is over.
            void Show();
        }

        /// Null: this view keeps them itself (the halls).
        public IBooks Books { get; private set; }

        bool ownWater;                  // the map has its own water: no ZoneWall

        /// The match is played on the big map: before BindHud and Bind. `walls`: the boxes of its map, for the walls the players put up.
        public void OnBigMap(MotionWorld walls, IBooks books)
        {
            ownWater = true;
            wallWorld = walls;
            Books = books;
        }
    }
}
