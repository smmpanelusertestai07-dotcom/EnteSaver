// CUPS, new in Unity (no Godot source; design/CUPS.txt): what the page says and offers for what the server said (CupsData).
// The server decides everything; this only turns its answer into words, the one button and the time of the next ask. A free cup
// has no word about coins, entries or prizes anywhere. Times are India's clock; no line counts down.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using WolfArena.Core;

namespace WolfArena.Server
{
    /// What the page's button does now. None: no button; Stand: nothing to press now, it says where he stands; See: the table or the
    /// tree; Send: his team's code to his friends.
    public enum CupAct : byte { None, Join, Queue, Check, Ready, Play, Waiting, Stand, See, Send }

    /// One of the facts of a cup that has not begun: ENTRY, what place 1 wins, SEATS, STARTS: a word and a big number.
    public struct CupFact
    {
        public string Label, Value;
        /// 0 none, 1 a coin, 2 a diamond stands before the value.
        public byte Mark;
    }

    /// The state of this player as the page's foot says it: a big line and a small one.
    public struct CupLine
    {
        public string Head, Sub;
        /// The line is good news (teal) or bad news (vermilion), else plain.
        public int Mood;
    }

    public static class CupsRules
    {
        public const string PATH = "/v1/cups", CUP_PATH = "/v1/cup/";
        public const string JOIN = "join", LEAVE = "leave", CHECK_IN = "check", READY = "ready", STOP = "stop";
        public const string LEAGUE = "league", KNOCKOUT = "knockout";
        public const string SIGN = "sign", CHECK = "check", SET = "set", RUN = "run", DONE = "done", PAID = "paid", OFF = "off";
        public const string IN = "in", WAIT = "wait", LEFT = "left", OUT = "out";

        /// The places of the waiting list (server/src/cups.js CUP.WAITING); the digits of a team's code.
        public const int WAITING_MAX = 32, CODE_LEN = 6;

        public const string TITLE = "CUPS";
        public const string NO_CUPS = "NO CUPS NOW", NO_NET = "NO INTERNET", FAILED = "THE CUPS COULD NOT BE LOADED";
        public const string LOADING = "LOADING...";

        /// The page asks again after so many seconds: a list or a cup far off, one whose check-in is near or open, one he plays in,
        /// and while he waits for a match (the server forgets who has not said so for 20 s).
        public const double FAR_S = 30, NEAR_S = 10, RUN_S = 6, READY_S = 3;

        public static bool IsPhase(string p)
        {
            switch (p)
            {
                case SIGN: case CHECK: case SET: case RUN: case DONE: case PAID: case OFF: return true;
                default: return false;
            }
        }

        // ------------------------------------------------------------------ the clock

        /// "8:00 PM" in India.
        public static string TimeText(long ms)
        {
            ServerApi.DateParts d = ServerApi.DatetimeFromUnixTime(ms / 1000 + ServerApi.IST_S);
            long hour = d.Hour % 12 == 0 ? 12 : d.Hour % 12;
            return GStr.Format("%d:%02d %s", hour, d.Minute, d.Hour < 12 ? "AM" : "PM");
        }

        const long DAY_S = 86400;
        static readonly string[] DAYS = { "THU", "FRI", "SAT", "SUN", "MON", "TUE", "WED" };      // (1 Jan 1970 was a Thursday)

        /// "TODAY", "TOMORROW", "YESTERDAY", else "SUN 27 DEC", seen from `nowMs` (the server's clock), in India.
        public static string DayText(long ms, long nowMs)
        {
            long at = ms / 1000 + ServerApi.IST_S, now = nowMs / 1000 + ServerApi.IST_S;
            long days = at / DAY_S - now / DAY_S;
            if (days == 0)
                return "TODAY";
            if (days == 1)
                return "TOMORROW";
            if (days == -1)
                return "YESTERDAY";
            ServerApi.DateParts d = ServerApi.DatetimeFromUnixTime(at);
            return GStr.Format("%s %d %s", DAYS[(int)(at / DAY_S % 7)], d.Day, ServerApi.MONTHS[(int)GMath.Clampi(d.Month - 1, 0, 11)]);
        }

        /// "TODAY 8:00 PM".
        public static string WhenText(long ms, long nowMs) => DayText(ms, nowMs) + " " + TimeText(ms);

        // ------------------------------------------------------------------ a cup's card

        /// The entry on the card of a free cup; a cup with an entry shows its number beside the coin.
        public const string FREE = "FREE";

