// The cups' one door, new in Unity (no Godot source; design/CUPS.txt): the page CUPS opens from its row on the mode page
// (LobbyDialogs: ModeWay_cups), which is there only while the game's server says that the cups are on, and comes back by itself
// after a cup's match (Back). What the page needs from the game goes through ICupsLink: GameCupsLink is the game's, tests give
// their own.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>What the CUPS page needs from the game.</summary>
    public interface ICupsLink
    {
        /// <summary>This phone's account ("" none yet): its row in a table is the bright one.</summary>
        string MyId { get; }
        /// <summary>The server's clock now, unix ms.</summary>
        long NowMs { get; }
        /// <summary>ServerApi.CupsOn: the game's server has cups now.</summary>
        bool On { get; }
        /// <summary>The game shows its paid rooms (RoomsHooks.PaidShown): a cup with an entry is shown too. No: only the free ones,
        /// and those he is in.</summary>
        bool PaidShown { get; }
        /// <summary>ServerApi.FetchCups, FetchCup and CupStep.</summary>
        void List(Action<CupsAnswer> done);
        void One(string cid, Action<CupsAnswer> done);
        void Step(string cid, string what, int entry, string team, Action<CupsAnswer> done);
        /// <summary>His team's code goes to his friends, through the phone's share sheet; false: there is none, it is on the clipboard.</summary>
        bool Send(CupView v);
        /// <summary>LobbyOnline's StartCup ("" when the ticket goes, else why not), AtCup and StopCup.</summary>
        string Enter(string gid, string vs, double leftS);
        bool AtDoor(string gid);
        void LeaveDoor();
        /// <summary>Before a sign-up with an entry: the question for the age, once (`go` at once when it was answered).</summary>
        void BeforePaid(Lobby lobby, Action go, Action no);
    }

    /// <summary>The game's ICupsLink: Services' ServerApi and the lobby's own tickets (no ServerApi registered: as with no
    /// network).</summary>
    public sealed class GameCupsLink : ICupsLink
    {
        static ServerApi Api => Services.TryGet<ServerApi>(out var s) ? s : null;

        static readonly CupsAnswer NoNet = new CupsAnswer { Err = "net" };

        public string MyId
        {
            get
            {
                ICloudLink cloud = Api?.Cloud;
                if (cloud == null)
                    Services.TryGet(out cloud);
                return cloud?.MyId ?? "";
            }
        }

        public long NowMs => (Services.TryGet<IClock>(out var clock) ? clock.UnixMs : 0) + (Api?.ServerOffset ?? 0);

        public bool On => Api?.CupsOn() ?? false;

        public bool PaidShown => RoomsHooks.PaidShown(Api);

        public void List(Action<CupsAnswer> done)
        {
            if (Api != null)
                Api.FetchCups(done);
            else
                done?.Invoke(NoNet);
        }

        public void One(string cid, Action<CupsAnswer> done)
        {
            if (Api != null)
                Api.FetchCup(cid, done);
            else
                done?.Invoke(NoNet);
        }

        public bool Send(CupView v)
        {
            string text = CupsRules.InviteText(v, Api?.UpdateUrl() ?? "");
            Func<string, bool> sheet = RoomsEnv.PhoneShare();
            if (sheet != null && sheet(text))
                return true;
            GUIUtility.systemCopyBuffer = text;
            return false;
        }

        public void Step(string cid, string what, int entry, string team, Action<CupsAnswer> done)
        {
            ServerApi api = Api;
            if (api == null)
            {
                done?.Invoke(NoNet);
                return;
            }
            api.CupStep(cid, what, entry, team, a =>
            {
                if (a.Ok && entry > 0)
                    api.FetchMe();                  // (coins went or came back: the wallet as the server has it)
                done?.Invoke(a);
            });
        }

        public string Enter(string gid, string vs, double leftS) =>
            RoomTickets.Online != null ? RoomTickets.Online.StartCup(gid, vs, leftS) : RoomTickets.NOT_READY;

        public bool AtDoor(string gid) => RoomTickets.Online != null && RoomTickets.Online.AtCup(gid);

        public void LeaveDoor() => RoomTickets.Online?.StopCup();

        public void BeforePaid(Lobby lobby, Action go, Action no) => CoinsAdult.Before(lobby.Dialogs, "paid", go, no);
    }

    /// <summary>The page's link, and the cup it comes back to after a match.</summary>
    public static class CupsHooks
    {
        /// <summary>Null: the game's own (GameCupsLink).</summary>
        public static ICupsLink Link;

        /// <summary>The cup whose match this phone went into ("" none): the lobby opens its page after it.</summary>
        public static string Played = "";
        /// <summary>Played of a cup's match that was found again after the app was closed: the page opens at the cup he is in.</summary>
        public const string FOUND = "found";

        static readonly ICupsLink game = new GameCupsLink();

        public static ICupsLink LinkNow() => Link ?? game;

        /// <summary>The row on the mode page is there now.</summary>
        public static bool Shown() => LinkNow().On;

        /// <summary>LobbyHooks.BackInLobby: the bar that calls him to his cup (CupBar) comes into each lobby, and after a cup's match
        /// the cup's page again, once the new lobby is on the screen.</summary>
        public static void Back(Lobby lobby)
        {
            string cid = Played;
            Played = "";
            string page = cid == FOUND ? "" : cid;
            if (lobby == null)
                return;
            lobby.schedule.Execute(() => CupBar.Attach(lobby));
            if (cid.Length == 0 || !Shown())
                return;
            lobby.schedule.Execute(() => Reopen(lobby, page));
        }

        /// <summary>DELETE MY DATA: out of every cup that has not begun, while the key that signs it is still here (an entry comes back
        /// with it). Calls `done` once the server has answered; at once when there is no cup to leave.</summary>
        public static void LeaveAll(Action done)
        {
            ICupsLink link = LinkNow();
            if (!link.On)
            {
                done();
                return;
            }
            link.List(said =>
            {
                List<CupCard> mine = said.Ok ? said.List.FindAll(CupsRules.CanLeave) : new List<CupCard>();
                int left = mine.Count;
                if (left == 0)
                    done();
                for (int i = 0; i < mine.Count; i++)
                    link.Step(mine[i].Cid, CupsRules.LEAVE, 0, "", _ =>
                    {
                        if (--left == 0)
                            done();
                    });
            });
        }

        const long NOTICE_MS = 100;

        /// <summary>The cup's page over the lobby: at once, or as soon as the window that is open there (the notice of his match) is
        /// closed.</summary>
        public static void Reopen(Lobby lobby, string cid)
        {
            if (lobby.panel == null || lobby.Dialogs == null)
                return;
            VisualElement notice = lobby.Dialogs.Modal;
            bool done = AfterNotice(lobby, cid, notice);
            if (!done)
                lobby.schedule.Execute(() => done = done || AfterNotice(lobby, cid, notice)).Every(NOTICE_MS).Until(() => done);
        }

        /// <summary>One look: false while the `notice` is still open. The page opens when no window is there; when another one came in
        /// the notice's place he went on by himself, and nothing opens any more.</summary>
        public static bool AfterNotice(Lobby lobby, string cid, VisualElement notice)
        {
            VisualElement now = lobby.Dialogs.Modal;
            if (now == null && lobby.panel != null)
                CupsPage.Open(lobby, cid);
            return now == null || now != notice || lobby.panel == null;
        }

        static string asked = "";

        // what is asked before a match of his own choice (CupsCall.Soon; "" nothing), and about what: once a cup before its start and
        // once while it runs
        static string Ask(out string key)
        {
            CupCard c = Shown() ? CupBar.Soon(LinkNow().NowMs) : null;
            key = c == null ? "" : c.Cid + c.Phase;
            return c == null || key == asked ? "" : CupsCall.SoonText(c);
        }

        /// <summary>PLAY and TRAINING in a lobby: true when his cup is asked about first; `press` is the same button again, on his
        /// yes.</summary>
        public static bool AsksFirst(Lobby lobby, Action press)
        {
            string ask = Ask(out string key);
            if (ask.Length == 0)
                return false;
            lobby.Dialogs.Confirm("YOUR CUP", ask, "PLAY", () =>
            {
                asked = key;
                press();
            });
            return true;
        }

        /// <summary>PLAY AGAIN and REMATCH on the results: the first tap says it ("" nothing to say), the next one plays.</summary>
        public static string FirstTap()
        {
            string ask = Ask(out string key);
            if (ask.Length == 0)
                return "";
            asked = key;
            return ask + " TAP AGAIN.";
        }

        public static void ResetForTests()
        {
            Link = null;
            Played = "";
            asked = "";
            LobbyOnline.CupEnded = null;
            CupBar.ResetForTests();
        }
    }
}
