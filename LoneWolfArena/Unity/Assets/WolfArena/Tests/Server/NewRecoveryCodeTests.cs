using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// GET A NEW CODE (ServerApi.NewRecovery and what follows it, NewRecoveryCode; not in Godot:
    /// Tools/ported_from/gap_keep.txt): a player who lost his recovery code gets a new one. The new one is on the disk
    /// before anybody sees it; its word (POST /v1/recovery/saved) goes once it was shown, again at every start until the
    /// server answers, and before another new one is asked for; an answer that never came, a full phone, a code that is not
    /// the newest and a server without these calls are each said as they are.
    /// </summary>
    [Category("Golden")]
    public class NewRecoveryCodeTests
    {
        const string TestServer = "http://127.0.0.1:47841";
        const string REC = "user://server_recovery.json";
        const string NEW = "WXYZ-ABCD-EFGH", NEWER = "QRST-QRST-QRST";
        const long T0 = 1780000000000L;

        FakeHttp http;
        TestCloud cloud;
        TestClock clock;
        MemoryFiles files;
        ServerApi api;
        List<string> said;
        ServerUrlEnv env;

        [SetUp]
        public void Fresh()
        {
            StorageGate.ResetForTests();
            env = new ServerUrlEnv(TestServer);
            http = new FakeHttp();
            cloud = new TestCloud();
            clock = new TestClock { UnixMs = T0 };
            files = new MemoryFiles();
            said = new List<string>();
            Start();
        }

        [TearDown]
        public void Forget()
        {
            env.Dispose();
            StorageGate.ResetForTests();
        }

        /// The game's start on the same phone: its hello answered.
        void Start(bool hello = true)
        {
            api = new ServerApi(http, clock, files, null, new TestLog()) { Cloud = cloud, InTree = false, OrdersChecked = true };
            api.ShownForTests = () => true;
            api.CfgT = 1.0e9;
            http.Sent.Clear();
            if (!hello)
                return;
            http.Answers.Insert(0, new KeyValuePair<int, object>(200, new GDict { ["ok"] = true, ["coins"] = 200L, ["fresh"] = false, ["recovery"] = "", ["now"] = T0 }));
            api.Hello();
            Assert.That(api.HelloOk, Is.True);
        }

        static GDict Ok(string key, object value) => new GDict { ["ok"] = true, [key] = value, ["now"] = T0 };

        static GDict No(string err) => new GDict { ["ok"] = false, ["err"] = err, ["now"] = T0 };

        string Kept() => api.KeptRecovery(cloud.MyId, REC);

        string File_() => files.Exists(REC) ? files.ReadText(REC) : "";

        string[] Calls() => http.Sent.Select(FakeHttp.PathOf).Where(p => p.StartsWith("/v1/recovery", StringComparison.Ordinal)).ToArray();

        /// The code of the last word sent (the polls of the lobby go on between them).
        object LastWord() => ((GDict)GodotJson.ParseString(http.Sent.Last(r => FakeHttp.PathOf(r) == "/v1/recovery/saved").Body)).Get("code");

        void Ask() => api.NewRecovery(r => said.Add(r.Ok ? "ok" : r.Err));

        /// The code on the page (its next frame).
        void Show()
        {
            api.CodeShown();
            api.Process(0.0);
        }

        [Test]
        public void ANewCodeIsOnTheDiskBeforeItIsShownAndItsWordGoesOnceItWas()
        {
            Assert.That(api.OffersNewCode(), Is.True, "no code is kept: ACCOUNT offers a new one");
            Assert.That(api.NewCodeLine(), Is.EqualTo("Recovery code lost, or never written down? Get a new one here."));
            string atAnswer = null;
            http.Answer(200, Ok("recovery", NEW));
            api.NewRecovery(r =>
            {
                atAnswer = File_();
                said.Add(r.Ok ? "ok" : r.Err);
            });
            Assert.That(said, Is.EqualTo(new[] { "ok" }));
            Assert.That(atAnswer, Does.Contain(NEW), "on the disk before anybody is told");
            Assert.That(Kept(), Is.EqualTo(NEW));
            Assert.That(api.OffersNewCode(), Is.False);
            Assert.That(api.KeptCodeIsNew(), Is.True, "not the first one: other words under it");
            Assert.That(Calls(), Is.EqualTo(new[] { "/v1/recovery/new" }), "not a word before it was on the screen");
            Assert.That(http.Sent.Last().Method, Is.EqualTo("POST"));
            Assert.That(http.Sent.Last().Body, Is.EqualTo("{}"));

            http.Answer(200, Ok("saved", true));
            Show();
            Assert.That(Calls(), Is.EqualTo(new[] { "/v1/recovery/new", "/v1/recovery/saved" }));
            Assert.That(LastWord(), Is.EqualTo(NEW));
            Show();
            Assert.That(Calls().Length, Is.EqualTo(2), "once, however often the page is drawn");
            Assert.That(Kept(), Is.EqualTo(NEW), "it stays until I SAVED IT");
            Start();
            Show();
            Assert.That(Calls(), Is.Empty, "answered: nothing to say at the next start");
            Assert.That(Kept(), Is.EqualTo(NEW));
            Assert.That(api.KeptCodeIsNew(), Is.True);
            api.CodeWrittenDown();
            Assert.That(Kept(), Is.EqualTo(""));
            Assert.That(files.Exists(REC), Is.False, "I SAVED IT: nothing of it is left here");
        }

        [Test]
        public void ItsWordIsSaidAgainAtEveryStartUntilTheServerAnswers()
        {
            http.Answer(200, Ok("recovery", NEW));
            Ask();
            Show();                                                            // (no answer)
            Assert.That(Calls().Last(), Is.EqualTo("/v1/recovery/saved"));
            Start();                                                           // (none again)
            Assert.That(Calls(), Is.EqualTo(new[] { "/v1/recovery/saved" }), "the next start");
            api.CodeWrittenDown();
            Assert.That(Kept(), Is.EqualTo(""), "I SAVED IT: off the page ...");
            Start();
            Assert.That(Calls(), Is.EqualTo(new[] { "/v1/recovery/saved" }), "... and still owed to the server");
            Assert.That(LastWord(), Is.EqualTo(NEW));
            http.Answer(503, No("maintenance"));
            Start();
            Assert.That(Calls().Length, Is.EqualTo(1));
            http.Answer(200, Ok("saved", true));
            Start();
            Assert.That(Calls().Length, Is.EqualTo(1));
            Assert.That(files.Exists(REC), Is.False, "answered: nothing is left");
            Start();
            Assert.That(Calls(), Is.Empty);
        }

        [Test]
        public void ACodeNobodySawYetIsShownByTheNextStartBeforeItsWordGoes()
        {
            http.Answer(200, Ok("recovery", NEW));
            Ask();
            Start();                                                           // (the game was closed between the answer and the page)
            Assert.That(Kept(), Is.EqualTo(NEW), "ACCOUNT shows it");
            Assert.That(Calls(), Is.Empty, "the server is not told that it was seen");
            http.Answer(200, Ok("saved", true));
            Show();
            Assert.That(Calls(), Is.EqualTo(new[] { "/v1/recovery/saved" }));
        }

        [Test]
        public void TheLastOnesWordGoesBeforeAnotherNewOneIsAskedFor()
        {
            http.Answer(200, Ok("recovery", NEW));
            Ask();
            Show();
            api.CodeWrittenDown();
            Assert.That(api.OffersNewCode(), Is.True);
            http.Sent.Clear();
            Ask();
            Assert.That(Calls(), Is.EqualTo(new[] { "/v1/recovery/saved" }), "no answer to it: no other new code is asked for");
            Assert.That(said, Is.EqualTo(new[] { "ok", "net" }));
            Assert.That(api.NewCodeWhy("net"), Is.EqualTo("SERVER NOT REACHABLE"), "the code on paper is the newest: no word of 24 hours");
            http.Answer(200, Ok("saved", true));
            http.Answer(200, Ok("recovery", NEWER));
            http.Sent.Clear();
            Ask();
            Assert.That(Calls(), Is.EqualTo(new[] { "/v1/recovery/saved", "/v1/recovery/new" }));
            Assert.That(LastWord(), Is.EqualTo(NEW));
            Assert.That(Kept(), Is.EqualTo(NEWER));
        }

        [Test]
        public void ACodeThatIsNotTheNewestLeavesThePageWhichSaysSoAndOffersANewOne()
        {
            http.Answer(200, Ok("recovery", NEW));
            Ask();
            int told = 0;
            api.AccountChanged += () => told++;
            http.Answer(404, No("code"));
            Show();
            Assert.That(Kept(), Is.EqualTo(""), "it restores nothing");
            Assert.That(told, Is.EqualTo(1), "the page draws itself again");
            Assert.That(api.OffersNewCode(), Is.True);
            Assert.That(api.NewCodeLine(), Is.EqualTo("The last code shown here is not the newest any more: get a new one here."));
            Start();
            Assert.That(api.NewCodeLine(), Is.EqualTo(NewRecoveryCode.LINE_OLD), "over a restart too: he may have it on paper");
            Assert.That(Calls(), Is.Empty);
            http.Answer(503, No("maintenance"));
            Ask();
            Assert.That(api.NewCodeLine(), Is.EqualTo(NewRecoveryCode.LINE_OLD), "refused: nothing is changed");
            http.Answer(200, Ok("recovery", NEWER));
            Ask();
            Assert.That(Kept(), Is.EqualTo(NEWER));
            // the same answer when a next one is asked for first
            http.Answer(404, No("code"));
            http.Answer(200, Ok("recovery", NEW));
            Ask();
            Assert.That(Kept(), Is.EqualTo(NEW));
        }

        [Test]
        public void AnAnswerThatNeverCameIsRememberedAndNothingFalseIsSaid()
        {
            Ask();
            Assert.That(said, Is.EqualTo(new[] { "net" }));
            Assert.That(Kept(), Is.EqualTo(""));
            Assert.That(api.NewCodeWhy("net"), Is.EqualTo("SERVER NOT REACHABLE. TRY AGAIN SOON: THE CODE YOU WROTE DOWN BEFORE MAY STOP WORKING AFTER 24 HOURS."));
            Start();
            Assert.That(api.OffersNewCode(), Is.True);
            Assert.That(api.NewCodeLine(), Is.EqualTo("A new code was asked for, but it is not on this phone: get it here. The code you wrote down before may stop working after 24 hours."));
            Assert.That(Calls(), Is.Empty, "no word of a code nobody has");
            http.Answer(200, Ok("nothing", 1L));
            Ask();
            Assert.That(said.Last(), Is.EqualTo("net"), "an answer without a code is none");
            Assert.That(api.NewCodeLine(), Is.EqualTo(NewRecoveryCode.LINE_ASKED));
            http.Answer(200, Ok("recovery", NEW));
            Ask();
            Assert.That(said.Last(), Is.EqualTo("ok"));
            Assert.That(Kept(), Is.EqualTo(NEW));
        }

        [Test]
        public void AServerWithoutTheseCallsIsNotAskedAgainInThisRun()
        {
            http.Answer(404, No("route"));
            Ask();
            Assert.That(said, Is.EqualTo(new[] { "route" }));
            Assert.That(api.NewCodeOff, Is.True);
            Assert.That(api.NewCodeLine(), Is.EqualTo("NEW RECOVERY CODES ARE NOT READY YET: TRY AGAIN LATER"));
            Assert.That(api.NewCodeWhy("route"), Is.EqualTo(NewRecoveryCode.LINE_OFF));
            Assert.That(files.Exists(REC), Is.False, "nothing was made: nothing is remembered");
            Start();
            Assert.That(api.NewCodeOff, Is.False, "the next start offers it again");
            Assert.That(api.NewCodeLine(), Is.EqualTo(NewRecoveryCode.LINE));
        }

        /// A server that had these calls and has them no more (an older one was put back): no button that could only fail, and
        /// the word it is owed waits for a later start.
        [Test]
        public void AServerThatHasLostTheseCallsIsNotAskedAgainEitherAndTheWordStaysOwed()
        {
            http.Answer(200, Ok("recovery", NEW));
            Ask();
            Show();                                                            // (no answer to its word)
            api.CodeWrittenDown();
            Assert.That(api.NewCodeOff, Is.False, "no answer is no missing call");
            int told = 0;
            api.AccountChanged += () => told++;
            http.Answer(404, No("route"));
            Ask();
            Assert.That(said.Last(), Is.EqualTo("route"));
            Assert.That(api.NewCodeOff, Is.True);
            Assert.That(told, Is.EqualTo(1), "the page draws itself again, with no button");
            Assert.That(api.NewCodeLine(), Is.EqualTo(NewRecoveryCode.LINE_OFF));
            Assert.That(api.NewCodeWhy("route"), Is.EqualTo(NewRecoveryCode.LINE_OFF));
            http.Answer(404, No("route"));
            Start();
            Assert.That(Calls(), Is.EqualTo(new[] { "/v1/recovery/saved" }), "the next start says it again ...");
            Assert.That(api.NewCodeOff, Is.True, "... and hears the same");
            http.Answer(200, Ok("saved", true));
            Start();
            Assert.That(LastWord(), Is.EqualTo(NEW));
            Assert.That(files.Exists(REC), Is.False, "answered: nothing is left");
            Assert.That(api.NewCodeOff, Is.False);
            Assert.That(api.NewCodeLine(), Is.EqualTo(NewRecoveryCode.LINE));
        }

        /// A sign-in page of a public Wi-Fi (or a proxy's own) that answers 404 in the server's place is no answer of the server.
        [Test]
        public void AStrangersPageNotFoundDoesNotTakeTheButtonAway()
        {
            http.Answer(404, "<html><body>404 Not Found</body></html>");
            Ask();
            Assert.That(said, Is.EqualTo(new[] { "net" }));
            Assert.That(api.NewCodeOff, Is.False, "to the question");
            http.Answer(200, Ok("recovery", NEW));
            Ask();
            http.Answer(404, "<html><body>404 Not Found</body></html>");
            Show();
            Assert.That(Calls().Last(), Is.EqualTo("/v1/recovery/saved"));
            Assert.That(api.NewCodeOff, Is.False, "to the word: it is only owed");
            Assert.That(Kept(), Is.EqualTo(NEW));
            http.Answer(200, Ok("saved", true));
            Start();
            Assert.That(LastWord(), Is.EqualTo(NEW));
        }

        [Test]
        public void AFullPhoneAsksForNoCodeItCouldNotKeep()
        {
            files.FailWrite.Add(REC + ".tmp");
            Ask();
            Assert.That(said, Is.EqualTo(new[] { "noroom" }));
            Assert.That(Calls(), Is.Empty, "the server is not asked: the code he has stays as it is");
            Assert.That(api.NewCodeWhy("noroom"), Is.EqualTo("STORAGE IS FULL: FREE SOME SPACE, THEN TRY AGAIN. NO NEW CODE WAS MADE."));
            // (in a run whose first copy of the old game's files could not be made nothing is written, room or not)
            StorageGate.SetCopy(StorageGate.NOT_COPIED);
            Assert.That(api.NewCodeWhy("noroom"), Is.EqualTo("NOTHING IS SAVED NOW: FREE SOME SPACE, THEN START THE GAME AGAIN. NO NEW CODE WAS MADE."));
            StorageGate.SetCopy("");
            // full in the moment between the question and its answer
            files.FailWrite.Clear();
            http.Hold = true;
            Ask();
            files.FailWrite.Add(REC + ".tmp");
            http.Answer(200, Ok("recovery", NEW));
            http.Release();
            Assert.That(said.Last(), Is.EqualTo("notkept"));
            Assert.That(Kept(), Is.EqualTo(""), "a code that is not on the disk is never shown");
            Assert.That(api.NewCodeWhy("notkept"), Is.EqualTo("STORAGE IS FULL: FREE SOME SPACE, THEN TRY AGAIN. THE CODE YOU WROTE DOWN BEFORE WORKS FOR 24 HOURS AT MOST."),
                "at most: when an earlier answer was lost more than a day ago, that code is over already");
            Assert.That(api.NewCodeLine(), Is.EqualTo(NewRecoveryCode.LINE_ASKED), "its words are true for an answer that came, too");
            Show();
            Assert.That(Calls(), Is.EqualTo(new[] { "/v1/recovery/new" }), "no word for it");
        }

        [Test]
        public void DeleteMyDataWhileTheAnswerIsOnItsWayKeepsNothingOfTheOldAccount()
        {
            http.Hold = true;
            Ask();
            api.Forget();
            cloud.HasKey = false;
            http.Answer(200, Ok("recovery", NEW));
            http.Release();
            Assert.That(said, Is.EqualTo(new[] { "net" }));
            Assert.That(files.Files.Values.Any(b => System.Text.Encoding.UTF8.GetString(b).Contains(NEW)), Is.False);
            Assert.That(files.Exists(REC), Is.False);
        }

        [Test]
        public void TheFirstHellosCodeNeedsNoWordAndANewAccountsCodeEndsAnOldWord()
        {
            http.Answers.Clear();
            Start(false);
            http.Answer(200, new GDict { ["ok"] = true, ["coins"] = 10L, ["fresh"] = true, ["recovery"] = "ABCD-EFGH-JKLM", ["now"] = T0 });
            api.Hello();
            Show();
            Assert.That(Calls(), Is.Empty, "the account's first code: the server made it with the account");
            Assert.That(api.KeptCodeIsNew(), Is.False);
            Assert.That(Kept(), Is.EqualTo("ABCD-EFGH-JKLM"));
            // a word still owed when the server made the account anew (same player, new code)
            api.CodeWrittenDown();
            http.Answer(200, Ok("recovery", NEW));
            Ask();
            Show();
            api.CodeWrittenDown();
            Start(false);
            http.Answer(200, new GDict { ["ok"] = true, ["coins"] = 10L, ["fresh"] = true, ["recovery"] = "MNPQ-MNPQ-MNPQ", ["now"] = T0 });
            api.Hello();
            Assert.That(Kept(), Is.EqualTo("MNPQ-MNPQ-MNPQ"));
            Assert.That(Calls(), Is.Empty, "the old word is not sent for the new account's code");
        }

        [Test]
        public void NothingIsOfferedBeforeTheServerKnowsTheAccountOrWithoutAKey()
        {
            Start(false);
            Assert.That(api.OffersNewCode(), Is.False, "no hello in this run yet");
            Start();
            cloud.HasKey = false;
            Assert.That(api.OffersNewCode(), Is.False);
            Ask();
            Assert.That(said.Last(), Is.EqualTo("net"));
            Assert.That(Calls(), Is.Empty);
        }

        [Test]
        public void AnAccountWhoseCoinsMovedToAnotherPhoneIsOfferedNoCodeForThem()
        {
            Assert.That(api.OffersNewCode(), Is.True);
            http.Answer(403, No("closed"));
            api.PollLobby();
            Assert.That(api.Closed, Is.True);
            Assert.That(api.OffersNewCode(), Is.False, "a button that can only fail, for coins that are not here any more");
            Ask();
            Assert.That(said.Last(), Is.EqualTo("closed"));
            Assert.That(Calls(), Is.Empty);
            Assert.That(files.Exists(REC), Is.False);
        }

        // ------------------------------------------------------------------ closed, cut off or full at any step

        /// What goes wrong at one step (a write, a rename or a remove of the kept code's file, or a call to the server).
        enum Trouble
        {
            None,
            Closed,                  // the app is closed before it
            ClosedAfterwards,        // a call: the server does it, the app is closed before its answer
            CallLost,                // a call: it never leaves
            AnswerLost,              // a call: the server does it, its answer never comes
            NoCallLeaves,            // that call and every later one
            NoAnswerComes,           // that answer and every later one
            Full                     // from here on the phone has no room left
        }

        /// <summary>
        /// A phone and its account on the server, with one Trouble at one step: the disk (what a next start finds of it) and
        /// the server's two calls as it does them (server/src/accounts.js recoveryNew and recoverySaved: the newest code, and
        /// the one it replaced for a day after the newest question, or until the phone says that it has the newest).
        /// </summary>
        sealed class Phone : IHttp, IFileStore, ICloudLink
        {
            public const string PAPER = "PAPR-PAPR-PAPR";
            const long DAY = 86400000L;

            readonly TestClock clock;
            MemoryFiles disk = new MemoryFiles();
            SortedDictionary<string, byte[]> left;       // the disk when the app was closed
            public string Newest = PAPER;
            string old = "";
            long oldUntil;
            int made;

            public int Steps;
            public int At;
            public Trouble What;
            public bool Dead => left != null;
            bool full, deaf, mute;

            public Phone(TestClock clock) => this.clock = clock;

            /// The game started again on what is on the disk, the phone with room and a line again.
            public void Start(int at = 0, Trouble what = Trouble.None)
            {
                var next = new MemoryFiles();
                foreach (KeyValuePair<string, byte[]> e in left ?? disk.Snapshot())
                    next.Files[e.Key] = e.Value;
                disk = next;
                left = null;
                full = deaf = mute = false;
                Steps = 0;
                At = at;
                What = what;
            }

            public bool Restores(string code) => code != "" && (code == Newest || (code == old && oldUntil > clock.UnixMs));

            /// The code's own file as a next start would read it (its .bak when it is not there).
            public bool OnTheDisk(string code) =>
                ((disk.ReadText(REC) ?? disk.ReadText(REC + ".bak")) ?? "").Contains(code);

            /// One step more; whether it is the one (a closed app's later steps are nobody's).
            bool Step()
            {
                if (Dead || ++Steps != At)
                    return false;
                if (What == Trouble.Closed)
                    left = disk.Snapshot();
                full |= What == Trouble.Full;
                mute |= What == Trouble.NoCallLeaves;
                deaf |= What == Trouble.NoAnswerComes;
                return true;
            }

            bool Room()
            {
                Step();
                return !full;
            }

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                string path = FakeHttp.PathOf(req);
                bool now = path.StartsWith("/v1/recovery", StringComparison.Ordinal) && Step();
                if (Dead)
                    return;
                if (mute || (now && What == Trouble.CallLost))
                {
                    done(new HttpResp { Result = 2, Code = 0 });
                    return;
                }
                int code = 200;
                GDict body = Ok("coins", 200L);
                if (path == "/v1/recovery/new")
                {
                    old = oldUntil > clock.UnixMs ? old : Newest;
                    oldUntil = clock.UnixMs + DAY;
                    Newest = "NEW" + "ABCDEFGH"[made++] + "-WXYZ-WXYZ";
                    body = Ok("recovery", Newest);
                }
                else if (path == "/v1/recovery/saved")
                {
                    if ((((GDict)GodotJson.ParseString(req.Body)).Get("code") as string) == Newest)
                    {
                        old = "";
                        oldUntil = 0;
                        body = Ok("saved", true);
                    }
                    else
                    {
                        code = 404;
                        body = No("code");
                    }
                }
                if (now && What == Trouble.ClosedAfterwards)
                {
                    left = disk.Snapshot();
                    return;
                }
                if (deaf || (now && What == Trouble.AnswerLost))
                {
                    done(new HttpResp { Result = 13, Code = 0 });
                    return;
                }
                done(new HttpResp { Result = 0, Code = code, Body = System.Text.Encoding.UTF8.GetBytes(GodotJson.Stringify(body)) });
            }

            public string Root => disk.Root;
            public string Abs(string userPath) => disk.Abs(userPath);
            public bool Exists(string userPath) => disk.Exists(userPath);
            public string ReadText(string userPath) => disk.ReadText(userPath);
            public byte[] ReadBytes(string userPath) => disk.ReadBytes(userPath);
            public string[] List(string userDirPath) => disk.List(userDirPath);
            public bool WriteText(string userPath, string text) => Room() && disk.WriteText(userPath, text);
            public bool WriteBytes(string userPath, byte[] data) => Room() && disk.WriteBytes(userPath, data);
            public bool Rename(string from, string to) { Step(); return disk.Rename(from, to); }
            public bool Remove(string userPath) { Step(); return disk.Remove(userPath); }

            public string MyId => "a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0";
            public bool HasIdentity() => true;
            public bool InMatchNow() => false;
            public void ProgressBack() { }
            public string PublicKeyPem() => "a test's";
            public string SignText(string text) => "a test's";
            public string RoomTid => "";
            public string JoinState => "";
            public string JoiningCode() => "";
            public string RoomStartedCode() => "";
            public bool InSession() => false;
            public bool SessionMulti => false;
            public GDict Group => null;
        }

        /// The player in ACCOUNT on that phone: what he sees, and what he has on paper.
        sealed class Player
        {
            readonly Phone phone;
            readonly TestClock clock;
            readonly string where;
            ServerApi api;
            public string Paper = Phone.PAPER;

            public Player(Phone phone, TestClock clock, string where)
            {
                this.phone = phone;
                this.clock = clock;
                this.where = where;
            }

            public void Start(int at = 0, Trouble what = Trouble.None)
            {
                phone.Start(at, what);
                api = new ServerApi(phone, clock, phone, null, new TestLog()) { Cloud = phone, InTree = false, OrdersChecked = true };
                api.ShownForTests = () => false;
                api.Hello();
            }

            string Kept() => api.KeptRecovery(phone.MyId, REC);

            /// ACCOUNT drawn: a code on it is on the disk, whatever happens next.
            void Look()
            {
                string code = Kept();
                if (code == "" || phone.Dead)
                    return;
                Assert.That(phone.OnTheDisk(code), Is.True, where + ": a code on the screen that is not on the disk");
                api.CodeShown();
                api.Process(0.0);
            }

            void AskAndLook()
            {
                if (phone.Dead || !api.OffersNewCode())
                    return;
                api.NewRecovery();
                Look();
            }

            /// A code asked for, written down and put away, and one more.
            public void Play()
            {
                Look();
                AskAndLook();
                if (!phone.Dead && Kept() != "")
                {
                    string code = Kept();
                    Paper = code;                                      // (he taps I SAVED IT once he wrote it down)
                    api.CodeWrittenDown();
                }
                AskAndLook();
            }

            /// Whatever happened: a code that restores the account is on his paper or on this phone, for the next day at
            /// least; and the page never says less than what became of the one on paper.
            public void Check()
            {
                string kept = Kept();
                Assert.That(phone.Restores(Paper) || phone.Restores(kept), Is.True, where + ": no code restores the account");
                if (kept == "" && api.NewCodeLine() == NewRecoveryCode.LINE)
                    Assert.That(phone.Newest, Is.EqualTo(Paper), where + ": the page keeps quiet about a code on paper that is replaced");
            }

            /// Two days later, with the server there: the page leads to a code that restores the account for good.
            public void CheckLater()
            {
                clock.UnixMs += 2 * 86400000L;
                Start();
                if (Kept() == "" && api.NewCodeLine() == NewRecoveryCode.LINE)
                {
                    Assert.That(phone.Newest, Is.EqualTo(Paper), where + ": two days later the page says nothing");
                    return;
                }
                Look();
                if (Kept() == "")
                    AskAndLook();
                Assert.That(Kept(), Is.EqualTo(phone.Newest), where + ": two days later");
                clock.UnixMs += 2 * 86400000L;
                Assert.That(phone.Restores(Kept()), Is.True, where + ": and it stays so");
            }
        }

        /// The app closed, a call or an answer lost (that one or all from it on), or the phone full, at every step of two new
        /// codes; and after a run whose calls did not leave, one whose answers do not come. (Every pair of troubles, 27,931
        /// runs, was tried once on 22 Dec 2026: this is what each of the flow's rules is needed for.)
        [Test]
        public void WhereverItIsCutOffACodeThatRestoresTheAccountIsOnPaperOrOnThePhone()
        {
            void Run(int at, Trouble what, int at2, Trouble what2, out int steps, out int steps2)
            {
                string where = "step " + at + " " + what + (what2 != Trouble.None ? ", then step " + at2 + " " + what2 : "");
                clock.UnixMs = T0;
                var phone = new Phone(clock);
                var player = new Player(phone, clock, where);
                player.Start(at, what);
                player.Play();
                steps = phone.Steps;
                clock.UnixMs += 3600000L;
                player.Start();
                player.Check();
                player.Start(at2, what2);
                player.Play();
                steps2 = phone.Steps;
                clock.UnixMs += 3600000L;
                player.Start();
                player.Check();
                player.CheckLater();
            }
            Run(0, Trouble.None, 0, Trouble.None, out int all, out _);
            Assert.That(all, Is.GreaterThan(20), "two codes asked for, kept, shown and told");
            foreach (Trouble what in Enum.GetValues(typeof(Trouble)))
            {
                for (int at = 1; at <= all && what != Trouble.None; at++)
                {
                    Run(at, what, 0, Trouble.None, out _, out int then);
                    for (int at2 = 1; at2 <= then && what == Trouble.NoCallLeaves; at2++)
                        Run(at, what, at2, Trouble.NoAnswerComes, out _, out _);
                }
            }
        }
    }
}
