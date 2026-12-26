// CUPS, new in Unity (no Godot source; design/CUPS.txt): what the game's server says about the cups (server/src/cups.js: the
// list of GET /v1/cups, one cup's page of GET /v1/cup/<cid>), read into plain classes. Every value is checked: a broken answer
// is no answer, a broken row is left out. Players' names go through the game's own word list (`clean`).
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Server
{
    /// One cup as its card shows it.
    public class CupCard
    {
        /// The cup's id: 16 lower-case hex digits.
        public string Cid = "";
        public string Name = "";
        /// CupsRules.LEAGUE or KNOCKOUT.
        public string Kind = "";
        /// Where it stands: CupsRules.SIGN, CHECK, SET, RUN, DONE, PAID or OFF.
        public string Phase = "";
        /// Why it was called off (OFF): "few", "nobody", "broken", "admin".
        public string Why = "";
        /// This player in it: "" never, "in", "wait" (the waiting list), "left", "out".
        public string Me = "";
        /// The start and, of a league, its end (unix ms).
        public long Start, Ends;
        /// The entry in coins: 0 a free cup.
        public int Entry;
        /// How many play on one side: 1, or 4 in a cup of teams. Least, Most, Players and Waiting count teams there.
        public int Side = 1;
        public int Least, Most, Players, Waiting;
        /// What the winner gets besides coins ("": for honour).
        public string Award = "";
        /// Its rules in numbers, the server's own: the check-in opens and closes so many minutes before the start, who comes so
        /// many minutes late to his match has lost it, and so many matches of a league count.
        public int CheckMin = 15, CloseMin = 5, LateMin = 3, GamesMax = 4;
        /// What the list says of this player: he has checked in, his place (0: not known yet), his called match (null: none).
        public bool Checked;
        public int Place;
        public CupNext Next;
        /// A knock-out that runs: a match of his can still come.
        public bool Still = true;

        public bool League => string.Equals(Kind, CupsRules.LEAGUE, StringComparison.Ordinal);
        public bool Free => Entry <= 0;
        public bool Teams => Side > 1;
        /// It is over (its table or tree stays for two days).
        public bool Over => Phase == CupsRules.PAID || Phase == CupsRules.OFF;
        /// Its matches began.
        public bool Began => Phase == CupsRules.RUN || Phase == CupsRules.DONE || Phase == CupsRules.PAID;
        /// This player has a place, or one on the waiting list.
        public bool Mine => Me == CupsRules.IN || Me == CupsRules.WAIT;
        public int Left => Math.Max(0, Most - Players);
        /// The check-in opens and closes (unix ms).
        public long CheckAt => Start - CheckMin * 60000L;
        public long CloseAt => Start - CloseMin * 60000L;
    }

    /// A player of a cup: a row of the list, the table or the places. In a cup of teams a team, by its first player's name.
    public sealed class CupPlayer
    {
        public string Id = "", Name = "", St = "";
        /// Before the start, how many a team has.
        public int Heads;
        /// 0: no place yet.
        public int Place, Games, Wins, Rounds, Outs, Prize;
        /// In tenths: 30 a win, 1 a round won.
        public int Points;
    }

    /// One of the four of this player's team.
    public sealed class CupMate
    {
        public string Name = "";
        public bool Checked, Me;
    }

    /// One of this player's matches that is over.
    public sealed class CupResult
    {
        public string Vs = "", Why = "";
        public bool Won;
        public int Mine, His;
    }

    /// This player's match now.
    public sealed class CupNext
    {
        /// The match's id: what the ticket asks for.
        public string Gid = "", Vs = "";
        /// When it was called, and until when both must be there (unix ms).
        public long At, Late;
        /// It has begun: the seat can be had again.
        public bool Playing;
        /// It has begun without him: he came too late, his team plays with those who were there.
        public bool Without;
    }

    /// One match of the tree.
    public sealed class CupNode
    {
        public string A = "", B = "";
        /// Who won: 0 A, 1 B, -1 nobody (yet).
        public int Win = -1;
        public bool Over;
        public int RoundsA, RoundsB;
        /// This player's side of it: 0 A, 1 B, -1 it is not his (two players can have one name).
        public int Me = -1;
    }

    /// What a cup with an entry pays for a number of players.
    public sealed class CupPay
    {
        public int Players, In, House;
        /// Place 1 first.
        public readonly List<int> Places = new List<int>();
    }

    /// One cup's page.
    public sealed class CupView
    {
        public CupCard Card = new CupCard();
        /// The check-in opens and closes (unix ms).
        public long Check, Close;
        /// Why this player is out or left ("self", "late", "full", "team", "ban", "admin").
        public string MeWhy = "";
        public bool Checked, Held;
        /// A knock-out: a match of his is still to come.
        public bool Still;
        public int Place, Prize;
        public readonly List<CupPlayer> Players = new List<CupPlayer>();
        public readonly List<CupResult> Results = new List<CupResult>();
        /// A cup of teams: his team's code (six digits, only its own four are told it), and its players, the first one first.
        public string Code = "";
        public readonly List<CupMate> Mates = new List<CupMate>();
        /// null: no match now.
        public CupNext Next;
        /// A league: the matches this player still has.
        public int GamesLeft;
        /// null: a free cup.
        public CupPay PayNow, PayFull;
        /// A knock-out that began: its rounds, the first one first; the match for place 3 (null: none).
        public readonly List<List<CupNode>> Rounds = new List<List<CupNode>>();
        public CupNode Third;
    }

    /// Reading the answers.
    public static class CupsData
    {
        const long TIME_MAX = 4102444800000;            // (2100)
        const int COINS_MAX = 1000000, NAME_MAX = 32;

        /// Whether `s` is a cup's or a match's id: 16 lower-case hex digits (server/src/cups.js CUP_PATH).
        public static bool IsId(string s) => NotesRules.IsRoomId(s);

        /// GET /v1/cups' list, in the server's order (the coming ones first, then those that are over).
        public static List<CupCard> ListOf(GDict data, Func<string, string> clean = null)
        {
            var output = new List<CupCard>();
            if (data != null && data.Get("list") is List<object> list)
                foreach (object o in list)
                    if (o is GDict d && Card(d, new CupCard()) is CupCard c)
                    {
                        c.Me = Word(d.Get("me"));
                        c.Checked = d.Get("checked") is bool y && y;
                        c.Place = Int(d.Get("place"));
                        c.Next = Next(d.Get("next"), Called(c, clean));
                        c.Still = !(d.Get("still") is bool st) || st;
                        output.Add(c);
                    }
            return output;
        }

        /// One cup's page, or null when the answer is not one.
        public static CupView ViewOf(GDict data, Func<string, string> clean)
        {
            if (!(data?.Get("cup") is GDict cup))
                return null;
            var v = new CupView();
            if (Card(cup, v.Card) == null)
                return null;
            v.Check = Time(cup.Get("check"));
            v.Close = Time(cup.Get("close"));
            Func<string, string> one = clean;
            clean = Called(v.Card, clean);
            if (data.Get("me") is GDict me)
            {
                v.Card.Me = Word(me.Get("st"));
                v.MeWhy = Word(me.Get("why"));
                v.Checked = me.Get("checked") is bool y && y;
                v.Held = me.Get("held") is bool h && h;
                v.Still = me.Get("still") is bool s && s;
                v.Place = Int(me.Get("place"));
                v.Prize = Int(me.Get("prize"));
                if (v.Card.Teams && me.Get("team") is GDict team && team.Get("code") is string code && IsCode(code))
                {
                    v.Code = code;
                    if (team.Get("players") is List<object> mates)
                        foreach (object o in mates)
                            if (o is GDict p && v.Mates.Count < v.Card.Side)
                                v.Mates.Add(new CupMate { Name = NameOf(p.Get("name"), one), Checked = p.Get("checked") is bool c && c, Me = p.Get("me") is bool m && m });
                }
            }
            if (data.Get("players") is List<object> players)
                foreach (object o in players)
                    if (o is GDict p && p.Get("id") is string id && id.Length != 0)
                        v.Players.Add(new CupPlayer
                        {
                            Id = id, Name = NameOf(p.Get("name"), clean), St = Word(p.Get("st")), Place = Int(p.Get("place")), Games = Int(p.Get("games")),
                            Wins = Int(p.Get("wins")), Rounds = Int(p.Get("rounds")), Outs = Int(p.Get("outs")), Points = Int(p.Get("pts")), Prize = Int(p.Get("prize")),
                            Heads = Int(p.Get("n")),
                        });
            if (data.Get("games") is List<object> games)
                foreach (object o in games)
                    if (o is GDict g)
                        v.Results.Add(new CupResult
                        {
                            Vs = NameOf(g.Get("vs"), clean), Won = g.Get("won") is bool w && w, Mine = Int(g.Get("mine")), His = Int(g.Get("his")), Why = Word(g.Get("why")),
                        });
            v.Next = Next(data.Get("next"), clean);
            v.GamesLeft = Int(data.Get("left"));
            if (data.Get("pay") is GDict pay)
            {
                v.PayNow = Pay(pay.Get("now"));
                v.PayFull = Pay(pay.Get("full"));
            }
            if (data.Get("tree") is GDict tree)
            {
                if (tree.Get("rounds") is List<object> rounds)
                    foreach (object o in rounds)
                    {
                        var row = new List<CupNode>();
                        if (o is List<object> nodes)
                            foreach (object x in nodes)
                                if (x is GDict node)
                                    row.Add(Node(node, clean));
                        v.Rounds.Add(row);
                    }
                if (tree.Get("third") is GDict third)
                    v.Third = Node(third, clean);
            }
            return v;
        }

        /// Whether `s` is a team's code: six digits.
        public static bool IsCode(string s)
        {
            if (s == null || s.Length != CupsRules.CODE_LEN)
                return false;
            foreach (char ch in s)
                if (ch < '0' || ch > '9')
                    return false;
            return true;
        }

        // the names of who plays in the cup `c`: a player's own, or "TEAM RAVI", the team of its first player
        static Func<string, string> Called(CupCard c, Func<string, string> clean) =>
            !c.Teams ? clean : name => "TEAM " + (clean == null ? name : clean(name));

        // a card's own values into `c`; null when it has no id, name or time, or a kind, a phase or a size this game does not know
        static CupCard Card(GDict d, CupCard c)
        {
            string cid = d.Get("cid") as string;
            c.Name = ServerApi.CleanText(d.Get("name"), NAME_MAX);
            c.Kind = Word(d.Get("kind"));
            c.Phase = Word(d.Get("phase"));
            c.Why = Word(d.Get("why"));
            c.Start = Time(d.Get("start"));
            c.Ends = Time(d.Get("ends"));
            c.Entry = Int(d.Get("entry"));
            c.Least = Int(d.Get("least"));
            c.Most = Int(d.Get("most"));
            c.Players = Int(d.Get("n"));
            c.Waiting = Int(d.Get("waiting"));
            c.Award = Word(d.Get("award"));
            c.Side = d.Has("team") ? (int)ServerApi.CleanInt(d.Get("team"), 1, 99, 0) : 1;
            if (d.Get("rules") is GDict r)
            {
                c.CheckMin = Minutes(r.Get("check"), c.CheckMin);
                c.CloseMin = Minutes(r.Get("close"), c.CloseMin);
                c.LateMin = Minutes(r.Get("late"), c.LateMin);
                c.GamesMax = Minutes(r.Get("games"), c.GamesMax);
            }
            if ((c.Side != 1 && c.Side != 4) || !IsId(cid) || c.Name.Length == 0 || c.Start == 0 || c.Most == 0 || (c.Kind != CupsRules.LEAGUE && c.Kind != CupsRules.KNOCKOUT) || !CupsRules.IsPhase(c.Phase))
                return null;
            c.Cid = cid;
            return c;
        }

        static CupNext Next(object o, Func<string, string> clean) => o is GDict n && IsId(n.Get("gid") as string)
            ? new CupNext { Gid = (string)n["gid"], Vs = NameOf(n.Get("vs"), clean), At = Time(n.Get("at")), Late = Time(n.Get("late")), Playing = n.Get("play") is bool p && p, Without = n.Get("without") is bool w && w }
            : null;

        static CupNode Node(GDict d, Func<string, string> clean) => new CupNode
        {
            A = NameOf(d.Get("a"), clean), B = NameOf(d.Get("b"), clean), Win = (int)ServerApi.CleanInt(d.Get("win"), -1, 1, -1), Over = d.Get("over") is bool o && o,
            RoundsA = Int(d.Get("ra")), RoundsB = Int(d.Get("rb")), Me = (int)ServerApi.CleanInt(d.Get("me"), -1, 1, -1),
        };

        static CupPay Pay(object o)
        {
            if (!(o is GDict d) || !(d.Get("places") is List<object> places))
                return null;
            var p = new CupPay { Players = Int(d.Get("players")), In = Int(d.Get("in")), House = Int(d.Get("house")) };
            foreach (object x in places)
                p.Places.Add(Int(x));
            return p;
        }

        static int Minutes(object v, int was) => (int)ServerApi.CleanInt(v, 1, 600, was);

        static int Int(object v) => (int)ServerApi.CleanInt(v, 0, COINS_MAX, 0);

        static long Time(object v) => ServerApi.CleanInt(v, 1, TIME_MAX, 0);

        static string Word(object v) => v is string s && s.Length <= 16 ? s : "";

        static string NameOf(object v, Func<string, string> clean)
        {
            string s = ServerApi.CleanText(v, NAME_MAX);
            return s.Length == 0 || clean == null ? s : clean(s);
        }
    }
}
