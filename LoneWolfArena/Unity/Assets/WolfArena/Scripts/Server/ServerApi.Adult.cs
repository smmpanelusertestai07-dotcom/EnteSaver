// Not in Godot (Tools/ported_from/gap_doors.txt ARE YOU 18 OR OLDER): paid rooms, buying coins and withdrawing are for players of 18 or
// older where the owner says so (the server's setting adult_only, false as built in). The player is asked once for his account, before
// the first of them (UI's CoinsAdult), and YES goes to the server (ADULT_PATH), which keeps it with the account; the phone keeps that
// it was said (ServerApi.Kept.cs), so nobody is asked twice. The server has the last word: a call it refuses for want of it (403
// ADULT_ERR: another phone, the game installed again) brings the question whatever the phone keeps. NO is told to nobody.
using System;
using WolfArena.Core;

namespace WolfArena.Server
{
    public sealed partial class ServerApi
    {
        /// POST {adult: true}: this account's player says that he is 18 or older. Sent again it changes nothing.
        public const string ADULT_PATH = "/v1/adult";
        /// 403: a call of an account that has not said so.
        public const string ADULT_ERR = "adult";
        /// Its words where the question cannot stand (the page that asked is gone): they name no part, as one of them may be switched off.
        public const string ADULT_TEXT = "ONLY FOR PLAYERS OF 18 OR OLDER";

        /// The server asks for it (its setting adult_only, said true).
        public bool AdultOnly() => Cfg.Get("adult_only") is bool yes && yes;

        /// The question is due before a paid room, buying or withdrawing: the server asks for it and this account has not said YES on
        /// this phone.
        public bool AsksAdult() => AdultOnly() && !Kept(KEPT_ADULT);

        /// YES: told to the server, and kept for this account once it answered. done(reply): without an answer nothing is kept.
        public void SayAdult(Action<ServerReply> done)
        {
            Request("POST", ADULT_PATH, new GDict { ["adult"] = true }, r =>
            {
                if (r.Ok)
                    Keep(KEPT_ADULT, true);
                done?.Invoke(r);
            });
        }

        /// 403 ADULT_ERR (OnReply): the server has no YES of this account, so neither has the phone; and its settings are asked again
        /// soon (this phone's may be older than adult_only).
        void AdultMissing()
        {
            Keep(KEPT_ADULT, false);
            CfgSoon();
        }
    }
}
