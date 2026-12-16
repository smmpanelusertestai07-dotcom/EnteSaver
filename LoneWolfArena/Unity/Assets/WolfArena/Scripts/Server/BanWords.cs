// Assembly WolfArena.Server (engine-free). The ban notice's words, new in Unity (no Godot source: OWNER CHANGE 15 Dec):
// a search the server refused (403 "banned" with {until, level, reason}: MatchSearch.BanUntil, BanLevel, BanReason)
// says why in plain words and until when, in India's clock (UTC + 5:30 always, never the phone's zone; English month
// names whatever the phone's language; a 12-hour clock), or FOR GOOD. No HELP and no APPEAL. The notice itself is
// UI/Screens/Report/BanNotice.cs.
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Server
{
    public static class BanWords
    {
        public const string TITLE = "ONLINE MATCHES ARE OFF FOR YOUR ACCOUNT";
        public const string TRAINING = "TRAINING STILL WORKS.";
        public const string FOR_GOOD = "FOR GOOD";
        public const string OK = "OK";
        /// The WHY line of "other", a missing and an unknown reason.
        public const string RULES_LINE = "BREAKING THE GAME'S RULES.";
        /// The WHY line by the ban's reason code: the match server's automatic ones (aim, tamper) and the owner's
        /// (the report reasons).
        public static readonly IReadOnlyDictionary<string, string> WHY = new Dictionary<string, string>(System.StringComparer.Ordinal)
        {
            ["aim"] = "AIM HELP WAS FOUND IN YOUR MATCHES.",
            ["tamper"] = "YOUR GAME SENT MATCH DATA THAT AN UNCHANGED GAME NEVER SENDS.",
            ["cheat"] = "CHEATING.",
            ["abuse_chat"] = "ABUSIVE CHAT.",
            ["abuse_voice"] = "ABUSIVE VOICE CHAT.",
            ["name"] = "AN OFFENSIVE NAME.",
            ["leaving"] = "LEAVING MATCHES AGAIN AND AGAIN.",
            ["other"] = RULES_LINE,
        };

        /// The WHY line for a reason code (RULES_LINE for "other", none or one this game does not know).
        public static string Why(string reason) =>
            reason != null && WHY.TryGetValue(reason, out string line) ? line : RULES_LINE;

        /// Until when: "UNTIL 18 DEC 2026, 9:30 PM IST" for a ban that ends (unix seconds), FOR GOOD for 0 (or less:
        /// no end the server could mean).
        public static string Until(long untilS)
        {
            if (untilS <= 0)
                return FOR_GOOD;
            ServerApi.DateParts d = ServerApi.DatetimeFromUnixTime(untilS + ServerApi.IST_S);
            long hour = d.Hour % 12 == 0 ? 12 : d.Hour % 12;
            return GStr.Format("UNTIL %d %s %d, %d:%02d %s IST", d.Day, ServerApi.MONTHS[(int)GMath.Clampi(d.Month - 1, 0, 11)],
                d.Year, hour, d.Minute, d.Hour < 12 ? "AM" : "PM");
        }

        /// The notice's lines under its title, in order: why, until when, TRAINING STILL WORKS.
        public static List<string> Lines(long untilS, string reason) => new List<string> { Why(reason), Until(untilS), TRAINING };
    }
}
