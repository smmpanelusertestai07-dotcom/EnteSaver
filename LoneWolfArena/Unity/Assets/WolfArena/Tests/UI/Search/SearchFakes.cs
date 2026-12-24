// matchmake lane, tests only: Assets/WolfArena/Tests/UI/Search/SearchFakes.cs (EditMode, WolfArena.UI.Tests).
// What the search tests stand in for: wa-api's POST /v1/match/ticket (TicketDesk: every ask kept, answered when the test
// says, as the local match stack's wait, seat and error answers), the lobby (FakeLobby: its popups in a CoinsFrame on a
// plain element, START's LOADING and the loads asked), the game's state, and LW_FILL_S for the bot fill (FillSeconds:
// set for a test, put back after). Nothing here talks to a network.
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// wa-api's ticket desk for MatchSearch: the asks in order, each answered by the test.
    sealed class TicketDesk
    {
        public const string SEAT_URL = "wss://127.0.0.1:1/match";

        public readonly List<GDict> Asks = new List<GDict>();
        readonly List<Action<ServerReply>> open = new List<Action<ServerReply>>();
        int qs;

        /// A search whose asks come here (q1, q2, ... as its qs).
        public MatchSearch NewSearch() => new MatchSearch(Post, () => "q" + (++qs).ToString(CultureInfo.InvariantCulture));

        public void Post(GDict body, Action<ServerReply> done)
        {
            Asks.Add(body);
            if (!GV.Truthy(body.Get("leave", false)))
                open.Add(done);
        }

        /// The asks not answered yet.
        public int Open => open.Count;

        /// The {leave: true} asks.
        public int Leaves
        {
            get
            {
                int n = 0;
                foreach (GDict a in Asks)
                    if (GV.Truthy(a.Get("leave", false)))
                        n++;
                return n;
            }
        }

        /// The asks that searched (not leave).
        public int Searches => Asks.Count - Leaves;

        public GDict Last => Asks[Asks.Count - 1];

        /// The oldest open ask answered.
        public void Answer(ServerReply reply)
        {
            Action<ServerReply> done = open[0];
            open.RemoveAt(0);
            done(reply);
        }

        /// MATCHMAKING's wait: {wait, retry_ms, waiting: the players searching that mode}.
        public void Wait(long waiting, long retryMs = 500)
        {
            var d = new GDict();
            d["wait"] = true;
            d["retry_ms"] = retryMs;
            d["waiting"] = waiting;
            Answer(new ServerReply { Ok = true, Data = d });
        }

        /// A seat of `mode` (wa-api's {room, slot, team, mode, url, ticket}).
        public void Seat(int mode, string url = SEAT_URL)
        {
            var d = new GDict();
            d["room"] = "room_1";
            d["slot"] = 0L;
            d["team"] = 0L;
            d["mode"] = (long)mode;
            d["url"] = url;
            d["ticket"] = "payload.mac";
            Answer(new ServerReply { Ok = true, Data = d });
        }

        /// An error answer (`data`: e.g. a ban's {until, level}).
        public void Fail(string err, GDict data = null) =>
            Answer(new ServerReply { Ok = false, Err = err, Data = data ?? new GDict() });
    }

    /// The lobby as the search side sees it: its popups in a CoinsFrame on Root.
    sealed class FakeLobby : ISearchLobby
    {
        public readonly List<bool> Loads = new List<bool>();
        public readonly List<string> Friends = new List<string>();
        public readonly List<GDict> Joins = new List<GDict>();
        public readonly List<string> Toasts = new List<string>();
        public int Gates;
        /// Something of the lobby's own is open over it (a panel, a window, the TEAM box): not bare.
        public bool Covered;

        public FakeLobby()
        {
            Root = new VisualElement { name = "Lobby" };
            Dialogs = new CoinsFrame(Root);
        }

        public VisualElement Root { get; }
        public IPopupFrame Dialogs { get; }
        public bool StartDisabled { get; set; }

        /// load_match: START greyed (LOADING); an online match closes the windows first (close_layers).
        public void LoadMatch(bool online)
        {
            if (online)
                Dialogs.CloseModal();
            StartDisabled = true;
            Loads.Add(online);
        }

        public void UpdateStartGate() => Gates++;

        public void OpenFriends(string kind) => Friends.Add(kind);

        public bool Bare => Dialogs.Modal == null && !Covered;

        public bool Uncovered => Bare;

        /// The match card asked for its scene: the lobby is on its way out.
        public bool Leaving { get; set; }

        public void JoinInvite(GDict card) => Joins.Add(card);

        /// The toasts as "text | caption".
        public void Toast(string text, string caption) => Toasts.Add(text + " | " + caption);

        /// The label named `name` in the lobby (its popups too), or null.
        public Label Find(string name) => Root.Q<Label>(name);

        /// Every label's text in the lobby.
        public List<string> Texts()
        {
            var out_ = new List<string>();
            Root.Query<Label>().ForEach(l => out_.Add(l.text));
            return out_;
        }
    }

    /// LW_FILL_S for one test (fill_s in test runs), put back by Dispose.
    sealed class FillSeconds : IDisposable
    {
        public const string VARIABLE = "LW_FILL_S";
        readonly string before;

        public FillSeconds(string value)
        {
            before = Environment.GetEnvironmentVariable(VARIABLE);
            Environment.SetEnvironmentVariable(VARIABLE, value);
        }

        public void Dispose() => Environment.SetEnvironmentVariable(VARIABLE, before);
    }

    static class SearchGame
    {
        /// A new install's game state (nothing on disk), its profile's outfit `bundle`.
        public static GameState Make(string bundle = "wolf_red")
        {
            var game = new GameState(new FakeFiles(), new FakeClock(), null, new FakeLog());
            game.Profile["name"] = "TESTER";
            game.Profile["bundle"] = bundle;
            return game;
        }
    }
}
