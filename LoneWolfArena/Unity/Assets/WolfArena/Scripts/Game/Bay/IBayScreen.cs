// What the screen of MONSOON BAY reads of its match and asks of it: the top line and the arrow (UI.Hud/BayHud), the map page, the end
// page. The match against bots (BayMatch) and the one against real players (Game/Online/OnlineBayView) both answer it, so that
// there is one screen for both. Places are in the match's own space (metres, the map's middle at 0; z to the north).
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Game.Bay
{
    public interface IBayScreen
    {
        /// <summary>The player's man stands in the scene (false once the scene goes).</summary>
        bool There { get; }
        BayWorld World { get; }
        BayWater Water { get; }
        BayWaterView WaterView { get; }

        // the match
        /// <summary>s since the match began: the water goes by it.</summary>
        double Clock { get; }
        /// <summary>More than the player are in it; how many landed.</summary>
        bool Many { get; }
        int Men { get; }
        int AliveCount { get; }
        int YourKills { get; }
        /// <summary>The landing is still being chosen; and nobody may move yet: the boats, the look round.</summary>
        bool Choosing { get; }
        bool InBoats { get; }
        /// <summary>One man stands: the match is played.</summary>
        bool Over { get; }

        // the water that comes next
        /// <summary>The place whose flood is told, or -1; s until the next water; whether that is the river's.</summary>
        int NextPlace { get; }
        double NextIn { get; }
        bool NextIsRiver { get; }
        string NameOf(int field);
        /// <summary>The place 0..8 the player is in, else -1.</summary>
        int YourField { get; }

        // the player's man
        bool YouAlive { get; }
        Vector3 YouAt { get; }
        /// <summary>Where he looks (radians, 0 to the south, as the map has it).</summary>
        double YouYaw { get; }
        Camera Eye { get; }
        /// <summary>The level of the helmet (0) or the vest (1) of the one on the screen, 0 for none.</summary>
        int Wears(int piece);
        Vector3? DryGround { get; }
        float DryMetres { get; }
        Vector3? NearestGun { get; }
        float GunMetres { get; }

        // his own mark on the map
        Vector3? Mark { get; }
        float MarkMetres { get; }
        /// <summary>The mark goes to a spot of the map (`x` east, `z` south).</summary>
        void SetMark(float x, float z);
        void TakeMark();
        /// <summary>A place of the match in the scene.</summary>
        Vector3 InScene(Vector3 at);

        // what lies within his reach, and what he took last
        int ListCount { get; }
        BayItem Listed(int i);
        void TakeListed(int i);
        string Took { get; }
        double TookAt { get; }

        // the end
        BayEnd Ended { get; }
        /// <summary>Since when he is out or has won, and since when one man stands (s of the phone's clock; 0: not yet).</summary>
        float EndedAt { get; }
        float OverAt { get; }
        int YourPlace { get; }
        int YourDamage { get; }
        int BestHit { get; }
        int YourTime { get; }
        /// <summary>Who put him out (null: nobody), else what: "self", "zone", "fall"; and with which gun.</summary>
        string OutByName { get; }
        string OutCause { get; }
        WeaponDef OutGun { get; }
        /// <summary>Who won (null: not yet).</summary>
        string WinnerName { get; }
        /// <summary>The match as the profile keeps it (null: not over, or not kept).</summary>
        GDict Result { get; }

        /// <summary>Who is out may watch those left: WATCH, NEXT.</summary>
        bool CanWatch { get; }
        void Watch();
        void WatchNext(bool another);
        void Again();
        void ToLobby();
        /// <summary>A page lies over the match: against bots it waits.</summary>
        void Hold(bool on);
    }
}
