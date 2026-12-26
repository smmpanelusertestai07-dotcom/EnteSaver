// Social lane, STEP 3 (the cloud rooms protocol) and STEP 3/3 of the social screens: Assets/WolfArena/Scripts/Net.Protocol/
// Cloud/Cloud.GroupCode.cs, ported from scripts/cloud.gd on main 50e2852 (its last change 65f9cbc; Tools/ported_from/
// social.txt): "GROUP CODE (join by code)" (cloud.gd 5798-6165), all of it: group_code, code_topic, is_group_code,
// code_display, the code's key and tag (_code_key, _code_tag), the leader's switch (set_code_join, code_open), JOIN BY
// CODE (join_group_code, _code_ask_msg, _tick_code), the leader's side of an ask (_on_code_ask, _code_pending,
// answer_code_ask), the joiner's side of the answer (_on_code_answer), and the group's DUEL (group_duel,
// group_duel_tag). Its consts and fields (CODE_*, my_code, code_join, code_state, _code_topic ...) are Cloud.cs's.
// Held to Godot's answers by Tests/Net.Protocol/Social/CloudRoomsGoldenTests.cs (cloud_social.txt: is_group_code,
// code_display, code_topic) and to the flows by CloudGroupCodeTests.cs (two and three phones on a MemRelay).
// The C# differences: decode_u32 is read little-endian, as Godot reads it on every platform it runs on; "%02d%08d" % [...]
// is GStr.Format. What an ask and an answer say of this phone (its name and outfit) is GameState.ProfileToShare()'s,
// never Profile's (the data lane's carry-over rule 1, as Cloud.Groups.cs's invite). A Cloud without a GameState (the relay
// lane's own tests) has no lobby (as _on_inbox): it listens on no bucket and answers no ask (DUEL CHALLENGES FROM,
// NetMatch.allowed, is the profile's). PER FRAME: _tick_code makes nothing while no join or ask is under way (the bucket's
// topic is made only when it changes: the one listened to is compared with the code in place); while this phone's own
// join asks, its "ask_t" is a boxed double in _cjoin (Godot's dictionary), for those few seconds only.
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        // ---------------------------------------------------------------- GROUP CODE (cloud.gd 5798-6165)

        /// cloud.gd group_code: the GROUP CODE the GROUP bar shows: a member's is the leader's (from the roster), a
        /// leader's or a solo's its own; "" in a custom room.
        public string GroupCode()
        {
            if (InRoom())
                return "";
            if (!Group.IsEmpty() && GV.Str(Group.Get("leader", "")) != MyId)
                return GV.Str(Group.Get("code", ""));
            if (MyCode == "" && MyId != "")
            {
                byte[] r = GCrypto.GenerateRandomBytes(8);
                MyCode = GStr.Format("%02d%08d", (long)(DecodeU32(r, 0) % 100), (long)(DecodeU32(r, 4) % 100000000));
            }
            return MyCode;
        }

        /// cloud.gd code_topic: the bucket topic asks for a code go to: its first 2 digits, random and apart from the
        /// 8 secret ones (so the topic never narrows the secret down).
        public static string CodeTopic(string code) => ROOT + "/gc/" + GStr.Left(code ?? "", 2);

        /// cloud.gd is_group_code: true for a GROUP CODE as typed: CODE_LEN digits, nothing else (spaces taken out
        /// first). [C#: CODE_LEN UTF-16 units of 0-9 are exactly CODE_LEN such code points.]
        public static bool IsGroupCode(string code)
        {
            if (code == null || GStr.Length(code) != CODE_LEN)
                return false;
            foreach (char ch in code)
            {
                if (ch < '0' || ch > '9')
                    return false;
            }
            return true;
        }

        /// cloud.gd code_display: how the GROUP bar shows a code: "12 3456 7890" (COPY and the joiner use the bare
        /// digits).
        public static string CodeDisplay(string code)
        {
            if (code == null || GStr.Length(code) != CODE_LEN)
                return code;
            return GStr.Left(code, 2) + " " + GStr.Substr(code, 2, 4) + " " + GStr.Right(code, 4);
        }

        /// cloud.gd _code_key: a code's key (stretched: CODE_STRETCH HMAC rounds, so an ask seen on the relay is slow
        /// to test codes against).
        internal byte[] CodeKey(string code)
        {
            if (CodeKeys.Get(code) is byte[] kept)
                return kept;
            byte[] k = GStr.Sha256Buffer("lonewolfarena-gcode|" + code);
            byte[] msg = GStr.Utf8(code);
            for (long i = 0; i < CODE_STRETCH; i++)
                k = GCrypto.HmacDigest(HashType.Sha256, k, msg);
            if (CodeKeys.Count > 8)
                CodeKeys.Clear();
            CodeKeys[code] = k;
            return k;
        }

        /// cloud.gd _code_tag: HMAC-SHA256(key, what) in hex.
        internal static string CodeTag(byte[] key, string what) =>
            GStr.HexEncode(GCrypto.HmacDigest(HashType.Sha256, key ?? Array.Empty<byte>(), GStr.Utf8(what)));

        /// cloud.gd set_code_join: the leader's (or a solo's) switch JOIN BY CODE. A leader's roster carries it at once
        /// ("cj"), so a member shows the code only while it works (code_open).
        public void SetCodeJoin(bool on)
        {
            if (CodeJoin != on)
            {
                CodeJoin = on;
                GroupRoster();
                GroupChanged?.Invoke();
            }
        }

        /// cloud.gd code_open: whether the GROUP CODE this phone shows lets anyone in: a leader's or a solo's own switch,
        /// a member's from the leader's roster ("cj"; off until a roster says on). A member shows the code and COPY only
        /// while it is on (its COPY cannot turn the leader's switch on).
        public bool CodeOpen()
        {
            if (!Group.IsEmpty() && GV.Str(Group.Get("leader", "")) != MyId)
                return GV.Truthy(Group.Get("code_join", false));
            return CodeJoin;
        }

        /// cloud.gd join_group_code: JOIN BY CODE: "" when the ask went out (code_state then tells how it goes), else
        /// the notice.
        public string JoinGroupCode(string code)
        {
            code = GStr.StripEdges((code ?? "").Replace(" ", "").Replace("-", ""));
            if (!IsGroupCode(code))
                return GStr.Format("A GROUP CODE HAS %d DIGITS", CODE_LEN);
            // The same code again while its join waits to be let in: asked afresh, the waiting join dropped
            // only once every check below lets the new ask go out (a refused one keeps it as it was).
            bool again = CodeState == "in" && GV.Truthy(Grp.Get("joining", false)) && !InRoom() && code == GV.Str(Group.Get("code", ""));
            if (code == (again ? MyCode : GroupCode()))
                return "THIS IS YOUR OWN GROUP CODE";
            if (!again && (InGroup() || InRoom() || (!Group.IsEmpty() && GV.Str(Group.Get("leader", "")) != MyId)))
                return "EXIT YOUR GROUP FIRST";
            if (InSession || SessionMulti)
                return "A MATCH IS ALREADY STARTING";
            if (Seeking || SearchNeeded > 0)
                return "CANCEL THE SEARCH FIRST";
            if (!Connected || Key == null)
                return "OFFLINE: JOINING A GROUP NEEDS THE INTERNET";
            // [C#: another code while nobody has answered this one takes its place: it may go on asking for minutes]
            if (CodeState == "waiting" || (CodeState == "asking" && code == GV.Str(Cjoin.Get("code", ""))))
                return "A JOIN IS ALREADY UNDER WAY";
            long now = clock.TicksMs;
            CodeTries = CodeTries.FindAll(t => now - GV.Int(t) < 60000);
            if (CodeTries.Count >= CODE_TRIES_MAX)
                return "TOO MANY TRIES: WAIT A MINUTE";
            if (again)
            {
                GroupClose(true);
                CodeState = "";
            }
            CodeTries.Add(now);
            Cjoin = new GDict { { "code", code }, { "key", CodeKey(code) }, { "t", now }, { "ask_t", 0.0 }, { "long", !away.IsShut(code) } };
            CodeState = "asking";
            GroupChanged?.Invoke();
            return "";
        }

        /// [C#] CANCEL while a join by code is under way: it ends without a word (it may go on for minutes: GroupAway.WAIT_MS).
        public void CancelGroupCode()
        {
            if (CodeState == "in" && GV.Truthy(Grp.Get("joining")) && !InRoom())
                GroupClose(true);
            else if (CodeState != "asking" && CodeState != "waiting")
                return;
            Cjoin = new GDict();
            CodeState = "";
            GroupChanged?.Invoke();
        }

        /// [C#] Whether a join by code has heard nothing yet for long enough to say why (GroupAway.QUIET_MS): the keypad.
        public bool CodeQuiet() =>
            CodeState == "asking" && Connected && GV.Truthy(Cjoin.Get("long")) && clock.TicksMs - GV.Int(Cjoin.Get("t")) > GroupAway.QUIET_MS;

        /// How long a join by code goes on after its start, or after the leader was asked. [C#: with no answer at all he may be in
        /// another app: GroupAway.WAIT_MS, but not where nobody lets this phone in again (GroupAway.Shut).]
        long CodePatience() =>
            CodeState == "waiting" ? CODE_ASK_WAIT_MS + 3000 : GV.Truthy(Cjoin.Get("long")) ? GroupAway.WAIT_MS : CODE_WAIT_MS;

        /// cloud.gd _code_ask_msg: the joiner's "gask" as it goes out.
        internal GDict CodeAskMsg()
        {
            GDict shared = game?.ProfileToShare() ?? new GDict();
            return new GDict
            {
                { "t", "gask" }, { "from", MyId }, { "name", GV.Str(shared.Get("name", "")) }, { "bundle", GV.Str(shared.Get("bundle", "")) },
                { "pk", PkPem }, { "mac", CodeTag(Cjoin.Get("key") as byte[], "gask" + MyId) },
            };
        }

        /// [C#] Whether `topic` is CodeTopic(code) already, with no string made (_tick_code asks every frame).
        static bool IsCodeTopic(string topic, string code)
        {
            int root = ROOT.Length;
            return code.Length >= 2 && topic.Length == root + 6 && string.CompareOrdinal(topic, 0, ROOT, 0, root) == 0
                && string.CompareOrdinal(topic, root, "/gc/", 0, 4) == 0 && string.CompareOrdinal(topic, root + 4, code, 0, 2) == 0;
        }

        /// cloud.gd _tick_code: every frame: the leader listens on its code's bucket while code joins can come in (JOIN BY
        /// CODE on, not in QUICK MATCH); a join by code asks every CODE_ASK_S until answered or CODE_WAIT_MS. [C#: while it has no
        /// answer at all as a room's join asks, GroupAway.AskS, and as long: CodePatience.]
        internal void TickCode(double delta, long now)
        {
            string want = "";
            if (game != null && Connected && WantLobby && MyId != "" && IsGroupLeader() && !InRoom() && RoomCode == ""
                && !InSession && !SessionMulti && !Seeking && CodeState != "asking" && CodeState != "waiting")
            {
                string code = GroupCode();
                want = IsCodeTopic(codeTopic, code) ? codeTopic : CodeTopic(code);
            }
            if (want != codeTopic)
            {
                if (codeTopic != "" && Connected)
                    Unsubscribe(codeTopic);
                codeTopic = want;
                if (want != "")
                    Subscribe(want);
            }
            if (CodeAsks.Count > 0)
            {
                foreach (string id in CodeAsks.Keys())
                {
                    if (now - GV.Int((CodeAsks.Get(id) as GDict)?.Get("t", 0L) ?? 0L) > CODE_ASK_WAIT_MS)
                        AnswerCodeAsk(id, false);    // (not answered in time: no)
                }
            }
            if ((CodeState == "asking" || CodeState == "waiting") && !Cjoin.IsEmpty())
            {
                double askT = GV.Float(Cjoin.Get("ask_t", 0.0)) - delta;
                Cjoin["ask_t"] = askT;
                if (askT <= 0.0)
                {
                    Cjoin["ask_t"] = CodeState == "waiting" ? CODE_ASK_S : GroupAway.AskS(now - GV.Int(Cjoin.Get("t")));
                    PublishJson(CodeTopic(GV.Str(Cjoin.Get("code", ""))), CodeAskMsg());
                }
                if (now - GV.Int(Cjoin.Get("t")) > CodePatience())
                {
                    // (a leader that was asked and never answered is not "no group with this code")
                    bool asked = CodeState == "waiting";
                    Cjoin = new GDict();
                    CodeState = asked ? "no_answer" : "none";
                    GroupChanged?.Invoke();
                }
            }
        }

        /// cloud.gd _on_code_ask: a "gask" on this phone's bucket: answered only when its tag is this phone's code's ({}
        /// else, the ask is another group's). Returns the answer that went out ({} for none).
        internal GDict OnCodeAsk(GDict d, bool accepted = false)
        {
            string from = d.Get("from") is string f ? f : "";
            if (GV.Str(d.Get("t", "")) != "gask" || !IsIdText(from) || from == MyId || !(d.Get("mac") is string mac))
                return new GDict();
            if (InRoom() || !IsGroupLeader() || InSession || SessionMulti || Seeking)
                return new GDict();
            if (!accepted && !Bucket("gc", CODE_RATE, 8.0))
                return new GDict();
            byte[] key = CodeKey(GroupCode());
            if (GStr.Length(mac) > 64 || !GCrypto.ConstantTimeCompare(GStr.Utf8(CodeTag(key, "gask" + from)), GStr.Utf8(mac)))
                return new GDict();              // another group's code in the same bucket
            // (the sender's own budget only after the tag: an ask that does not know the code leaves nothing behind)
            if (!accepted && !Bucket("gc" + from, 0.5, 3.0))
                return new GDict();
            if (game == null || !NetMatch.Allowed(game, from, MyId) || CodeKicked.Has(from) || !(d.Get("pk") is string pk)
                || !KeyTextOk(pk) || from != GStr.Left(GStr.Sha256Text(pk), 32))
                return new GDict();              // blocked, not let in by DUEL CHALLENGES FROM, or REMOVEd: no answer
            if (!CodeJoin && !accepted)
                return CodePending(from, d, key);
            long taken = 0;
            if (!Group.IsEmpty())
            {
                taken = GroupList().Count + GrpTable("invited").Count;
                if (GrpTable("invited").Has(from))
                    taken -= 1;
            }
            if (!GroupHas(from) && taken >= GROUP_MAX)
            {
                var no = new GDict { { "t", "gno" }, { "from", MyId }, { "full", true }, { "rt", CodeTag(key, "gno" + MyId) } };
                PublishJson(ROOT + "/u/" + from, no);
                return no;
            }
            bool made = Group.IsEmpty();
            if (made)
                GroupCreate(GMath.Clampi(game.TeamSize, 1, 4));
            string sec = RoomSec(pk);
            if (sec == "")
            {
                if (made)
                    GroupClose(false);
                return new GDict();
            }
            if (!GroupHas(from))
                GrpTable("invited")[from] = clock.TicksMs;
            LetIn(from, pk);
            string who = d.Get("name") is string name ? game.CleanName(name) : "";
            string b = SaveTables.BundleInfoId(d.Get("bundle") is string bundle ? bundle : "default");
            if (!Peers.Has(from) && Peers.Count < MAX_PEERS)
                Peers[from] = new GDict { { "name", who != "" ? who : "PLAYER" }, { "bundle", b }, { "pk", pk }, { "seen", clock.TicksMs } };
            // ("pk" and "rt2": this leader signs what it says in the group's room, see _group_send)
            GDict shared = game.ProfileToShare();
            var msg = new GDict
            {
                { "t", "gin" }, { "from", MyId }, { "name", GV.Str(shared.Get("name", "")) }, { "bundle", GV.Str(shared.Get("bundle", "")) },
                { "sec", sec }, { "rt", CodeTag(key, "gin" + sec + MyId) }, { "pk", PkPem }, { "rt2", CodeTag(key, "gin2" + sec + MyId + PkPem) },
            };
            PublishJson(ROOT + "/u/" + from, msg);
            GroupChanged?.Invoke();
            return msg;
        }

        /// cloud.gd _code_pending: a valid code ask while JOIN BY CODE is off: the leader is asked (code_asked; one waiting
        /// ask per joiner, at most CODE_ASKS_MIN new ones a minute, the rest dropped silently) and the joiner told to wait
        /// ("gwait", tagged with the code's key: only the code's holder can say it).
        internal GDict CodePending(string from, GDict d, byte[] key)
        {
            long now = clock.TicksMs;
            if (!CodeAsks.Has(from))
            {
                CodeAskTimes = CodeAskTimes.FindAll(t => now - GV.Int(t) < 60000);
                if (CodeAskTimes.Count >= CODE_ASKS_MIN)
                    return new GDict();
                CodeAskTimes.Add(now);
                string who = d.Get("name") is string name && game != null ? game.CleanName(name) : "";
                var ask = new GDict { { "name", who != "" ? who : "PLAYER" }, { "t", now }, { "d", d.Duplicate() } };
                CodeAsks[from] = ask;
                CodeAsked?.Invoke(from, GV.Str(ask["name"]));
            }
            var msg = new GDict { { "t", "gwait" }, { "from", MyId }, { "rt", CodeTag(key, "gwait" + MyId) } };
            PublishJson(ROOT + "/u/" + from, msg);
            return msg;
        }

        /// cloud.gd answer_code_ask: the leader's answer to a waiting code ask: ACCEPT lets the player in as JOIN BY CODE
        /// would (the same checks again), DECLINE (or no answer in time) tells them no ("gno" {"no": true}).
        public GDict AnswerCodeAsk(string from, bool yes)
        {
            if (!CodeAsks.Has(from))
                return new GDict();
            GDict a = CodeAsks.Get(from) as GDict ?? new GDict();
            CodeAsks.Erase(from);
            if (yes && game != null && !game.IsBlocked(from))
            {
                GDict letIn = OnCodeAsk(a.Get("d") as GDict ?? new GDict(), true);
                if (!letIn.IsEmpty())
                    return letIn;
                // ACCEPT cannot go through any more (this phone went into a match, a room or a search
                // meanwhile): the joiner hears "no" now instead of waiting out its time, and the caller
                // gets the "gno" back (the lobby tells the leader).
            }
            if (GroupCode() == "")
                return new GDict();
            var no = new GDict { { "t", "gno" }, { "from", MyId }, { "no", true }, { "rt", CodeTag(CodeKey(GroupCode()), "gno" + MyId) } };
            PublishJson(ROOT + "/u/" + from, no);
            return no;
        }

        /// cloud.gd _on_code_answer: the joiner: the leader's "gin" (the group's keys, wrapped for this phone), "gno" (full,
        /// or "no": the leader said no) or "gwait" (the leader was asked: JOIN BY CODE is off there), all tagged with the
        /// code's key; a "gin" from a leader this phone blocked is refused.
        internal void OnCodeAnswer(string from, GDict d)
        {
            if (!(CodeState == "asking" || CodeState == "waiting") || Cjoin.IsEmpty() || !(d.Get("rt") is string rt))
                return;
            byte[] key = Cjoin.Get("key") as byte[] ?? Array.Empty<byte>();
            string t = GV.Str(d.Get("t", ""));
            if (t == "gwait")
            {
                if (CodeState == "asking" && GCrypto.ConstantTimeCompare(GStr.Utf8(CodeTag(key, "gwait" + from)), GStr.Utf8(rt)))
                {
                    CodeState = "waiting";
                    Cjoin["t"] = clock.TicksMs;
                    Cjoin["ask_t"] = CODE_ASK_S;     // [C#] (the leader is there: his own pace from now on, _tick_code)
                    GroupChanged?.Invoke();
                }
                return;
            }
            if (t == "gno")
            {
                if (GCrypto.ConstantTimeCompare(GStr.Utf8(CodeTag(key, "gno" + from)), GStr.Utf8(rt)))
                {
                    Cjoin = new GDict();
                    CodeState = d.Get("no") is bool no && no ? "said_no" : "full";
                    GroupChanged?.Invoke();
                }
                return;
            }
            string secText = d.Get("sec") is string st ? st : "";
            if (secText == "" || GStr.Length(secText) > 1024
                || !GCrypto.ConstantTimeCompare(GStr.Utf8(CodeTag(key, "gin" + secText + from)), GStr.Utf8(rt)))
                return;
            if (game != null && game.IsBlocked(from))
            {
                Cjoin = new GDict();
                CodeState = "blocked";           // never into the group of a leader this player blocked
                GroupChanged?.Invoke();
                return;
            }
            byte[] sec = Key == null ? Array.Empty<byte>() : GCrypto.Decrypt(Key, GStr.FromBase64(secText));
            if (InGroup() || InRoom() || InSession || SessionMulti || sec.Length != 81 || !(sec[80] == 1 || sec[80] == 2 || sec[80] == 4))
            {
                Cjoin = new GDict();
                CodeState = "failed";            // the leader's answer cannot be taken here: COULD NOT JOIN
                GroupChanged?.Invoke();
                return;
            }
            string code = GV.Str(Cjoin.Get("code", ""));
            Cjoin = new GDict();
            CodeState = "in";
            SeekStop();
            MmStop();
            SearchNeeded = 0;
            SearchFound = 0;
            if (!Group.IsEmpty())
                GroupClose(false);               // (a group of one this phone led, an invite still out)
            string who = d.Get("name") is string name && game != null ? game.CleanName(name) : "";
            string b = SaveTables.BundleInfoId(d.Get("bundle") is string bundle ? bundle : "default");
            string gid = GStr.HexEncode(Slice(sec, 0, 16));
            // The leader's key, when its answer says it signs its messages in the group's room.
            string lpk = d.Get("pk") is string pk && d.Get("rt2") is string ? pk : "";
            if (lpk != "" && (GStr.Length(lpk) > 1200 || from != GStr.Left(GStr.Sha256Text(lpk), 32)
                || !GCrypto.ConstantTimeCompare(GStr.Utf8(CodeTag(key, "gin2" + secText + from + lpk)), GStr.Utf8((string)d["rt2"]))))
                lpk = "";
            long now = clock.TicksMs;
            Grp = new GDict
            {
                { "gid", gid }, { "aes", Slice(sec, 16, 48) }, { "mac", Slice(sec, 48, 80) }, { "seq", GroupSeq0() }, { "their", new GDict() },
                { "seen", new GDict() }, { "invited", new GDict() },
                { "leader_ms", now }, { "join_ms", now }, { "joining", true }, { "manual", false }, { "lpk", lpk },
            };
            GrpBeatT = GROUP_BEAT_S;             // (_grp.beat_t, _grp.join_t: the Cloud's fields, Cloud.cs)
            GrpJoinT = 0.0;
            Group = new GDict
            {
                { "gid", gid }, { "leader", from },
                { "members", new List<object> { new GDict
                    {
                        { "id", from }, { "name", who != "" ? who : "PLAYER" }, { "bundle", b }, { "team", 0L }, { "slot", 0L },
                    } } },
                { "status", "joining" }, { "mode", "lonewolf" }, { "size", (long)sec[80] }, { "code", code },
            };
            Subscribe(ROOT + "/g/" + gid);
            GroupChanged?.Invoke();
        }

        /// cloud.gd group_duel: the leader of a group of exactly two plays the other member 1 vs 1 (START with SOLO): a
        /// plain duel challenge (invite) carrying "gd", the group's tag (group_duel_tag), so the member's phone takes it at
        /// once from its leader and from nobody else (_on_inbox). The match and its results are the usual 1 vs 1's; the
        /// group stays (its room beats on meanwhile). "" when it went out, else the notice to show.
        public string GroupDuel()
        {
            if (!InGroup() || GroupList().Count != 2 || InRoom())
                return "A DUEL NEEDS A GROUP OF TWO";
            if (GV.Str(Group.Get("leader", "")) != MyId)
                return "ONLY THE LEADER CAN START";
            if (InSession || SessionMulti || !Outgoing.IsEmpty())
                return "A MATCH IS ALREADY STARTING";
            if (!Connected)
                return "OFFLINE: THE MATCH NEEDS THE INTERNET";
            GDict other = new GDict();
            foreach (object o in GroupList())
            {
                if (o is GDict m && GV.Str(m.Get("id", "")) != MyId)
                    other = m;
            }
            string oid = GV.Str(other.Get("id", ""));
            if ((game != null && game.IsBlocked(oid)) || !Invite(oid, new GDict { { "gd", GroupDuelTag(MyId) } }))
                return GStr.Format("%s CANNOT BE REACHED RIGHT NOW", GV.Str(other.Get("name", "THE OTHER PLAYER")));
            return "";
        }

        /// cloud.gd group_duel_tag: the group's tag over a duel from `sender` (HMAC with the group's MAC key: only members
        /// can make it).
        public string GroupDuelTag(string sender)
        {
            if (Grp.IsEmpty())
                return "";
            return GStr.HexEncode(GCrypto.HmacDigest(HashType.Sha256, Grp.Get("mac") as byte[] ?? Array.Empty<byte>(),
                GStr.Utf8("gduel" + GV.Str(Grp.Get("gid", "")) + sender)));
        }

        /// PackedByteArray.decode_u32(at): four bytes, little-endian.
        static uint DecodeU32(byte[] b, int at) =>
            (uint)(b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24));
    }
}