        /// "9 PLACES LEFT", "FULL".
        public static string PlacesText(CupCard c)
        {
            if (c.Left == 1)
                return c.Teams ? "1 TEAM PLACE LEFT" : "1 PLACE LEFT";
            return c.Left > 0 ? GStr.Format(c.Teams ? "%d TEAM PLACES LEFT" : "%d PLACES LEFT", c.Left) : "FULL";
        }

        /// What this player is in the cup ("" nothing).
        public static string MineText(CupCard c) =>
            !c.Mine ? "" : c.Next != null ? "YOUR MATCH" : c.Phase == CHECK && !c.Checked ? "CHECK IN NOW" : c.Place > 0 ? GStr.Format("YOUR PLACE: %d", (long)c.Place) : c.Me == WAIT ? c.Teams ? "NO PLACE YET" : "WAITING LIST" : "YOU ARE IN";

        /// The one tag of a card: what he is in the cup, else where it stands.
        public static string TagText(CupCard c)
        {
            string mine = c.Phase == OFF ? "" : MineText(c);
            if (mine.Length != 0)
                return mine;
            switch (c.Phase)
            {
                case SIGN: case CHECK: return PlacesText(c);
                case SET: return "STARTS SOON";
                case RUN: return "LIVE";
                case OFF: return "CALLED OFF";
                default: return "OVER";
            }
        }

        public static string KindText(CupCard c) => c.League ? "LEAGUE" : "KNOCK-OUT";

        /// Under the cup's name on its page: "1 VS 1   LEAGUE UNTIL 9:30 PM".
        public static string FactsText(CupCard c) =>
            (c.Teams ? "4 VS 4   " : "1 VS 1   ") + (c.League && c.Ends > 0 ? "LEAGUE UNTIL " + TimeText(c.Ends) : KindText(c));

        // ------------------------------------------------------------------ the rules

        /// How it goes, a few short lines: the first ones of RULES.
        public static List<string> HowLines(CupView v)
        {
            CupCard c = v.Card;
            var l = new List<string>();
            if (c.Teams)
                l.Add("FOUR PLAY TOGETHER: ONE MAKES THE TEAM, THREE FRIENDS COME WITH ITS CODE" + (c.Free ? "." : ". EACH PAYS HIS OWN ENTRY."));
            if (c.League)
            {
                l.Add(GStr.Format(c.Teams ? "PLAY %d MATCHES ANY TIME FROM %s TO %s, NEVER THE SAME TEAM TWICE." : "PLAY %d MATCHES ANY TIME FROM %s TO %s, NEVER THE SAME PLAYER TWICE.", (long)c.GamesMax, TimeText(c.Start), TimeText(c.Ends)));
                l.Add("A WIN GIVES 3 POINTS, EVERY ROUND YOU WIN 0.1. THE BEST OF THE TABLE WINS THE CUP.");
            }
            else
            {
                l.Add("WIN AND YOU GO ON. LOSE AND YOU ARE OUT.");
                l.Add("THE TWO WHO LOSE THE SEMI-FINALS PLAY FOR PLACE 3.");
            }
            l.Add(GStr.Format(c.Teams ? "WHEN YOUR MATCH IS CALLED, COME WITHIN %d MINUTES, OR YOUR TEAM PLAYS WITHOUT YOU." : "WHEN YOUR MATCH IS CALLED, COME WITHIN %d MINUTES, OR IT IS LOST.", (long)c.LateMin));
            l.Add(GStr.Format(c.Teams ? "ALL FOUR CHECK IN FROM %s TO %s, OR THE PLACE GOES TO THE NEXT TEAM." : "CHECK IN FROM %s TO %s, OR YOUR PLACE GOES TO THE WAITING LIST.", TimeText(v.Check), TimeText(v.Close)));
            l.Add(GStr.Format(c.Teams ? "AT LEAST %d TEAMS, OR THE CUP IS CALLED OFF%s." : "AT LEAST %d PLAYERS, OR THE CUP IS CALLED OFF%s.", c.Least, c.Free ? "" : " AND EVERY ENTRY COMES BACK"));
            if (!c.Free && v.PayNow != null)
                l.Add(GStr.Format("%d ENTRIES OF %d COINS: %d. THE GAME KEEPS %d, THE REST IS PAID OUT.", (long)v.PayNow.Players * c.Side, (long)c.Entry, (long)v.PayNow.In, (long)v.PayNow.House));
            return l;
        }

