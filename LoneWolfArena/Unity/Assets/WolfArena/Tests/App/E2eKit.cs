// sp-e2e lane, tests only: Assets/WolfArena/Tests/App/E2eKit.cs (PlayMode, WolfArena.App.Tests).
// What this lane's end-to-end tests on THE LOCAL MATCH STACK share (Goldens/Match/local_match.mjs: the real wa-api and the
// real match host on this machine, started beside the run on the port of the run's own LW_SERVER_URL: LocalMatchStack,
// TeamArenaNetSceneTests.cs; this lane's is 47896):
//   node Goldens/Match/local_match.mjs 47896 0
//   LW_SERVER_URL=http://127.0.0.1:47896 uwrun test <worktree> playmode <test class>
// - E2e: the stack's checks (nothing listening: the test is ignored), the frames' clock, the stack's own calls through the
//   game's UnityHttp (/local/seats, /local/room, /local/report: local_match.mjs's head);
// - E2eKey: a phone's key made for the run (cloud.gd's identity: an RSA-2048 key, the id the first 32 hex of the SHA-256
//   of its public PEM), signing as Cloud.sign_text does: the account ServerApi's own hello makes on the stack;
// - E2ePhone: ANOTHER PHONE beside the app, the game's own engine-free half: its key and account, its ServerApi (signed,
//   on its own UnityHttp and folder), its searches (MatchSearch: QUICK MATCH, a DUO / SQUAD with or without its group's
//   accounts, a custom room's code) and the game's MatchClient on the seat wa-api gave it, READY once seated;
// - E2eFlow: the app's scene flow (SceneFlow), each way out written down, loading only while Loads.
// Nothing here talks to anything but 127.0.0.1.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Net;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    /// sp-e2e: the local match stack's checks and calls (see the file's head).
    internal static class E2e
    {
        /// The longest wait of one step (a search, a scene, the room's answer).
        public const float WaitS = 30f;

        /// The stack's wa-api (LocalMatchStack: this run's LW_SERVER_URL's port, else the default).
        public static string Api => LocalMatchStack.Api;

        public static bool Listening(int port)
        {
            try
            {
                using (var tcp = new TcpClient())
                    return tcp.ConnectAsync("127.0.0.1", port).Wait(500) && tcp.Connected;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// The test is ignored when nothing listens on the stack's port (the stack runs beside the run, never inside it).
        public static void TheStack()
        {
            if (!Listening(LocalMatchStack.Port))
                Assert.Ignore("nothing listens on 127.0.0.1:" + LocalMatchStack.Port.ToString(CultureInfo.InvariantCulture)
                    + ": start the local match stack beside the run (node Goldens/Match/local_match.mjs "
                    + LocalMatchStack.Port.ToString(CultureInfo.InvariantCulture) + " 0) and give the run LW_SERVER_URL="
                    + LocalMatchStack.Api);
        }

        /// The frames' clock, ms (MatchClient.Frame's).
        public static double NowMs() => Time.realtimeSinceStartupAsDouble * 1000.0;

        /// A call to the stack, and its answer once it came (the UnityHttp it went through is pumped with the frames).
        public sealed class Call
        {
            public bool Done;
            public HttpResp Resp;
            public string Text => Resp != null && Resp.Body != null ? Encoding.UTF8.GetString(Resp.Body) : "";
        }

        public static Call Ask(UnityHttp http, string method, string path, string json = "")
        {
            var call = new Call();
            var req = new HttpReq { Method = method, Url = Api + path, Body = json, TimeoutS = WaitS };
            if (method == "POST")
                req.Headers = new[] { "Content-Type: application/json" };
            http.Send(req, resp =>
            {
                call.Resp = resp;
                call.Done = true;
            });
            return call;
        }

        public static GDict Parse(Call call, string what)
        {
            Assert.That(call.Done, Is.True, what);
            Assert.That(call.Resp.Result, Is.EqualTo(UnityHttp.RESULT_SUCCESS), what + ": no answer");
            var data = GodotJson.ParseString(call.Text) as GDict;
            Assert.That(data, Is.Not.Null, what + ": " + call.Text);
            return data;
        }

        /// GET /local/report's row of `room` (null: the host has not reported it yet).
        public static GDict ReportOf(GDict report, string room)
        {
            if (report == null || !(report.Get("results") is List<object> rows))
                return null;
            foreach (object o in rows)
                if (o is GDict r && string.Equals(GV.Str(r.Get("room", "")), room, StringComparison.Ordinal))
                    return r;
            return null;
        }
    }

    /// sp-e2e: a phone's key made for the run (cloud.gd's identity), signing as Cloud.sign_text does.
    internal sealed class E2eKey : ICloudLink
    {
        readonly CryptoKey key;
        readonly string pem;

        public E2eKey()
        {
            key = GCrypto.GenerateRsa(2048);
            pem = key.SaveToString(true);
            MyId = GStr.Left(GStr.Sha256Text(pem), 32);
        }

        public string MyId { get; }
        public bool HasIdentity() => true;
        public bool InMatchNow() => false;
        public void ProgressBack() { }
        public string PublicKeyPem() => pem;
        public string SignText(string text) => GStr.Base64(GCrypto.Sign(HashType.Sha256, GStr.Sha256Buffer(text), key));
        public string RoomTid => "";
        public string JoinState => "";
        public string JoiningCode() => "";
        public string RoomStartedCode() => "";
        public bool InSession() => false;
        public bool SessionMulti => false;
        public GDict Group => null;
    }

    /// <summary>
    /// sp-e2e: another phone beside the app, the game's engine-free half (the file's head): its key, its ServerApi on its
    /// own UnityHttp and folder (its account made by the hello wa-api asks for), its search (MatchSearch) and, once seated,
    /// the game's MatchClient on the seat wa-api gave it (READY at once unless ReadyWhenSeated is off). Frame runs its
    /// frame: the ServerApi's and UnityHttp's work, the search's next ask, the match client's.
    /// </summary>
    internal sealed class E2ePhone
    {
        readonly INetFactory net;

        /// READY as soon as the seat's socket is made (off: Ready by hand).
        public bool ReadyWhenSeated = true;

        public E2ePhone(string folder, INetFactory net)
        {
            this.net = net;
            var log = new Log();
            Key = new E2eKey();
            Http = new UnityHttp();
            Api = new ServerApi(Http, new Clock(), new FileStore(folder, log), null, log) { Cloud = Key };
            Search = new MatchSearch(Api);
        }

        public E2eKey Key { get; }
        public UnityHttp Http { get; }
        public ServerApi Api { get; }
        public MatchSearch Search { get; }

        /// The match on its seat (null before the seat).
        public MatchClient Client { get; private set; }

        /// The seat wa-api gave (null before).
        public MatchSeat Seat => Search.Seat;

        /// QUICK MATCH 1 VS 1 as the lobby's QuickSearch asks (SOLO, the game's protocol and numbers).
        public void QuickMatch() => Search.Quick((int)MatchMode.Solo, MatchProtocol.Proto, MatchProtocol.Numbers);

        /// LONE WOLF DUO / SQUAD of `size` (2 or 4) as TeamSearch asks: alone, or with its group's accounts (`group`, this
        /// phone's among them).
        public void TeamMatch(int size, IList<string> group = null) =>
            Search.Quick(size >= 4 ? (int)MatchMode.Squad : (int)MatchMode.Duo, MatchProtocol.Proto, MatchProtocol.Numbers, group);

        /// A custom room's ticket (RoomTickets' fields: {code, team?, start?}).
        public void Room(GDict fields) => Search.Start(fields);

        /// One frame of this phone at `nowMs` (E2e.NowMs), `delta` seconds after the last.
        public void Frame(double delta, double nowMs)
        {
            Api.Process(delta);
            Http.Process(delta);
            Search.Process(delta);
            if (Client == null && Search.State == MatchSearchState.Seated && Search.Seat != null)
            {
                Client = new MatchClient(net) { AllowLocalWs = true };
                Assert.That(Client.Begin(Search.Seat.Url, Search.Seat.Ticket, nowMs), Is.EqualTo(MatchConnect.Ok),
                    "the other phone's socket to its seat");
                Client.Ready(ReadyWhenSeated);
            }
            Client?.Frame(nowMs);
        }

        /// Its QUIT MATCH: LEAVE, then the socket closes.
        public void LeaveMatch() => Client?.Leave();

        /// Everything let go (the match's socket closed, the search stopped, the calls dropped).
        public void Close()
        {
            Client?.Close();
            Search.Stop();
            Http.AbortAll();
        }
    }

    /// sp-e2e: the app's scene flow (SceneFlow), each way written down, loading only while Loads.
    internal sealed class E2eFlow : ISceneFlow
    {
        readonly SceneFlow real = new SceneFlow();
        public readonly List<string> Calls = new List<string>();
        public bool Loads = true;

        public void GotoLogin()
        {
            Calls.Add("login");
            if (Loads)
                real.GotoLogin();
        }

        public void GotoLobby()
        {
            Calls.Add("lobby");
            if (Loads)
                real.GotoLobby();
        }

        public void GotoArena()
        {
            Calls.Add("arena");
            if (Loads)
                real.GotoArena();
        }

        public void GotoHudEditor()
        {
            Calls.Add("hud editor");
            if (Loads)
                real.GotoHudEditor();
        }

        public string Current => real.Current;
    }
}
