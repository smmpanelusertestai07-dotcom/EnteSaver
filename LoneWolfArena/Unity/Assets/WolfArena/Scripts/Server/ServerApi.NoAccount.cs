// Not in Godot (Tools/ported_from/gap_doors.txt NO ACCOUNT FOR THIS PHONE): a new phone the server makes no account for. It has two
// reasons: it holds all the accounts it takes (403 "server_full": Full, Godot's), or many new players came from this phone's network
// today (429 "accounts": Crowded), as in a hostel, or where a mobile network gives many phones one address. Godot takes the second
// for no answer: its pages say SERVER NOT REACHABLE, and it asks again every HELLO_RETRY_S. Here each page says what it is and what
// the player can do; nothing signed is sent meanwhile but the hello, at its own times; TRAINING needs no account and goes on.
using System;
using WolfArena.Core;

namespace WolfArena.Server
{
    public sealed partial class ServerApi
    {
        /// What the pages say for 429 "accounts" (how many the server takes is not told).
        public const string CROWDED_TEXT = "MANY NEW PLAYERS ON THIS NETWORK TODAY: TRY AGAIN TOMORROW, OR WITH ANOTHER NETWORK";
        /// Then the hello goes again this often while the lobby shows ..
        public const double CROWDED_RETRY_S = 1800.0;
        /// .. and once the player comes back to the lobby or to the app (he may be on another network now), at most this often.
        public const double CROWDED_SOON_S = 60.0;

        /// 429 "accounts": no account made for this phone today.
        public bool Crowded { get; private set; }

        long crowdedMs;                              // when it was last said (ticks)

        /// The server made no account for this phone (Full or Crowded) ..
        public bool NoAccount => Full || Crowded;

        /// .. and why, as the pages say it.
        public string NoAccountText() => Crowded ? CROWDED_TEXT : FullText();

        /// .. and as a call's answer that is not sent.
        string NoAccountErr() => Crowded ? "accounts" : "server_full";

        /// The relay takes only phones that have an account: Cloud does not ask it while there is none, whatever the reason ..
        bool IServerLink.Full => NoAccount;

        /// .. and says this one's in SERVER IS FULL's place.
        string INoAccountWhy.NoAccountLine() => Crowded ? CROWDED_TEXT : "";

        /// A hello was refused (OnHello): whether because no account is made, and when to ask again.
        void NoAccountSaid(string err)
        {
            if (err == "server_full" && !Full)
            {
                Full = true;                         // (no retry this run: the next start asks once more)
                Crowded = false;
                SetCoins(-1);
                FullChanged?.Invoke();
            }
            else if (err == "accounts" && !Full)
            {
                HelloOk = false;
                helloT = CROWDED_RETRY_S;
                crowdedMs = clock.TicksMs;
                if (Crowded)
                    return;
                Crowded = true;
                SetCoins(-1);
                AccountChanged?.Invoke();            // (the page that is open says it)
            }
        }

        /// Back in the lobby or in the app: how long until the hello still due goes (1 s; while Crowded CROWDED_SOON_S after the last).
        double HelloSoonS() => Crowded ? Math.Max(CROWDED_SOON_S - (clock.TicksMs - crowdedMs) / 1000.0, 1.0) : 1.0;
    }
}