        static readonly string[] FreeRules =
        {
            "ONE PERSON, ONE ACCOUNT, ONE PHONE.",
            "CHECK IN 15 TO 5 MINUTES BEFORE THE START. IF YOU DO NOT, YOUR PLACE GOES TO THE WAITING LIST.",
            "THREE MINUTES LATE: THE MATCH IS LOST.",
            "PLAY TO WIN. NO HELP FOR THE OTHER SIDE, NO LOSING ON PURPOSE, NO TEAMING UP.",
            "DO NOT WATCH A STREAM OF YOUR OWN MATCH. STREAMS RUN 5 MINUTES LATE.",
            "ONLY OUR UNCHANGED APP, ONLY ON A PHONE. NO EMULATOR, NO SCRIPT, NO EXTRA TOOL.",
            "IF YOU DROP OUT, COME BACK. THE MATCH DOES NOT WAIT.",
            "IF OUR SERVER FAILS, THE MATCH IS PLAYED AGAIN. IF THAT IS NOT POSSIBLE, THE CUP IS CALLED OFF.",
            "TIES: POINTS, THEN WINS, THEN OUTS, THEN THE DIRECT MATCH, ELSE THE PLACE IS SHARED.",
            "THE PLACES STAND AS SOON AS THE LAST MATCH IS OVER.",
            "CHEATING: 7 DAYS OUT, THE SECOND TIME FOR GOOD. THE PLACE GOES TO THE NEXT.",
            "YOU CAN OBJECT ONCE, WITHIN 72 HOURS, UNDER SUPPORT. A PERSON ANSWERS WITHIN 48 HOURS.",
        };

        static readonly string[] EntryRules =
        {
            "ONLY FROM 18 YEARS ON. ONE PERSON, ONE ACCOUNT, ONE PHONE, ONE UPI ID.",
            "CHECK IN 15 TO 5 MINUTES BEFORE THE START. MISS IT, LEAVE BEFORE THE START OR GET NO PLACE, AND YOUR ENTRY COMES BACK.",
            FreeRules[2], FreeRules[3], FreeRules[4], FreeRules[5],
            "AFTER THE START YOUR ENTRY STAYS IN. IF YOU DROP OUT, COME BACK: THE MATCH DOES NOT WAIT.",
            "IF OUR SERVER FAILS, THE MATCH IS PLAYED AGAIN. IF THAT IS NOT POSSIBLE, ALL ENTRIES COME BACK.",
            FreeRules[8],
            "A PERSON LOOKS AT THE MATCHES FIRST, THEN ALL PRIZES COME AT ONCE, INTO YOUR WALLET.",
            "CHEATING: 7 DAYS OUT, THE SECOND TIME FOR GOOD. THE PRIZE GOES TO THE NEXT.",
            FreeRules[11],
        };

        /// The rules, twelve short lines (a knock-out has no points: its ties are played out).
        public static IReadOnlyList<string> Rules(CupCard c)
        {
            string[] all = (string[])(c.Free ? FreeRules : EntryRules).Clone();
            if (!c.League)
                all[8] = "THERE ARE NO TIES: EVERY MATCH HAS A WINNER. WHO GOES OUT IN THE SAME ROUND SHARES THE PLACE.";
            if (c.Teams)
            {
                all[1] = c.Free ? "ALL FOUR CHECK IN 15 TO 5 MINUTES BEFORE THE START. IF ONE DOES NOT, THE PLACE GOES TO THE NEXT TEAM."
                    : "ALL FOUR CHECK IN 15 TO 5 MINUTES BEFORE THE START. LEAVE BEFORE IT, OR NOT ALL FOUR THERE: YOUR ENTRY COMES BACK.";
                all[2] = "THREE MINUTES LATE: YOUR TEAM PLAYS WITHOUT YOU. NOBODY OF IT THERE: THE MATCH IS LOST.";
                all[3] = "PLAY TO WIN. NO HELP FOR THE OTHER SIDE, NO LOSING ON PURPOSE.";
                if (!c.Free)
                    all[9] = "A PERSON LOOKS AT THE MATCHES FIRST, THEN ALL PRIZES COME AT ONCE: A TEAM'S PRIZE IN FOUR EQUAL PARTS, INTO YOUR WALLETS.";
                all[10] = "CHEATING: 7 DAYS OUT, THE SECOND TIME FOR GOOD. THE WHOLE TEAM IS OUT OF THE CUP, THE " + (c.Free ? "PLACE" : "PRIZE") + " GOES TO THE NEXT.";
            }
            return new ReadOnlyCollection<string>(all);
        }

