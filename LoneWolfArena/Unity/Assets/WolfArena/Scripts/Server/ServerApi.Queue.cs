// scripts/server_api.gd at the pin 19eeff1: the node (_notification, _process, _lobby_shown; _ready's
// PROCESS_MODE_ALWAYS is App's Pump, which runs Process every frame) and the queue (request, request_signed,
// drop_queued, _pump, _send, _send_signed, _http, _on_reply, _close, shut_err, _answer). Not in Godot: the gate of
// ServerConfig.LiveWrites (PLAN 2.6) where a call would leave this build (MayLeave), with a live-test build's rules
// (ServerConfig.MaySendCall: LiveTestBuild) [sp-release] and a test-world build's (TestWorldBuild).
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Server
{
    public sealed partial class ServerApi
    {
        /// device_restore.gd FIND_PATH: the restore look-up, unsigned (a phone with no key yet asks it).
        internal const string RESTORE_FIND_PATH = "/v1/restore/find";

        /// Godot's HTTPRequest.RESULT_SUCCESS (IHttp's HttpResp.Result).
        const int RESULT_SUCCESS = 0;

        /// One call in the queue (server_api.gd's job Dictionary).
        sealed class Job
        {
            public string Method = "GET";
            public string Path = "";                 // from /v1 on, with its query
            public object Body;                      // a GDict (a POST), null for a GET
            public Action<ServerReply> Done;
            public bool Auth;                        // signed: every call but GET /v1/status and the restore look-up
            public bool HelloAgain;                  // (hello_again) a 401 "hello" sent it again once
            public bool TsAgain;                     // (ts_again) a 409 "ts" sent it again once
            public bool ClockAgain;                  // a 409 "clock" sent it again once (not in Godot: gap_money.txt)
            public bool Reopen;                      // (reopen) a blocked account's hello: sent although it is closed
            public string[] Pre;                     // (pre) headers signed beforehand (request_signed)
            public bool First;                       // asked for with `front`: not even such a call goes before it
        }

        List<Job> queue = new List<Job>();
        /// The calls waiting in the queue (tests: server_unit.gd's _queue.size()).
        internal int Queued => queue.Count;
        /// Their paths, in order (tests: restore_unit.gd's `api._queue.any(...)` on a job's path).
        internal List<string> QueuedPaths() => queue.ConvertAll(j => j.Path);
        /// (_busy) a call is out: the others wait behind it (tests: calls queued behind one in flight).
        internal bool Busy;
        bool pumping;
        bool focused = true;
        bool wasOn;
        /// (_poll_t) The next GET /v1/lobby, s (counts down while the lobby shows; an answer that moved the coins: soon).
        internal double PollT;
        double helloT;
        /// (_hello_wait) a hello is out or queued: no other one.
        internal bool HelloWait;
        double blockedT;                             // (a blocked account: the time to its next hello)
        bool cfgShown;                               // the lobby was on screen (with the focus) last frame
        int restoring;                               // (_restoring) /v1/recover calls out (RestorePending)
        /// (_unsure) Restores with no answer: {from: the server's clock when the first was sent, ms: ticks when the
        /// latest was} (empty: none).
        internal GDict Unsure = new GDict();
        bool settleAsk;                              // (_settle_ask) /v1/me soon: the ledger says what that restore did
        bool liveOffSaid;                            // the LiveWrites line is in the log
        readonly HashSet<string> liveTestSaid = new HashSet<string>(StringComparer.Ordinal);   // (a live-test build's refusals logged) [sp-release]
        readonly List<Action> deferred = new List<Action>();
        readonly List<TreeTimer> timers = new List<TreeTimer>();
        double frameDelta;                           // the last Process's delta (its frame's end: the next Process)
        /// Tests: whether the lobby shows (server_unit.gd's ShownServer); else the scene flow's current scene.
        internal Func<bool> ShownForTests;

        // ------------------------------------------------------------------ the node

        /// _notification: APPLICATION_FOCUS_OUT and _PAUSED (false), APPLICATION_FOCUS_IN and _RESUMED (true: a paid
        /// result the server has not answered goes again at once, ResultsAgain). Net/Http's ServerAppEvents calls it from
        /// Unity's OnApplicationFocus and OnApplicationPause (not paused).
        public void FocusChanged(bool on)
        {
            focused = on;
            if (on)
                ResultsAgain();
        }

        /// (_focused) The app in the foreground with the focus: what FocusChanged set last (tests).
        internal bool Focused => focused;

        /// _notification: WM_CLOSE_REQUEST. The paid challenge not started yet is called off (best effort: the
        /// window closes). Net/Http's ServerAppEvents calls it when the app quits.
        public void CloseRequested() => DropPaid();

        /// _process: every frame (App's Pump, paused or not). First the end of the last frame, as Godot runs it
        /// after every node's _process and the answers that came in it: the calls deferred, then the timers, which
        /// count that frame's time (process_timers: CheckOrders' next GET /v1/buy/<oid> once CHECK_GAP_S has gone by,
        /// the lobby's QUIT once its paid challenge was called off or QUIT_WAIT_S went by, a result read again
        /// RESULT_GAP_S later). Then _process: the paid challenge follows its room (one called off with no answer goes again:
        /// FollowCallOff); the runtime settings while the lobby shows (unsigned: before any key exists too); hello until it is
        /// answered, then the lobby's poll every POLL_S; a blocked account's hello every BLOCKED_RETRY_S; the paid match's
        /// beats; a paid result the server has not answered, again when its time comes (ResendResults).
        public void Process(double delta)
        {
            RunDeferred();
            ProcessTimers(frameDelta);
            frameDelta = delta;
            FollowPaid();
            FollowCallOff(delta);
            FollowKicks(delta);
            ICloudLink cloud = Cloud;
            bool shown = LobbyShown();
            if (shown && focused)
            {
                if (!cfgShown && CfgMs != -1 && clock.TicksMs - CfgMs > (long)(CFG_REFRESH_S * 1000.0))
                    CfgT = Math.Min(CfgT, 1.0);      // (the lobby again after a long while: the settings soon)
                CfgT -= delta;
                if (CfgT <= 0.0)
                    FetchConfig();
            }
            cfgShown = shown && focused;
            bool on = ShouldPoll(shown, focused, cloud != null && cloud.HasIdentity() && !Closed);
            if (on && !wasOn)
            {
                PollT = Math.Min(PollT, 1.0);        // (back to the lobby or to the app: soon, not a whole wait later)
                helloT = Math.Min(helloT, HelloSoonS());
            }
            wasOn = on;
            if (AccountBlocked && ShouldPoll(LobbyShown(), focused, cloud != null && cloud.HasIdentity()))
            {
                blockedT -= delta;
                if (blockedT <= 0.0 && !HelloWait)
                {
                    blockedT = BLOCKED_RETRY_S;
                    HelloWait = true;
                    Job job = HelloJob();
                    job.Reopen = true;               // (sent although the account is closed: is it unblocked?)
                    queue.Add(job);
                    Pump();
                }
            }
            if (on && !HelloOk && !Full)
            {
                helloT -= delta;
                if (helloT <= 0.0 && !HelloWait)
                {
                    helloT = HELLO_RETRY_S;
                    SayHello();
                }
            }
            else if (on)
            {
                PollT -= delta;
                if (PollT <= 0.0)
                {
                    PollT = POLL_S;
                    PollLobby();
                    settleAsk = settleAsk || !Unsure.IsEmpty();    // (a restore with no answer: with every poll until the ledger says)
                }
                FollowStray();
                FollowStillIn();
            }
            if (settleAsk && restoring == 0)
            {
                settleAsk = false;
                if (!Unsure.IsEmpty())
                    FetchMe();
            }
            Beat(delta);
            ResendResults(clock.TicksMs);
        }

        /// (_lobby_shown) Whether the lobby (or a page over it) is on screen: the scene flow's current scene.
        bool LobbyShown()
        {
            if (ShownForTests != null)
                return ShownForTests();
            return Services.TryGet(out ISceneFlow flow) && flow.Current == SceneNames.Lobby;
        }

        /// (call_deferred) A call run at the start of the next Process.
        void CallDeferred(Action call) => deferred.Add(call);

        /// The calls deferred so far, in order, and those they defer meanwhile (Godot's message queue).
        void RunDeferred()
        {
            while (deferred.Count > 0)
            {
                Action call = deferred[0];
                deferred.RemoveAt(0);
                call();
            }
        }

        /// One get_tree().create_timer(s).timeout.connect(timeout): a SceneTreeTimer (process_always: it counts paused
        /// too, as Process runs) with its time left.
        struct TreeTimer
        {
            public double Left;
            public Action Timeout;
        }

        /// get_tree().create_timer(s).timeout.connect(timeout): `timeout` once, when frames of `s` seconds in all have
        /// gone by, counted from the end of this frame (ProcessTimers).
        internal void CreateTimer(double s, Action timeout) => timers.Add(new TreeTimer { Left = s, Timeout = timeout });

        /// SceneTree.process_timers at a frame's end (Process gives it the last frame's time first thing, as that frame's
        /// end): every timer made before it loses the frame's time, and one down to 0 fires and goes, in the order they
        /// were made. A timer made while they fire (an answer at once: the tests') counts from the next frame's end, as
        /// Godot leaves the timers made while it counts for then. Allocates nothing.
        void ProcessTimers(double delta)
        {
            int n = timers.Count;
            int i = 0;
            while (i < n)
            {
                TreeTimer t = timers[i];
                t.Left -= delta;
                if (t.Left > 0.0)
                {
                    timers[i] = t;
                    i++;
                    continue;
                }
                timers.RemoveAt(i);
                n--;
                t.Timeout?.Invoke();
            }
        }

        // ------------------------------------------------------------------ the queue

        /// Queues a call: method "GET" | "POST", path from /v1 on with its query, body a GDict (a POST; null for a
        /// GET); done(reply) once the answer is in (Err: the server's code, "net" for no answer: ErrText says it).
        /// front: ahead of the calls waiting (a challenge called off). One call at a time. Signed, but for the
        /// status and the restore look-up (a phone with no key yet asks it: DeviceRestore).
        public void Request(string method, string path, object body, Action<ServerReply> done = null, bool front = false)
        {
            var job = new Job { Method = method, Path = path, Body = body, Done = done, Auth = path != STATUS_PATH && path != RESTORE_FIND_PATH, First = front };
            if (Closed && job.Auth)
            {
                Answer(job, false, new GDict(), ShutErr());       // (the account is closed: nothing is sent)
                return;
            }
            if (NoAccount && job.Auth && path != HELLO_PATH)
            {
                Answer(job, false, new GDict(), NoAccountErr());  // (no account for this phone: nothing is sent)
                return;
            }
            if (front)
                queue.Insert(0, job);
            else
                queue.Add(job);
            Pump();
        }

        /// Queues a POST with an empty body signed beforehand (SignedHeaders): DeviceRestore's forget, whose key is
        /// deleted right after, or long before a later run sends it again. It goes ahead of the calls waiting, as it
        /// was signed: never signed again (no hello first, no newer time) and its answer changes nothing here (a
        /// "closed" is the deleted account's, not this phone's). done as Request's. Not in Godot: a paid room called off
        /// goes before it (DELETE MY DATA: the entry fees first; this call is kept and sent again when it was not heard).
        public void RequestSigned(string path, string[] headers, Action<ServerReply> done)
        {
            int at = 0;
            while (at < queue.Count && queue[at].First)
                at++;
            queue.Insert(at, new Job { Method = "POST", Path = path, Body = new GDict(), Done = done, Auth = true, Pre = headers ?? new string[0] });
            Pump();
        }

        /// Takes the calls on these paths that wait in the queue out of it (answered "net": never sent). DELETE MY
        /// DATA: no restore save or look-up of the account being deleted may follow its forget, which goes ahead of
        /// the calls waiting (a call already out is answered before it).
        public void DropQueued(IList<string> paths)
        {
            var kept = new List<Job>();
            var dropped = new List<Job>();
            foreach (Job job in queue)
            {
                if (paths.Contains(job.Path) && job.Pre == null)
                    dropped.Add(job);
                else
                    kept.Add(job);
            }
            queue = kept;
            foreach (Job job in dropped)
                Answer(job, false, new GDict(), "net");
        }

        /// (_pump) Sends the calls waiting, one at a time; a call answered at once lets the next one go (tests: after
        /// calls queued behind one in flight).
        internal void Pump()
        {
            if (pumping)
                return;
            pumping = true;
            try
            {
                while (!Busy && queue.Count > 0)
                {
                    Job job = queue[0];
                    queue.RemoveAt(0);
                    Send(job);
                }
            }
            finally
            {
                pumping = false;
            }
        }

        /// (_send) One call out: signed (the account's key; a closed account's calls are answered "closed" or
        /// "blocked", a phone with no key yet "net"), else a POST's Content-Type only.
        void Send(Job job)
        {
            if (job.Pre != null)
            {
                SendSigned(job);
                return;
            }
            ICloudLink cloud = Cloud;
            if (job.Auth)
            {
                if (Closed && !job.Reopen)
                {
                    Answer(job, false, new GDict(), ShutErr());
                    return;
                }
                if (cloud == null || !cloud.HasIdentity())
                {
                    Answer(job, false, new GDict(), "net");       // (no key yet: nothing to sign with)
                    return;
                }
                if (NoAccount && job.Path != HELLO_PATH)
                {
                    Answer(job, false, new GDict(), NoAccountErr());  // (it waited behind the hello that was refused)
                    return;
                }
            }
            if (!MayLeave(job))
                return;
            string bodyText = job.Body == null ? "" : GodotJson.Stringify(job.Body);
            string[] headers;
            if (job.Auth)
                headers = HeadersFor(cloud, job.Method, job.Path, bodyText);
            else
                headers = job.Method == "POST" ? new[] { "Content-Type: application/json" } : new string[0];
            Busy = true;
            var req = new HttpReq { Method = job.Method, Url = BaseUrl() + job.Path, Headers = headers, Body = bodyText, TimeoutS = HTTP_TIMEOUT_S };
            Http(req, (code, text) => OnReply(code, text, job));
        }

        /// (_send_signed) A call signed beforehand, sent as it is; its answer only goes to its caller.
        void SendSigned(Job job)
        {
            if (!MayLeave(job))
                return;
            Busy = true;
            var req = new HttpReq { Method = "POST", Url = BaseUrl() + job.Path, Headers = job.Pre, Body = GodotJson.Stringify(job.Body), TimeoutS = HTTP_TIMEOUT_S };
            Http(req, (code, text) =>
            {
                Busy = false;
                GDict data = new GDict();
                bool ours = false;
                if (text != "" && GodotJson.TryParse(text, out object parsed, out _, out _) && parsed is GDict d)
                {
                    data = d;
                    ours = true;
                }
                bool ok = code == 200 && data.Get("ok") is bool yes && yes;
                string err = data.Get("err") is string e ? e : "";
                DayCapped = !ours && IsDayCapPage(text);
                Answer(job, ok, data, ok ? "" : (err != "" ? err : (DayCapped ? DAY_CAP_ERR : "net")), code);
                Pump();
            });
        }

        /// ServerConfig.LiveWrites' gate (PLAN 2.6): whether this call may leave this build (ServerConfig.MaySend:
        /// any call while LiveWrites is on or to a test server, else only GET /v1/status; a live-test build's
        /// rules read the call's body and the phone's account too: ServerConfig.MaySendCall, LiveTestBuild
        /// [sp-release]). One that may not is answered "net" at once, as when the server cannot be reached; the first
        /// one says so in the log (in a live-test or a test-world build, the first of each call, with its reason).
        bool MayLeave(Job job)
        {
            string baseUrl = BaseUrl();
            string account = Cloud?.MyId ?? "";
            if (ServerConfig.MaySendCall(job.Method, job.Path, baseUrl, job.Body as GDict, account))
                return true;
            bool liveTest = ServerConfig.LiveTest, world = ServerConfig.TestWorld;
            if (liveTest || world)
            {
                string why = world ? TestWorldBuild.Refusal(job.Method, job.Path, baseUrl, job.Body as GDict)
                    : LiveTestBuild.Refusal(job.Method, job.Path, job.Body as GDict, account);
                if (liveTestSaid.Add(job.Method + " " + job.Path))
                    log?.Print("[LoneWolf] server: " + (world ? TestWorldBuild.Banner : LiveTestBuild.Banner) + ": not sent, answered \"net\": " + why);
            }
            else if (!liveOffSaid)
            {
                liveOffSaid = true;
                log?.Print("[LoneWolf] server: live writes off in this build: only GET " + STATUS_PATH + " goes to the live server, every other call is answered \"net\"");
            }
            Answer(job, false, new GDict(), "net");
            return false;
        }

        /// (_http) The transport: IHttp (UnityHttp in the game: HTTP_TIMEOUT_S, Godot's HTTPRequest results),
        /// done(code, text) once; code 0 when nothing answered (no network, the name not found, the time out).
        void Http(HttpReq req, Action<int, string> done)
        {
            if (http == null)
            {
                CallDeferred(() => done(0, ""));            // (no transport: as a request that could not start)
                return;
            }
            http.Send(req, resp => done(resp.Result == RESULT_SUCCESS ? resp.Code : 0, Utf8Text(resp.Body)));
        }

        /// PackedByteArray.get_string_from_utf8.
        static string Utf8Text(byte[] bytes) => bytes == null || bytes.Length == 0 ? "" : GStr.FromUtf8(bytes);

        /// (_on_reply) An answer: the server's clock (ServerOffset, from its "now"); 401 "hello": hello, then the
        /// call once more; 409 "ts": a time above the server's last, once more; 409 "clock": this phone's date is wrong,
        /// once more with the server's time; 403 "closed" / "blocked": the
        /// account closed; 503 "maintenance" and 403 "off": the settings at once; 400 "bad" from a call that sends
        /// what the settings offer: the settings soon. An "ok" that is not true is not ok. One that is not a bool (no
        /// server sends one: http.js ok() and fail() write true or false) is not ok here and the queue goes on, as in
        /// the players' Godot (an --export-release APK, where `data.get("ok") == true` gives null). A Godot debug
        /// build stops _on_reply at that line with a script error (no answer, no _pump), and so does a release build
        /// when that line meets one the first time it runs in the app (checked on Godot 4.7.2's linux_release
        /// template). The same holds for _send_signed's answered and fetch_config's "test_mode".
        void OnReply(int code, string text, Job job)
        {
            Busy = false;
            var data = new GDict();
            object parsed = text != "" ? GodotJson.ParseString(text) : null;
            if (parsed is GDict d)
                data = d;
            DayCapped = !(parsed is GDict) && IsDayCapPage(text);    // (Cloudflare's page, not ours: DAY_CAP_ERR below)
            object now = data.Get("now");
            if (IsNum(now))
            {
                ServerOffset = GV.Int(now) - clock.UnixMs;
                if (game != null)
                    game.ServerClock = ServerOffset / 1000;         // (which day it is: TODAY's task)
            }
            string err = data.Get("err") is string e ? e : "";
            bool ok = code == 200 && data.Get("ok") is bool yes && yes;
            if (!ok && code == 401 && err == "hello" && !Full && !job.HelloAgain && job.Path != HELLO_PATH)
            {
                job.HelloAgain = true;               // an unknown id: hello first, then this call once more
                queue.Insert(0, job);
                queue.Insert(0, HelloJob());
            }
            else if (!ok && code == 409 && err == "ts" && !job.TsAgain)
            {
                job.TsAgain = true;                  // a time not newer: max(now, last + 1), once more (NextTs)
                object last = data.Get("last");
                lastSentTs = Math.Max(lastSentTs, IsNum(last) ? GV.Int(last) : 0);
                queue.Insert(0, job);
            }
            else if (!ok && code == 409 && err == "clock" && !job.ClockAgain)
            {
                // (not in Godot, whose run is refused until the app starts again, its date set right or not) this phone's date is
                // half a day or more ahead: the time refused was never taken, so it is forgotten here too, and the call goes once
                // more with the server's time, as every later one of this run
                job.ClockAgain = true;
                serverTime = true;
                lastSentTs = 0;
                queue.Insert(0, job);
            }
            else
            {
                if (!ok && code == 403 && (err == "closed" || err == "blocked"))
                    Close(err == "blocked");
                else if (!ok && code == 503 && err == "maintenance")
                    ClosedNow(true, CleanText(data.Get("msg"), CFG_TEXT_MAX), "");
                else if (!ok && code == 403 && err == "off")
                    ClosedNow(false, "", SaysClosed(err, data) ? Said(data, "what") : "");   // (a size, or this account alone: nothing switched off)
                else if (!ok && code == 403 && err == ADULT_ERR)
                    AdultMissing();
                else if (!ok && code == 400 && err == "bad" && Has(CFG_BAD_PATHS, job.Path))
                    CfgSoon();                       // (a fee, pack or amount the owner may have taken away)
                Answer(job, ok, data, ok ? "" : (err != "" ? err : (DayCapped ? DAY_CAP_ERR : "net")), code);
            }
            Pump();
        }

        /// (_close) 403 "closed": the coins of this account were moved to another phone (RESTORE COINS there).
        /// Nothing is called any more (the COINS page says so); the calls waiting are answered "closed". byAdmin:
        /// 403 "blocked", the admin panel's BLOCK (AccountBlocked: asked again every BLOCKED_RETRY_S).
        void Close(bool byAdmin = false)
        {
            if (!byAdmin)
                Keep(KEPT_DIAMONDS, false);                     // (not in Godot: they are on the other phone now)
            if (Closed)
            {
                AccountBlocked = AccountBlocked && byAdmin;     // (blocked, then closed by a recovery: for good)
                return;
            }
            Closed = true;
            AccountBlocked = byAdmin;
            blockedT = BLOCKED_RETRY_S;
            Paid = new GDict();
            Invites = new List<object>();
            List<Job> waiting = queue;
            queue = new List<Job>();
            foreach (Job job in waiting)
                Answer(job, false, new GDict(), ShutErr());
            SetCoins(-1);
            PaidChanged?.Invoke();
            InvitesChanged?.Invoke();
            AccountChanged?.Invoke();
        }

        /// The error a closed account's calls get: "blocked" (the admin panel's BLOCK) or "closed".
        public string ShutErr() => AccountBlocked ? "blocked" : "closed";

        /// (_answer) The call's done, if it has one.
        static void Answer(Job job, bool ok, GDict data, string err, int code = 0)
        {
            job.Done?.Invoke(new ServerReply { Ok = ok, Data = data, Err = err, Code = code });
        }
    }
}
