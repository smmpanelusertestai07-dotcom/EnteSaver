// tests only: Assets/WolfArena/Tests/UI/CupsScreen.cs (EditMode, WolfArena.UI.Tests).
// The CUPS page over a lobby on a live panel, with a stand-in for the game's side of it (FakeCupsLink). What the server says is
// the file its own test writes (Goldens/Server/cups_said.json, server/test/cups_said.test.mjs): each answer stands under the
// name of its moment. Nothing is sent anywhere.
using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>The page's link as a test sets it: each question is written down and answered at once with what is set, or kept
    /// (Hold) until the test answers it.</summary>
    sealed class FakeCupsLink : ICupsLink
    {
        /// <summary>Sunday 27 December 2026, 8:00 PM in India: when the file's cups start.</summary>
        public const long START = 1798381800000, MIN = 60000;
        /// <summary>The file's cup without an entry, and the two with one.</summary>
        public const string FREE = "ccccccccccccccc1", PAID = "ccccccccccccccc2", LATE = "ccccccccccccccc3", TEAMS = "cccccccccccccc28";

        static GDict file;

        public string MyId { get; set; } = "player1";
        public long NowMs { get; set; } = START - 60 * MIN;
        public bool On { get; set; } = true;
        public bool PaidShown { get; set; } = true;
        public bool Hold;

        public CupsAnswer ListSaid = Cups("list");
        /// <summary>What a cup's page and each step answer ("" as key: the page).</summary>
        public readonly Dictionary<string, CupsAnswer> Said = new Dictionary<string, CupsAnswer>(StringComparer.Ordinal);
        /// <summary>All that was asked: "list", "one", "join 20", "join 20 100001" (with a friend's code), "send 100001", "door VS 190",
        /// "leave the door".</summary>
        public readonly List<string> Asked = new List<string>();
        public Action<CupsAnswer> ListDone, OneDone, StepDone;
        /// <summary>Set: it keeps the answer to every step for the test.</summary>
        public Action<Action<CupsAnswer>> Stepped;
        public string EnterSaid = "", Door = "";
        /// <summary>This phone has a share sheet.</summary>
        public bool Sheet = true;

        public static CupsAnswer Cups(string moment) => new CupsAnswer { Ok = true, Data = Of(moment), List = CupsData.ListOf(Of(moment)) };

        public static CupsAnswer Cup(string moment) => With(Of(moment));

        public static CupsAnswer With(GDict data) => new CupsAnswer { Ok = true, Data = data, View = CupsData.ViewOf(data, null) };

        public static CupsAnswer No(string err, bool off = false) => new CupsAnswer { Err = err, Off = off };

        /// <summary>The answer of that moment, a copy.</summary>
        public static GDict Of(string moment)
        {
            file = file ?? (GDict)GodotJson.ParseString(File.ReadAllText(Path()));
            return ((GDict)file[moment]).Duplicate(true);
        }

        // Goldens/Server/cups_said.json, found by walking up from the working directory (as Golden.cs does)
        static string Path()
        {
            string dir = Directory.GetCurrentDirectory();
            while (dir != null && !Directory.Exists(System.IO.Path.Combine(dir, "Goldens")))
                dir = System.IO.Path.GetDirectoryName(dir);
            Assert.That(dir, Is.Not.Null, "no Goldens folder above " + Directory.GetCurrentDirectory());
            return System.IO.Path.Combine(dir, "Goldens", "Server", "cups_said.json");
        }

        /// <summary>A cup with an entry before he signed up.</summary>
        public static CupsAnswer PaidOpen()
        {
            GDict d = Of("paid_in");
            d["me"] = null;
            return With(d);
        }

        public void List(Action<CupsAnswer> done)
        {
            Asked.Add("list");
            if (Hold)
                ListDone = done;
            else
                done(ListSaid);
        }

        public void One(string cid, Action<CupsAnswer> done)
        {
            Asked.Add("one");
            if (Hold)
                OneDone = done;
            else
                done(Said.TryGetValue("", out CupsAnswer a) ? a : Cup(cid == FREE ? "free_in" : "paid_in"));
        }

        public bool Send(CupView v)
        {
            Asked.Add("send " + v.Code);
            return Sheet;
        }

        public void Step(string cid, string what, int entry, string team, Action<CupsAnswer> done)
        {
            Asked.Add(what + (what == CupsRules.JOIN ? GStr.Format(" %d", (long)entry) : "") + (team.Length != 0 ? " " + team : ""));
            if (Stepped != null)
                Stepped(done);
            else if (Hold)
                StepDone = done;
            else if (what != CupsRules.STOP)          // (nobody waits for that answer)
                done(Said[what]);
        }

        public string Enter(string gid, string vs, double leftS)
        {
            Asked.Add(GStr.Format("door %s %d", vs, (long)leftS));
            if (EnterSaid.Length == 0)
                Door = gid;
            return EnterSaid;
        }

        public bool AtDoor(string gid) => Door.Length != 0 && Door == gid;

        public void LeaveDoor()
        {
            Asked.Add("leave the door");
            Door = "";
        }

        public void BeforePaid(Lobby lobby, Action go, Action no) => go();
    }

    sealed class CupsScreen : IDisposable
    {
        public readonly SmalluiServices Phone = new SmalluiServices();
        public readonly FakeCupsLink Link = new FakeCupsLink();
        public readonly GodotWindow Window;
        public readonly Lobby Lobby;
        bool over;

        public CupsScreen(int w = 1280, int h = 720)
        {
            LobbyHooks.ResetForTests();
            CupsHooks.ResetForTests();
            CupsHooks.Link = Link;
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            Window = new GodotWindow(Phone.Fonts, w, h);
            Lobby = new Lobby();
            Lobby.Ready(new Vector2(w, h));
            Window.Show(Lobby);
        }

        public void Dispose()
        {
            if (over)
                return;
            over = true;
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            CupsHooks.ResetForTests();
            LobbyHooks.ResetForTests();
            Window.Dispose();
            Phone.Dispose();
        }

        /// <summary>The page at `cid`, whose page the server answers with that moment of the file.</summary>
        public CupsPage Open(string moment = "", string cid = "")
        {
            if (moment.Length != 0)
            {
                Link.Said[""] = FakeCupsLink.Cup(moment);
                cid = moment.StartsWith("free_", StringComparison.Ordinal) ? FakeCupsLink.FREE : moment == "few_off" ? FakeCupsLink.LATE : FakeCupsLink.PAID;
            }
            CupsPage p = CupsPage.Open(Lobby, cid);
            Settle();
            return p;
        }

        public CupsPage Page => CupsPage.Of(Lobby);

        /// <summary>The clock goes on by `s` seconds and the page looks at it.</summary>
        public void After(double s)
        {
            Link.NowMs += (long)(s * 1000.0);
            Page?.Follow();
            Settle();
        }

        public void Settle() => EveryPage.Settle(Lobby);

        public VisualElement Modal => Lobby.Dialogs.Modal;

        public VisualElement Find(string name) => Modal?.Q(name);

        public bool Shown(string name)
        {
            VisualElement e = Find(name);
            for (; e != null && e != Modal; e = e.hierarchy.parent)
            {
                if (!UiLayout.IsVisible(e))
                    return false;
            }
            return e != null;
        }

        public string Text(string name) => Modal?.Q<Label>(name)?.text;

        /// <summary>The word that stands on a button: a big one shows its own label, never the button's text.</summary>
        public string Caption(string name)
        {
            UiButton b = Modal?.Q<UiButton>(name);
            return b == null ? null : b.HeroStyle != null ? ((Label)UiKit.Child(b, "Caption")).text : b.text;
        }

        public List<string> Texts(string name)
        {
            var seen = new List<string>();
            Modal.Query<Label>(name).ForEach(l => seen.Add(l.text));
            return seen;
        }

        /// <summary>Every word on the page.</summary>
        public List<string> Words()
        {
            var seen = new List<string>();
            Modal.Query<TextElement>().ForEach(l => seen.Add(l.text));
            return seen;
        }

        public void Tap(string name)
        {
            VisualElement e = Find(name);
            Assert.That(e, Is.Not.Null, name + " is on the page");
            Settle();
            Press.TapOn(e, true);
            Settle();
        }
    }
}