        // ------------------------------------------------------------------ the one button

        /// What the button does for this player now. `door`: his phone waits at the door of its match; `looking`: it says that he
        /// is ready for one.
        public static CupAct ActOf(CupView v, bool door, bool looking)
        {
            CupCard c = v.Card;
            if (c.Mine)
            {
                if (c.Phase == CHECK && !v.Checked)
                    return CupAct.Check;
                if (c.Phase == PAID || c.Phase == DONE)
                    return CupAct.See;
                if (Short(v))
                    return CupAct.Send;
                if (c.Phase != RUN || c.Me != IN)
                    return c.Phase == OFF ? CupAct.None : CupAct.Stand;
                if (v.Next != null)
                    return v.Next.Without ? CupAct.See : door ? CupAct.Waiting : CupAct.Play;
                if (c.League)
                    return v.GamesLeft <= 0 ? CupAct.See : looking ? CupAct.Waiting : CupAct.Ready;
                return v.Still ? CupAct.Stand : CupAct.See;
            }
            if (c.Me == OUT || !(c.Phase == SIGN || c.Phase == CHECK || (c.Phase == SET && !c.Teams)))
                return CupAct.None;
            if (c.Left > 0)
                return CupAct.Join;
            return c.Phase != SET && c.Waiting < WAITING_MAX ? CupAct.Queue : CupAct.None;
        }

        /// His team has not its four yet, and somebody can still come with its code.
        public static bool Short(CupView v) => v.Card.Teams && v.Card.Mine && (v.Card.Phase == SIGN || v.Card.Phase == CHECK) && v.Mates.Count < v.Card.Side;

        /// I HAVE A CODE stands beside the button: he can still come to a friend's team.
        public static bool CanCode(CupView v) => v.Card.Teams && !v.Card.Mine && v.Card.Me != OUT && (v.Card.Phase == SIGN || v.Card.Phase == CHECK);

        public const string HAVE_CODE = "I HAVE A CODE", CODE_HINT = "A FRIEND'S CODE: 6 DIGITS";

        /// What goes to his friends: the code, and where it goes. Never a word about coins or prizes: an invite is not an advert.
        public static string InviteText(CupView v, string downloadLink) =>
            "PLAY THE " + v.Card.Name + " IN MY TEAM! CODE: " + v.Code + ". IN THE GAME OPEN MODES, CUPS, THIS CUP, THEN " + HAVE_CODE + "."
            + (string.IsNullOrEmpty(downloadLink) ? "" : " GET THE GAME: " + downloadLink);

        /// The button's word ("" no button: there is nothing for him to press now).
        public static string ActText(CupAct a, CupView v)
        {
            switch (a)
            {
                case CupAct.Join: return v.Card.Teams ? "MAKE A TEAM" : "SIGN UP";
                case CupAct.Queue: return v.Card.Teams ? "MAKE A TEAM" : "JOIN WAITING LIST";
                case CupAct.Send: return "SEND THE CODE";
                case CupAct.Check: return "CHECK IN";
                case CupAct.Ready: return "FIND MY MATCH";
                case CupAct.Play: return "PLAY";
                case CupAct.See: return v.Card.Phase == RUN ? v.Card.League ? "SEE THE TABLE" : "SEE THE TREE" : "SEE RESULT";
                default: return "";
            }
        }

        /// ENTRY, PLACE 1 WINS, SEATS and STARTS. The prize of place 1 is for the players there are now (NOW, until it is full); a free
        /// cup has no word about money.
        public static List<CupFact> Facts(CupView v, long nowMs)
        {
            CupCard c = v.Card;
            var l = new List<CupFact> { new CupFact { Label = "ENTRY", Value = c.Free ? FREE : GStr.Format("%d", (long)c.Entry), Mark = (byte)(c.Free ? 0 : 1) } };
            if (!c.Free)
                l.Add(new CupFact
                {
                    Label = (c.Teams ? "PLACE 1, EACH" : "PLACE 1 WINS") + (c.Players < c.Most ? " NOW" : ""),
                    Value = GStr.Format("%d", (long)(v.PayNow != null && v.PayNow.Places.Count > 0 ? v.PayNow.Places[0] : 0)), Mark = 2,
                });
            else if (c.Award == "plate")
                l.Add(new CupFact { Label = "PLACE 1 WINS", Value = "THE PLATE" });
            l.Add(new CupFact { Label = c.Teams ? "TEAMS" : "SEATS", Value = GStr.Format("%d / %d", (long)c.Players, (long)c.Most) });
            l.Add(new CupFact { Label = "STARTS " + DayText(c.Start, nowMs), Value = TimeText(c.Start) });
            return l;
        }

