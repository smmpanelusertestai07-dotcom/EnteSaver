// scripts/server_api.gd at the pin 19eeff1: PAID CUSTOM's rooms, part 1: the open challenges (fetch_open,
// fetch_code: the room list's marks), a challenge's page (fetch_challenge, details_page: VIEW DETAILS) and the CARDs
// (clean_card, card_rules, paid_rooms, pool, paid_card, card_by_tid, card_for, paid_tag, time_left; left_text is in
// ServerApi.Texts.cs, reachable in ServerApi.Account.cs). Not as in Godot: clean_card and details_page are instance
// methods (Game.clean_name is the instance's GameState); a card Godot stops on with a script error (String() of a
// name that is not a text, int() of a size, paid or invited it cannot take, == of a "pw" that is not a bool) is left
// out here, and the log says so once (Tools/ported_from/server.txt: "Godot bug, not ported").
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.Server
{
    public sealed partial class ServerApi
    {
        /// clean_card's text fields that must be there, not empty.
        static readonly string[] CardIds = { "tid", "host", "code" };
        bool cardOddSaid;                            // the log said once that an answer had a card it left out

        // ------------------------------------------------------------------ the open challenges

        /// GET /v1/t/open: the open public challenges (the room list marks their rows). force: REFRESH; otherwise a
        /// list younger than OPEN_FRESH_MS is not asked for again (counted from the ask: one out is not asked twice).
        public void FetchOpen(bool force = false)
        {
            if (!force && OpenMs >= 0 && clock.TicksMs - OpenMs < OPEN_FRESH_MS)
                return;
            OpenMs = clock.TicksMs;
            Request("GET", "/v1/t/open", null, r =>
            {
                if (!r.Ok)
                    return;
                OpenList = Cards(r.Data.Get("list"), null);
                OpenMs = clock.TicksMs;
                OpenChanged?.Invoke();
            });
        }

        /// GET /v1/t/open?code=<code>: the open challenges of one room ID, public or not (a room joined by its ID, or
        /// one the list has not marked: its fee is asked before the join). done(ok, list of CARDs); the cards also
        /// join OpenList (the room list marks their rows), in place of that ID's cards there.
        public void FetchCode(string code, Action<bool, List<object>> done)
        {
            code = code ?? "";
            Request("GET", "/v1/t/open?code=" + GStr.UriEncode(code), null, r =>
            {
                List<object> list = r.Ok ? Cards(r.Data.Get("list"), code) : new List<object>();
                if (r.Ok)
                {
                    var kept = new List<object>();
                    foreach (object c in OpenList)
                    {
                        if (c is GDict d && d.Get("code") is string other && other != code)
                            kept.Add(c);         // (OpenList holds CleanCard's cards: each has its code)
                    }
                    kept.AddRange(list);
                    OpenList = kept;                 // (a new list: a page that keeps the one it read sees the change)
                    OpenChanged?.Invoke();
                }
                done?.Invoke(r.Ok, list);
            });
        }

        /// The CARDs of an answer's "list" (CleanCard: the well-formed ones; with `code`, only that room ID's), a new
        /// list. A card Godot stops on is left out, said once in the log.
        List<object> Cards(object raw, string code)
        {
            var list = new List<object>();
            if (!(raw is List<object> items))
                return list;
            int odd = 0;
            foreach (object c in items)
            {
                GDict card = CleanCard(c, out bool bad);
                if (bad)
                    odd++;
                if (!card.IsEmpty() && (code == null || (string)card["code"] == code))
                    list.Add(card);
            }
            if (odd > 0 && !cardOddSaid)
            {
                cardOddSaid = true;
                log?.Print("[LoneWolf] server: /v1/t/open listed " + GV.Str((long)odd)
                    + " card(s) with a value of a type the game does not read: left out (CleanCard)");
            }
            return list;
        }

        // ------------------------------------------------------------------ VIEW DETAILS

        /// VIEW DETAILS (RoomDetails): GET /v1/t/<tid>, a paid room as the server has it now (an open challenge's page
        /// is any account's to read): done(true, DetailsPage(answer)); a challenge the server does not know (404
        /// "none") is done(true, {"state": "gone", ...}); no answer, or any other error: done(false, {}). (Godot's
        /// `done.is_valid()`: a sheet closed meanwhile is not called; here the sheet that asked checks it is still
        /// open, and a null done is no call.)
        public void FetchChallenge(string tid, Action<bool, GDict> done)
        {
            Request("GET", "/v1/t/" + GStr.UriEncode(tid ?? ""), null, r =>
            {
                if (done == null)
                    return;                          // (the sheet that asked is closed)
                if (r.Ok)
                    done(true, DetailsPage(r.Data));
                else if (r.Err == "none")
                    done(true, GonePage());
                else
                    done(false, new GDict());
            });
        }

        /// fetch_challenge's page of a challenge the server does not know (404 "none").
        static GDict GonePage() => new GDict
        {
            ["state"] = "gone", ["deadline"] = 0L, ["paid"] = -1L, ["names"] = new List<object>(), ["host_in"] = false, ["pot"] = -1L,
        };

        /// A challenge page (GET /v1/t/<tid>: {t, players, me}) as VIEW DETAILS shows it: `state` (one of PAGE_STATES;
        /// "" when it says none of them), `deadline` (the server's ms when an open room closes; 0 when not said),
        /// `paid` (the players holding a place: an entry in PLACE_STATES; -1 when the page lists no players) and their
        /// `names` in the order they came, the host's first when it is one of them (`host_in`), each cleaned as a
        /// player's name ("PLAYER" for one without), at most MAX_PLACES; `pot` the prize pool the server fixed at
        /// START (fee x the players who started: 0 before; -1 when the page does not say it, an older server's).
        public GDict DetailsPage(GDict data)
        {
            data = data ?? new GDict();
            GDict t = data.Get("t") as GDict ?? new GDict();
            string state = t.Get("state") as string ?? "";
            string host = t.Get("host") as string ?? "";
            object deadline = t.Get("deadline");
            object pot = t.Get("pot");
            var output = new GDict
            {
                ["state"] = Has(PAGE_STATES, state) ? state : "",
                ["deadline"] = IsNum(deadline) ? Math.Max(GV.Int(deadline), 0L) : 0L,
                ["paid"] = -1L, ["names"] = new List<object>(), ["host_in"] = false,
                ["pot"] = IsNum(pot) ? GMath.Clampi(GV.Int(pot), 0, POT_MAX) : -1L,
            };
            if (!(data.Get("players") is List<object> players))
                return output;
            var names = new List<object>();
            bool hostIn = false;
            foreach (object p in players)
            {
                if (!(p is GDict pd) || !(pd.Get("st") is string st) || !Has(PLACE_STATES, st))
                    continue;
                string who = pd.Get("name") is string n ? Names().CleanName(n) : "";
                if (who == "")
                    who = "PLAYER";
                if (host != "" && !hostIn && pd.Get("id") is string id && id == host)
                {
                    hostIn = true;
                    output["host_in"] = true;
                    names.Insert(0, who);
                }
                else
                {
                    names.Add(who);
                }
            }
            output["paid"] = (long)names.Count;
            output["names"] = names.Count > MAX_PLACES ? names.GetRange(0, (int)MAX_PLACES) : names;
            return output;
        }

        // ------------------------------------------------------------------ the CARDs

        /// An open challenge's time left before it closes (ms, server clock `nowMs`; -1 when not known).
        public static long TimeLeft(GDict card, long nowMs)
        {
            long made = Whole(card?.Get("created", 0L));     // (a time int() cannot take: not known)
            return made <= 0 ? -1 : Math.Max(unchecked(made + OPEN_MAX_MS - nowMs), 0L);
        }

        /// A challenge's rules for the PAID CUSTOM cards: the create page's encoded settings read back (RoomRules.parse)
        /// into the room's rule table, else {} (the card then shows its text as it came). (Rules that are not a text,
        /// which Godot's String() stops on: {}.)
        public static GDict CardRules(GDict card)
        {
            return card?.Get("rules", "") is string rules ? RoomRules.Parse(rules) : new GDict();
        }

        /// PAID CUSTOM's list: the open challenges of `list` (/v1/t/open's CARDs) of a team size (0: all), the ones
        /// with a free place first, the newest first among them. (A list item that is not a card is left out; a
        /// number int() cannot take counts as 0.)
        public static List<object> PaidRooms(List<object> list, long size = 0)
        {
            var output = new List<object>();
            foreach (object c in list ?? new List<object>())
            {
                if (c is GDict d && (size == 0 || Whole(d.Get("size", 1L)) == size))
                    output.Add(c);
            }
            GV.SortCustom(output, FreeFirstNewest);   // (Godot's own sort: past 16 cards an introsort, which orders equal cards its own way)
            return output;
        }

        /// paid_rooms' order: a card with a free place before a full one, then the newest first.
        static bool FreeFirstNewest(object x, object y)
        {
            var a = (GDict)x;
            var b = (GDict)y;
            bool af = Whole(a.Get("paid", 0L)) >= Whole(a.Get("total", 2L));
            bool bf = Whole(b.Get("paid", 0L)) >= Whole(b.Get("total", 2L));
            if (af != bf)
                return bf;
            return Whole(a.Get("created", 0L)) > Whole(b.Get("created", 0L));
        }

        /// A challenge's prize pool: the fee of every place (2 x size).
        public static long Pool(long fee, long size) => unchecked(fee * 2 * size);

        /// The open challenge of the room `code` hosted by `hostId` in `list` (/v1/t/open's): its CARD, or {} for a
        /// free room. hostId "": the one challenge with that code (a typed room ID; two with it: neither). (A code or
        /// host that is not a text, which Godot's String() stops on, is no match.)
        public static GDict PaidCard(List<object> list, string code, string hostId)
        {
            var found = new GDict();
            foreach (object c in list ?? new List<object>())
            {
                if (!(c is GDict d) || !(d.Get("code", "") is string cc) || cc != code)
                    continue;
                if (!string.IsNullOrEmpty(hostId))
                {
                    if (d.Get("host", "") is string host && host == hostId)
                        return d;
                }
                else if (!found.IsEmpty())
                {
                    return new GDict();
                }
                else
                {
                    found = d;
                }
            }
            return found;
        }

        /// The open challenge `tid` in `list` (/v1/t/open's CARDs): its CARD, or {} when it is not there. (A tid that
        /// is not a text, which Godot's String() stops on, is no match.)
        public static GDict CardByTid(List<object> list, string tid)
        {
            foreach (object c in list ?? new List<object>())
            {
                if (c is GDict d && !string.IsNullOrEmpty(tid) && d.Get("tid", "") is string id && id == tid)
                    return d;
            }
            return new GDict();
        }

        /// PaidCard in the list this phone has.
        public GDict CardFor(string code, string hostId) => PaidCard(OpenList, code, hostId);

        /// A CARD as the room list and the invites use it: well-formed, or {}.
        public GDict CleanCard(object c) => CleanCard(c, out _);

        /// CleanCard, and whether the card was left out for a value Godot stops on with a script error (String() of a
        /// host_name or name that is not a text, int() of a size, paid or invited that is null, a list or a
        /// dictionary, == of a "pw" that is neither a bool nor null). The server always sends texts, numbers and a
        /// bool there.
        internal GDict CleanCard(object c, out bool odd)
        {
            odd = false;
            if (!(c is GDict d))
                return new GDict();
            foreach (string k in CardIds)
            {
                if (!(d.Get(k) is string s) || s == "")
                    return new GDict();
            }
            long fee = CleanInt(d.Get("fee"), 1, FEE_MAX, -1);   // (any fee the server took: a room made before
            object sizeV = d.Get("size", 1L);                     // the owner changed the fees still shows)
            if (!IntOk(sizeV))
            {
                odd = true;
                return new GDict();
            }
            long size = GV.Int(sizeV);
            if (fee < 0 || !(size == 1 || size == 2 || size == 4))
                return new GDict();
            object hostName = d.Get("host_name", ""), name = d.Get("name", ""), paid = d.Get("paid", 0L), pw = d.Get("pw");
            object invited = d.Get("invited", 0L);
            if (!(hostName is string) || !(name is string) || !IntOk(paid) || !(pw == null || pw is bool) || !IntOk(invited))
            {
                odd = true;
                return new GDict();
            }
            object created = d.Get("created");
            return new GDict
            {
                ["tid"] = (string)d["tid"], ["host"] = (string)d["host"], ["host_name"] = Names().CleanName((string)hostName),
                ["name"] = RoomRules.CleanName((string)name), ["code"] = (string)d["code"], ["fee"] = fee, ["size"] = size,
                ["paid"] = GV.Int(paid), ["total"] = 2 * size, ["pw"] = pw is bool on && on, ["invited"] = GV.Int(invited),
                ["created"] = IsNum(created) ? GV.Int(created) : 0L,
                ["rules"] = d.Get("rules") is string rules ? GStr.Left(rules, (int)RULES_MAX) : "",
            };
        }

        /// What a room row draws of its challenge, as one text (the row is drawn again when it changes).
        public string PaidTag(string code, string hostId)
        {
            GDict c = CardFor(code, hostId);
            return c.IsEmpty() ? "" : GStr.Format("|P%d", Whole(c.Get("fee")));
        }

        // ------------------------------------------------------------------ helpers (not in Godot)

        /// Game.clean_name's GameState: the game's (ServerHost gives it); a client made without one cannot clean
        /// a player's name.
        GameState Names() => game ?? throw new InvalidOperationException("ServerApi has no GameState: Game.clean_name cleans the players' names");
    }
}
