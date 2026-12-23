// The answers of the game's server in words, past Godot's own ERR_TEXT (which stays as server_api.gd has it: ServerConstsTests).
// Not in the Godot game at the pin (Tools/ported_from/gap_money.txt): it says SERVER NOT REACHABLE for every code it does not know.
// Here each code of the paid rooms, BUY COINS and WITHDRAW has a line of its own, an answer's fields are read where they say more
// than its code (until when: 403 "banned"; which part: 403 "off", 429 "slow"), and a code this build does not know says what the
// server wrote for it (`msg`).
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Server
{
    public sealed partial class ServerApi
    {
        /// The codes Godot's ERR_TEXT does not have (at most one line of the page each).
        public static readonly IReadOnlyDictionary<string, string> MORE_ERR_TEXT = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["banned"] = "YOUR ACCOUNT CANNOT PLAY ONLINE MATCHES RIGHT NOW.",
            ["kicked"] = "THE HOST REMOVED YOU FROM THIS ROOM",
            ["match_off"] = "THE MATCH SERVER IS OFF: NO FEE WAS TAKEN, TRY AGAIN IN A MINUTE",
            ["adult"] = "PAID ROOMS, BUYING AND WITHDRAWING ARE FOR PLAYERS 18 OR OLDER",
            ["update"] = "UPDATE THE GAME TO PLAY PAID ROOMS",
            ["name"] = "THIS NAME IS NOT TAKEN: CHOOSE ANOTHER ONE",
            ["clock"] = "THIS PHONE'S DATE AND TIME ARE WRONG: SET THEM TO AUTOMATIC, THEN TRY AGAIN",
            // (403 of a match search, a paid room's CREATE and its JOIN, before any fee: the app installed is not the game as it was released)
            ["integrity"] = "INSTALL THE GAME FROM ITS OFFICIAL PAGE: THIS COPY CANNOT PLAY ONLINE",
        };

        /// 403 "banned" {until}: until when, or for good (the words of a match search the server refused:
        /// Game.Online.Searches.BannedText, which tests keep the same).
        public const string BANNED_UNTIL = "YOUR ACCOUNT CANNOT PLAY ONLINE MATCHES UNTIL %s.";
        public const string BANNED_FOR_GOOD = "YOUR ACCOUNT CANNOT PLAY ONLINE MATCHES ANY MORE.";
        /// 403 "off" {what: "paid_size"}: the owner took this team size away (Cfg's paid_sizes come again soon).
        public const string SIZE_OFF_TEXT = "THIS ROOM SIZE IS NOT OFFERED RIGHT NOW: PICK ANOTHER ONE";
        /// 429 "slow" {what: "paid_rooms"}: the most paid rooms a day. Nothing asks again by itself.
        public const string ROOMS_DAY_TEXT = "TOO MANY PAID ROOMS TODAY: TRY AGAIN TOMORROW";
        /// 403 "off" {what: "withdraw", why: "restored", until}: WITHDRAW waits a while after RESTORE COINS.
        public const string RESTORED_WAIT_FMT = "COINS WERE RESTORED ON THIS PHONE: WITHDRAWALS OPEN AGAIN %s";

        /// Whether an answer says that the part itself is closed now (NOT AVAILABLE RIGHT NOW and why: a maintenance, or
        /// the part switched off), and not only what this call asked for (a team size) or this account (`why`).
        public static bool SaysClosed(string err, GDict data = null)
        {
            if (err == "maintenance")
                return true;
            if (err != "off")
                return false;
            string what = Said(data, "what");
            return Said(data, "why") == "" && (what == "" || Has(FEATURES, what));
        }

        /// What an answer's own fields say of its code ("" when they say no more than the code).
        static string AnswerText(string err, GDict data)
        {
            switch (err)
            {
                case "banned":
                    object until = data.Get("until");
                    if (!IsNum(until))
                        return "";
                    long s = GV.Int(until);              // (unix seconds)
                    return s <= 0 ? BANNED_FOR_GOOD : GStr.Format(BANNED_UNTIL, IstText(s * 1000));
                case "off" when Said(data, "what") == "paid_size":
                    return SIZE_OFF_TEXT;
                case "off" when Said(data, "why") == "restored" && IsNum(data.Get("until")):
                    return GStr.Format(RESTORED_WAIT_FMT, IstText(GV.Int(data.Get("until"))));     // (unix ms)
                case "slow" when Said(data, "what") == "paid_rooms":
                    return ROOMS_DAY_TEXT;
                case "slow" when Said(data, "why") == "spend":
                case "name":
                    return ServersWords(data);
            }
            return "";
        }

        /// The server's own words of an answer (`msg`) as the pages write their lines: one line, in capitals ("" none).
        static string ServersWords(GDict data) => GStr.ToUpper(CleanText(data?.Get("msg"), CFG_TEXT_MAX));

        /// A text field of an answer ("" none).
        static string Said(GDict data, string key) => data?.Get(key) as string ?? "";

        /// Whether this game has words of its own for the code.
        internal static bool KnowsErr(string err) =>
            err != null && (ERR_TEXT.ContainsKey(err) || MORE_ERR_TEXT.ContainsKey(err) || err == OTHER_APP || err == DAY_CAP_ERR || err == "net");
    }
}