        /// The round of the match he is called to: "SEMI-FINALS", "PLACE 3", of a league "MATCH 2 OF 4".
        public static string MatchText(CupView v)
        {
            if (v.Card.League)
                return GStr.Format("MATCH %d OF %d", (long)Math.Min(v.Results.Count + 1, v.Card.GamesMax), (long)v.Card.GamesMax);
            if (v.Third != null && v.Third.Me >= 0 && !v.Third.Over)
                return "PLACE 3";
            for (int r = v.Rounds.Count - 1; r >= 0; r--)
                foreach (CupNode n in v.Rounds[r])
                    if (n.Me >= 0 && !n.Over)
                        return RoundText(r + 1, v.Rounds.Count);
            return "";
        }

        /// Between two rounds: who can come against him next ("" not known).
        public static string NextText(CupView v)
        {
            for (int r = 1; r < v.Rounds.Count; r++)
                for (int i = 0; i < v.Rounds[r].Count; i++)
                {
                    CupNode n = v.Rounds[r][i];
                    if (n.Me < 0 || n.Over)
                        continue;
                    string who = n.Me == 0 ? n.B.Length != 0 ? n.B : OpenText(v, r, i, 1) : n.A.Length != 0 ? n.A : OpenText(v, r, i, 0);
                    return who == "..." ? "" : "NEXT: " + who;
                }
            return "";
        }

        /// LEAVE stands beside it until the cup begins.
        public static bool CanLeave(CupView v) => CanLeave(v.Card);

        public static bool CanLeave(CupCard c) => c.Mine && (c.Phase == SIGN || c.Phase == CHECK || c.Phase == SET);

        // ------------------------------------------------------------------ this player's state

        static CupLine Line(string head, string sub = "", int mood = 0) => new CupLine { Head = head, Sub = sub, Mood = mood };

        /// The foot of the page: where this player stands and what comes next.
        public static CupLine StateOf(CupView v, bool door, bool looking)
        {
            CupCard c = v.Card;
            string back = c.Free ? "" : "YOUR ENTRY CAME BACK";
            if (c.Phase == OFF)
                return Line(OffText(c.Why), c.Me.Length == 0 ? "" : back, -1);
            if (c.Me == OUT)
                return Line(v.MeWhy == "ban" ? "YOU ARE BANNED FROM MATCHES" : v.MeWhy == "team" ? "YOUR TEAM IS OUT OF THIS CUP" : "YOU WERE TAKEN OUT OF THIS CUP", "", -1);
            if (c.Mine)
                return c.Me == WAIT ? Queued(v) : Seated(v, door, looking);
            // (his own place comes first, also once the cup has begun: the waiting list is nobody's word any more then)
            if (c.Me == LEFT && v.MeWhy == "late")
                return Line("YOU DID NOT CHECK IN", back, -1);
            if (c.Me == LEFT && v.MeWhy == "team")
                return Line("YOUR TEAM WAS NOT COMPLETE", back, -1);
            if (c.Me == LEFT && v.MeWhy == "full")
                return Line("NO PLACE CAME FREE", back, -1);
            if (c.Me == LEFT && v.MeWhy == "self" && !c.Began)
                return Line("YOU LEFT THIS CUP", back);
            if (c.Began)
                return Line(c.Phase == RUN ? "THIS CUP IS LIVE" : "THIS CUP IS OVER");
            if (c.Teams && c.Phase == SET)
                return Line("SIGN-UP IS CLOSED");
            if (c.Left > 0)
                return Line(PlacesText(c), c.Phase == SIGN ? CheckFrom(v) : "");
            return Line("FULL", c.Phase != SET && c.Waiting > 0 ? GStr.Format("%d WAITING", (long)c.Waiting) : "");
        }

        static string CheckFrom(CupView v) => "CHECK IN FROM " + TimeText(v.Check);
        static string Until(long ms) => "UNTIL " + TimeText(ms);

