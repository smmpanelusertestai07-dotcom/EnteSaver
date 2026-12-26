// The match against bots as its screen reads it (IBayScreen): what BayMatch does not say under the same name.
using UnityEngine;
using WolfArena.Core.Rules.Bay;

namespace WolfArena.Game.Bay
{
    public sealed partial class BayMatch : IBayScreen
    {
        bool IBayScreen.There => this != null && You != null;
        public int Men => BayTown.MEN;
        bool IBayScreen.YouAlive => You.IsAlive;
        Vector3 IBayScreen.YouAt => You.transform.localPosition;
        double IBayScreen.YouYaw => You.AimYaw;
        Camera IBayScreen.Eye => You.Camera;
        Vector3 IBayScreen.InScene(Vector3 at) => transform.TransformPoint(at);
        int IBayScreen.YourPlace => Me.Place;
        string IBayScreen.OutByName => Me.OutBy?.Name;
        string IBayScreen.OutCause => Me.OutCause;
        string IBayScreen.WinnerName => Town.Winner?.Name;
        bool IBayScreen.CanWatch => true;

        void IBayScreen.Watch()
        {
            if (Seen == null || !Seen.Alive)
                WatchNext(false);
        }

        void IBayScreen.Hold(bool on) => Hold(on);
    }
}