        static CupLine Queued(CupView v)
        {
            if (v.Card.Phase == CHECK && !v.Checked)
                return Line("CHECK IN NOW", Until(v.Close));
            if (Short(v))
                return Line(GStr.Format("YOUR TEAM: %d OF %d", (long)v.Mates.Count, (long)v.Card.Side), "", 1);
            return Line("ON THE WAITING LIST", v.Card.Phase == SIGN ? CheckFrom(v) : v.Card.Teams ? AllChecked(v) : "CHECKED IN");
        }

        // the check-in of his team: how many of the four have done it
        static string AllChecked(CupView v)
        {
            int n = 0;
            foreach (CupMate m in v.Mates)
                n += m.Checked ? 1 : 0;
            return n >= v.Card.Side ? "ALL FOUR CHECKED IN" : GStr.Format("%d OF %d CHECKED IN", (long)n, (long)v.Card.Side);
        }

        static CupLine Seated(CupView v, bool door, bool looking)
        {
            CupCard c = v.Card;
            switch (c.Phase)
            {
                case SIGN:
                    return Line(c.Teams ? "YOUR TEAM IS IN" : "YOU ARE IN", CheckFrom(v), 1);
                case CHECK when !v.Checked:
                    return Line("CHECK IN NOW", Until(v.Close));
                case CHECK when c.Teams:
                    return Line("CHECKED IN", AllChecked(v), 1);
                case CHECK:
                case SET:
                    return Line("CHECKED IN", "STAY IN THE APP", 1);          // (the call to his match comes on a page of the menu)
                case RUN when c.Teams && v.Next != null && v.Next.Without:
                    return Line("YOUR TEAM PLAYS WITHOUT YOU");
                case RUN when v.Next != null:
                    if (v.Next.Playing)
                        return Line("YOUR MATCH IS ON", "", 1);
                    return door ? Line(c.Teams ? "WAITING FOR ALL EIGHT" : "WAITING FOR " + v.Next.Vs, Until(v.Next.Late), 1) : Line("YOUR MATCH", "BE THERE BY " + TimeText(v.Next.Late), 1);
                case RUN when c.League:
                    if (v.GamesLeft <= 0)
                        return Line(v.Results.Count >= c.GamesMax ? GStr.Format("ALL %d MATCHES PLAYED", (long)c.GamesMax) : "NO MATCH LEFT", Until(c.Ends));
                    // (the search goes on only while this page is open)
                    return looking ? Line("LOOKING FOR YOUR MATCH", "STAY ON THIS PAGE", 1) : Line(GStr.Format(v.GamesLeft == 1 ? "%d MATCH LEFT" : "%d MATCHES LEFT", v.GamesLeft), Until(c.Ends));
                case RUN:
                    // (the final or the match for place 3 is won, the other one still goes on)
                    if (!v.Still)
                        return v.Results.Count > 0 && v.Results[v.Results.Count - 1].Won ? Line("YOU WON YOUR LAST MATCH", "", 1) : Line("YOU ARE OUT");
                    return Line("WAIT FOR YOUR NEXT MATCH", NextText(v), 1);
                case DONE:
                    return Line(PlaceText(v), c.Free ? "" : v.Held ? "YOUR MATCHES ARE CHECKED FIRST" : "THE PRIZES ARE BEING CHECKED", v.Place == 1 && !v.Held ? 1 : 0);
                default:
                    return Line(PlaceText(v), !c.Free && v.Prize > 0 ? GStr.Format("%d DIAMONDS ARE IN YOUR WALLET", v.Prize) : "", v.Place == 1 || v.Prize > 0 ? 1 : 0);
            }
        }

        public static string PlaceText(CupView v) => v.Place <= 0 ? "THE CUP IS OVER" : v.Place == 1 ? "YOU WON THE CUP" : GStr.Format("YOUR PLACE: %d", v.Place);

        /// Why a cup was called off.
        public static string OffText(string why)
        {
            switch (why)
            {
                case "few": return "CALLED OFF: NOT ENOUGH PLAYERS";
                case "nobody": return "CALLED OFF: NOBODY PLAYED";
                case "broken": return "CALLED OFF: OUR SERVER FAILED";
                default: return "CALLED OFF BY THE TEAM";
            }
        }

        // ------------------------------------------------------------------ the tables

        /// The rounds of a tree from its end: "FINAL", "SEMI-FINALS", "QUARTER-FINALS", else "ROUND 1".
        public static string RoundText(int round, int rounds)
        {
            switch (rounds - round)
            {
                case 0: return "FINAL";
                case 1: return "SEMI-FINALS";
                case 2: return "QUARTER-FINALS";
                default: return GStr.Format("ROUND %d", round);
            }
        }

        /// Who can still come to an open side of the tree: "RAVI OR KIRAN", the two of the match before it (round and match from 0;
        /// "..." while they are not known). It is the same for the match for place 3: one of the two comes there.
        public static string OpenText(CupView v, int round, int match, int side)
        {
            int from = match * 2 + side;
            if (round < 1 || from >= v.Rounds[round - 1].Count)
                return "...";
            CupNode n = v.Rounds[round - 1][from];
            return n.A.Length != 0 && n.B.Length != 0 ? n.A + " OR " + n.B : "...";
        }

        /// Points in tenths as the table shows them: 71 is "7.1".
        public static string PointsText(int tenths) => GStr.Format("%d.%d", tenths / 10, tenths % 10);

        /// A match of this player that is over: "WON 5 : 2", "LOST 2 : 5", or how it went without a match.
        public static string ResultText(CupResult r)
        {
            switch (r.Why)
            {
                case "late": return r.Won ? "WON: THE OTHER ONE DID NOT COME" : "LOST: TOO LATE";
                case "nobody": return "NOBODY CAME";
                case "out": return r.Won ? "WON: THE OTHER ONE WAS TAKEN OUT" : "LOST";
                default: return GStr.Format(r.Won ? "WON %d : %d" : "LOST %d : %d", r.Mine, r.His);
            }
        }

        // ------------------------------------------------------------------ what a call that did not work says

        /// Why a step of the player did not go ("" the page alone says it: it is asked for again).
        public static string ErrorText(string what, string err, GDict data, CupView v)
        {
            string msg = ServerApi.CleanText(data?.Get("msg"), 160);
            switch (err)
            {
                case "net": return "NO INTERNET. TRY AGAIN.";
                case "full": return "THE CUP AND ITS WAITING LIST ARE FULL.";
                case "code": return "NO TEAM OF THIS CUP HAS THIS CODE.";
                case "team": return "THIS TEAM HAS ITS FOUR ALREADY.";
                case "other": return "YOU ARE IN ANOTHER TEAM OF THIS CUP. LEAVE IT FIRST.";
                case "early": return v != null ? GStr.Format("CHECK IN FROM %s.", TimeText(v.Check)) : "THE CHECK-IN IS NOT OPEN YET.";
                case "state": return what == JOIN ? "SIGN-UP IS CLOSED." : what == CHECK_IN ? "THE CHECK-IN IS CLOSED." : what == LEAVE ? "THE CUP HAS BEGUN." : "THAT IS NOT POSSIBLE NOW.";
                case "coins": return v != null ? GStr.Format("YOU NEED %d COINS TO SIGN UP.", v.Card.Entry) : "YOU NEED MORE COINS TO SIGN UP.";
                case "slow": return "TOO MANY TRIES. WAIT A LITTLE.";
                case "banned": return "YOU ARE BANNED FROM MATCHES NOW.";
                case "kicked": return "YOU WERE TAKEN OUT OF THIS CUP.";
                case "off" when data?.Get("what") is string part && part == "paid": return "CUPS WITH AN ENTRY ARE CLOSED NOW.";
                case "none": case "off": return "THIS CUP IS NOT THERE ANY MORE.";
                case "match_off": return "THE MATCH SERVER IS OFF. TRY AGAIN SOON.";
                default: return msg.Length != 0 ? msg : "THAT DID NOT WORK. TRY AGAIN.";
            }
        }

        // ------------------------------------------------------------------ when to ask again

        /// How long until the page of this cup is asked for again. `nowMs`: the server's clock now.
        public static double AgainS(CupView v, bool looking, long nowMs)
        {
            CupCard c = v.Card;
            if (looking)
                return READY_S;
            if (c.Phase == RUN)
                return c.Me == IN ? RUN_S : NEAR_S;
            if (c.Phase == CHECK || c.Phase == SET || c.Phase == DONE)
                return NEAR_S;
            if (c.Phase != SIGN)
                return FAR_S * 4;
            // (the check-in opens in less than the usual wait: just after that)
            double left = (v.Check - nowMs) / 1000.0;
            return left > 0 && left < FAR_S ? left + 1.0 : FAR_S;
        }
    }
}
