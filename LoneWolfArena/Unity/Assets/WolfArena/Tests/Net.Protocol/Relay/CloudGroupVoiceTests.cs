// Relay lane, STEP 3d: the voice of the lobby's groups and custom rooms, Cloud.GroupVoice.cs (scripts/cloud.gd 4917-5320
// at the pin 19eeff1), held to Godot's own answers (Goldens/Relay/voice.txt, make_voice.gd) kind by kind: gv_text; the
// tags (_gv_tag, and _gv_tag_ok on what came through _seal and _unseal); _vk_seal (sealed from the IV of Godot's packet:
// Godot's packet byte for byte) and _vk_open (Godot's packets and packets made wrong); who counts as GROUP in each state
// (voice_mate, voice_mates, team_line_mates, _vk_mate_ids, _vk_channel, voice_group_ready); what send_group_voice
// publishes; what _on_group_voice hears and keeps (and _vk_on through it); the messages of _vk_sync; the key _gvk_pk
// picks; when _gvk_tick gives its keys and to whom, and what _on_gvk takes; what _sync_group_voice listens to.
// How the C# reads what make_voice.gd's recording Cloud kept (it replaced _publish, _subscribe, _unsubscribe and
// _group_send; a C# Cloud is sealed): the phone's relay link is open, so what it publishes and subscribes waits in OutQ
// and is read back here, sealed packets opened with the group's keys (their IVs are random: Godot's and the C#'s say the
// same, they are not the same bytes). _group_send is social's (a stand-in that sends nothing on this branch): what
// _gvk_tick sent is read from what it keeps, _grp.vt (when its last "gvk" went) and _grp.vw (the wraps a "gvk" carries
// for the group's members), each wrap opened with its member's golden private key as make_voice.gd checks it.
// Not held here yet, and why: _on_group_voice and _on_gvk charge social's _bucket (Cloud.Lobby.cs, its STEP 2a; the
// answer P3: no copy here, so it throws NotImplementedException on this branch): a case that reaches it waits, and the
// test says which once every other case passed (Assert.Ignore). They all run by themselves once social is merged.
// [Category("Golden")]: what a group's phones exchange, Godot phones and Unity phones alike: core's IL2CPP golden runner
// runs these on the phone (PLAN 3.6).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Relay
{
    [Category("Golden")]
    public class CloudGroupVoiceTests
    {
        /// make_voice.gd's _id("group"): the group of every case.
        internal static readonly string Gid = Id("group");

        FakeClock clock;
        MemoryFileStore files;
        RecordingLog log;

        [SetUp]
        public void Fresh()
        {
            clock = new FakeClock { TicksUs = 100_000_000 };      // (make_voice.gd ran past its first second: "stalled")
            files = new MemoryFileStore();
            log = new RecordingLog();
            Services.Reset();
            CarryOver.ResetForTests();
            NetVoice.ResetForTests();
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            NetVoice.ResetForTests();
        }

        // ---------------------------------------------------------------- make_voice.gd's helpers

        /// _id: a player id from a readable seed.
        static string Id(string seed) => GStr.Left(GStr.Sha256Text(seed), 32);

        /// _bytes: n bytes of a fixed pattern.
        static byte[] Bytes(int n, int seed)
        {
            var b = new byte[n];
            for (int i = 0; i < n; i++)
                b[i] = (byte)((i * 37 + seed * 101 + 7) % 256);
            return b;
        }

        /// _m: a group member.
        static GDict M(string id, long team) =>
            new GDict { ["id"] = id, ["name"] = GStr.Left(id, 6).ToUpperInvariant(), ["team"] = team };

        /// _keys[n - 1]: golden test key n's public PEM (save_to_string(true)) and its id.
        static string Pem(int n) => RelayGolden.Key(n).SaveToString(true);

        static string KeyId(int n) => Id0(Pem(n));

        static string Id0(string pem) => GStr.Left(GStr.Sha256Text(pem), 32);

        static string Hex(byte[] b) => RelayGolden.HexOf(b ?? new byte[0]);

        static byte[] Part(byte[] b, int at, int size)
        {
            var part = new byte[size];
            Buffer.BlockCopy(b, at, part, 0, size);
            return part;
        }

        static byte[] Cat(byte[] a, byte[] b)
        {
            var all = new byte[a.Length + b.Length];
            Buffer.BlockCopy(a, 0, all, 0, a.Length);
            Buffer.BlockCopy(b, 0, all, a.Length, b.Length);
            return all;
        }

        static string B(bool v) => v ? "true" : "false";

        static string Num(long v) => v.ToString(CultureInfo.InvariantCulture);

        /// A field of `;`- or `,`-separated values ("" none).
        static string[] Items(GoldenLine c, string field, char sep)
        {
            string v = c.Get(field);
            Assert.That(v, Is.Not.Null, c + " has no " + field);
            return v == "" ? new string[0] : v.Split(sep);
        }

        /// A *_hex JSON field as make_voice.gd had the value (_hexed: bytes written "hex:<hex>" come back as bytes;
        /// numbers as Godot's JSON reads them, floats).
        static object Json(GoldenLine c, string field) => Unhex(GodotJson.ParseString(RelayGolden.TextOf(c, field)));

        static object Unhex(object v)
        {
            switch (v)
            {
                case string s when s.StartsWith("hex:", StringComparison.Ordinal):
                    return RelayGolden.Hex(s.Substring(4));
                case GDict d:
                    var copy = new GDict();
                    foreach (string k in d.Keys())
                        copy[k] = Unhex(d[k]);
                    return copy;
                case List<object> a:
                    var list = new List<object>();
                    foreach (object x in a)
                        list.Add(Unhex(x));
                    return list;
                default:
                    return v;
            }
        }

        /// _phone: a Cloud with my_id set, its relay link open (what it publishes and subscribes waits in OutQ: make_voice.gd's
        /// recording Cloud kept it).
        Cloud Phone(string me, GameState game = null)
        {
            var c = new Cloud(null, clock, files, game, null, log) { MyId = me };
            c.Ws = new FakeWebSocketPeer { State = WsState.Open };
            return c;
        }

        /// _state_phone: a phone in the state `s` (connected, group, grp, vi, in_session, room, opponent, session_team,
        /// multi, roster, left, vk ("now-<ms>" in vk.asked: that long before now), vkeys, vpks, peers, directory,
        /// pingreq_ms).
        Cloud StatePhone(string me, GDict s, GameState game = null)
        {
            Cloud c = Phone(me, game);
            c.Connected = GV.Truthy(s.Get("connected", false));
            c.Group = Dict(s, "group");
            c.Grp = Dict(s, "grp");
            if (s.Has("vi"))
                c.Grp["vi"] = s["vi"];
            c.InSession = GV.Truthy(s.Get("in_session", false));
            c.Room = GV.Str(s.Get("room", ""));
            c.Opponent = Dict(s, "opponent");
            c.SessionTeam = Dict(s, "session_team");
            c.SessionMulti = GV.Truthy(s.Get("multi", false));
            c.SessionRoster = (List<object>)s.Get("roster", new List<object>());
            if (s.Has("left"))
                c.Multi = new GDict { ["left"] = s["left"] };
            if (s.Has("vk"))
            {
                var vk = (GDict)s["vk"];
                if (vk.Get("asked") is string asked)
                    vk["asked"] = clock.TicksMs - long.Parse(asked.Substring(4), CultureInfo.InvariantCulture);
                c.Vk = vk;
            }
            c.Vkeys = Dict(s, "vkeys");
            c.Vpks = Dict(s, "vpks");
            c.Peers = Dict(s, "peers");
            c.Directory = Dict(s, "directory");
            c.PingreqMs = GV.Int(s.Get("pingreq_ms", 0L));
            return c;
        }

        static GDict Dict(GDict s, string key) => (GDict)s.Get(key, new GDict());

        /// This phone's own key (golden key 1), as make_voice.gd gives it: _key and _pk_pem.
        static void Keyed(Cloud c)
        {
            c.Key = RelayGolden.Key(1);
            c.PkPem = Pem(1);
        }

        /// What the phone published (_publish), in order: topic and payload.
        static List<(string Topic, byte[] Payload)> Published(Cloud c)
        {
            var found = new List<(string, byte[])>();
            foreach (byte[] p in c.OutQ)
            {
                if ((p[0] & 0xF0) != 0x30)
                    continue;
                int o = 1;
                while ((p[o] & 0x80) != 0)
                    o++;
                o++;
                int n = (p[o] << 8) | p[o + 1];
                string topic = Encoding.UTF8.GetString(p, o + 2, n);
                found.Add((topic, Part(p, o + 2 + n, p.Length - o - 2 - n)));
            }
            return found;
        }

        /// What it subscribed and unsubscribed, in order: "sub:<topic>", "unsub:<topic>".
        static List<string> Subscriptions(Cloud c)
        {
            var subs = new List<string>();
            foreach (byte[] p in c.OutQ)
            {
                if (p[0] == 0x82)
                    subs.Add("sub:" + RelayLimits.TopicOf(p));
                else if (p[0] == 0xA2)
                    subs.Add("unsub:" + RelayLimits.TopicOf(p));
            }
            return subs;
        }

        /// _vk_plain: the frame a _vk_seal packet holds (its HMAC checked), or [255] when it does not open.
        static byte[] VkPlain(byte[] packet, byte[] aes, byte[] mac, string from)
        {
            if (packet.Length < 64 || (packet.Length - 48) % 16 != 0)
                return new byte[] { 255 };
            byte[] body = Part(packet, 0, packet.Length - 32);
            if (Hex(GCrypto.HmacDigest(HashType.Sha256, mac, Cat(GStr.Utf8(from), body))) != Hex(Part(packet, packet.Length - 32, 32)))
                return new byte[] { 255 };
            var ctx = new AesContext();
            ctx.Start(AesContext.Mode.CbcDecrypt, aes, Part(body, 0, 16));
            byte[] plain = ctx.Update(Part(body, 16, body.Length - 16));
            ctx.Finish();
            int pad = plain[plain.Length - 1];
            return pad > plain.Length ? new byte[] { 255 } : Part(plain, 0, plain.Length - pad);
        }

        /// A phone in a lobby group of two on a live relay (send's "all" case: make_voice.gd's base), its link open:
        /// NetVoiceTests' microphone sends through it.
        internal static Cloud GroupPhone(FakeClock clock, MemoryFileStore files, GameState g, RecordingLog log)
        {
            var c = new Cloud(null, clock, files, g, null, log) { MyId = Id("me") };
            c.Ws = new FakeWebSocketPeer { State = WsState.Open };
            c.Connected = true;
            c.Group = new GDict { ["members"] = new List<object> { M(Id("me"), -1), M(Id("alpha"), -1) } };
            c.Grp = new GDict { ["gid"] = Gid, ["aes"] = Bytes(32, 51), ["mac"] = Bytes(32, 53), ["seq"] = 4L };
            return c;
        }

        /// Godot's _bucket is social's: a case that reaches it waits for social's merge (its name kept); the others
        /// must all have passed.
        static void SaySomeWait(List<string> failures, List<string> waiting, int cases)
        {
            Assert.That(failures, Is.Empty);
            if (waiting.Count > 0)
            {
                Assert.Ignore(Num(waiting.Count) + " of " + Num(cases) + " cases reach _bucket, the social lane's (Cloud.Lobby.cs, "
                              + "its STEP 2a: not merged on this branch); the other " + Num(cases - waiting.Count)
                              + " are Godot's. Waiting: " + string.Join(", ", waiting));
            }
        }

        // ---------------------------------------------------------------- who sent it: gv_text, the tags

        [Test]
        public void GvTextIsGodots()
        {
            foreach (GoldenLine c in RelayGolden.VoiceCases("gv_text"))
            {
                Assert.That(c.Get("gid"), Is.EqualTo(Gid), "make_voice.gd's _id(\"group\")");
                string text = Cloud.GvText(c.Get("gid"), c.Get("from"), RelayGolden.Long(c, "n"), (GDict)Json(c, "d_hex"),
                    RelayGolden.Bool(c, "parsed"));
                Assert.That(text, Is.EqualTo(RelayGolden.TextOf(c, "text_hex")), c.ToString());
            }
        }

        [Test]
        public void GvTagPutsGodotsTags()
        {
            foreach (GoldenLine c in RelayGolden.VoiceCases("gv_tag"))
            {
                Cloud phone = Phone(c.Get("me"));
                var vo = new GDict();
                foreach (string pair in Items(c, "vo", ','))
                {
                    string[] two = pair.Split(':');
                    vo[two[0]] = RelayGolden.Hex(two[1]);
                }
                phone.Grp = new GDict { ["gid"] = c.Get("gid"), ["vo"] = vo };
                var d = (GDict)Json(c, "d_hex");
                phone.GvTag(d, RelayGolden.Long(c, "n"));
                Assert.That(GV.Str(d.Get("gt", "")), Is.EqualTo(c.Get("gt")), c.ToString());
            }
        }

        [Test]
        public void GvTagOkIsGodotsOnWhatCameThroughTheSeal()
        {
            foreach (GoldenLine c in RelayGolden.VoiceCases("tag_ok"))
            {
                Cloud phone = Phone(c.Get("me"));
                phone.Grp = new GDict { ["gid"] = c.Get("gid") };
                bool ok = phone.GvTagOk((GDict)Json(c, "d_hex"), c.Get("from"), RelayGolden.Long(c, "n"), RelayGolden.Hex(c.Get("key")));
                Assert.That(ok, Is.EqualTo(RelayGolden.Bool(c, "out")), c.ToString());
            }
        }

        // ---------------------------------------------------------------- the GROUP keys' packets

        [Test]
        public void VkSealGivesGodotsPacketFromItsIvAndAnotherPhoneOpensIt()
        {
            foreach (GoldenLine c in RelayGolden.VoiceCases("vk_seal"))
            {
                byte[] aes = RelayGolden.Hex(c.Get("aes")), mac = RelayGolden.Hex(c.Get("mac")), frame = RelayGolden.Hex(c.Get("frame"));
                byte[] packet = GStr.FromBase64(c.Get("packet"));
                Cloud phone = Phone(c.Get("me"));
                phone.Vk = new GDict { ["aes"] = aes, ["mac"] = mac };
                Assert.That(Hex(phone.VkSeal(frame, Part(packet, 0, 16))), Is.EqualTo(Hex(packet)), c + ": Godot's packet from its IV");
                Cloud other = Phone(Id("other"));
                other.Grp = new GDict { ["gid"] = Gid };
                other.Vkeys = new GDict { [c.Get("me")] = new GDict { ["aes"] = aes, ["mac"] = mac, ["ch"] = "g:" + Gid } };
                Assert.That(Hex(other.VkOpen(c.Get("packet"), c.Get("me"))), Is.EqualTo(c.Get("opened")), c + ": another phone opens it");
                byte[] own = phone.VkSeal(frame);
                Assert.That(Hex(other.VkOpen(GStr.Base64(own), c.Get("me"))), Is.EqualTo(c.Get("opened")), c + ": and the game's own (its IV random)");
                Assert.That(Hex(VkPlain(own, aes, mac, c.Get("me"))), Is.EqualTo(Hex(frame)), c + ": as make_voice.gd opens one");
            }
        }

        [Test]
        public void VkOpenTakesWhatGodotTakes()
        {
            foreach (GoldenLine c in RelayGolden.VoiceCases("vk_open"))
            {
                Cloud phone = Phone(c.Get("me"));
                phone.Grp = new GDict { ["gid"] = Gid };
                if (c.Get("ch") != "")
                {
                    phone.Vkeys = new GDict
                    {
                        [c.Get("from")] = new GDict { ["aes"] = RelayGolden.Hex(c.Get("aes")), ["mac"] = RelayGolden.Hex(c.Get("mac")), ["ch"] = c.Get("ch") },
                    };
                }
                Assert.That(Hex(phone.VkOpen(Json(c, "a_hex"), c.Get("from"))), Is.EqualTo(c.Get("out")), c.ToString());
            }
        }

        // ---------------------------------------------------------------- who counts as GROUP

        [Test]
        public void WhoCountsAsGroupIsGodotsInEveryState()
        {
            var failures = new List<string>();
            foreach (GoldenLine c in RelayGolden.VoiceCases("mates"))
            {
                string name = c.Get("name");
                Cloud phone = StatePhone(c.Get("me"), (GDict)Json(c, "state_hex"));
                int asked = 0;
                foreach (KeyValuePair<string, string> f in c.Fields)
                {
                    if (!f.Key.StartsWith("mate_", StringComparison.Ordinal))
                        continue;
                    asked++;
                    if (B(phone.VoiceMate(f.Key.Substring(5))) != f.Value)
                        failures.Add(name + ": voice_mate(" + f.Key.Substring(5) + ") is not " + f.Value);
                }
                Assert.That(asked, Is.EqualTo(5), name + ": me, three others and a stranger");
                (long mates, long takers) = phone.TeamLineMates();
                string got = Num(phone.VoiceMates()) + " " + Num(mates) + ":" + Num(takers) + " " + string.Join(",", phone.VkMateIds()) + " "
                             + phone.VkChannel() + " " + B(phone.VoiceGroupReady());
                string want = c.Get("voice_mates") + " " + c.Get("team") + " " + c.Get("ids") + " " + c.Get("ch") + " " + c.Get("ready");
                if (got != want)
                    failures.Add(name + ": voice_mates team ids ch ready \"" + got + "\", Godot's \"" + want + "\"");
            }
            Assert.That(failures, Is.Empty);
        }

        // ---------------------------------------------------------------- send_group_voice

        [Test]
        public void SendGroupVoicePublishesWhatGodotPublishes()
        {
            string me = Id("me");
            foreach (GoldenLine c in RelayGolden.VoiceCases("send"))
            {
                var s = (GDict)Json(c, "state_hex");
                Cloud phone = StatePhone(me, s);
                var grp = (GDict)s["grp"];
                byte[] aes = (byte[])grp["aes"], mac = (byte[])grp["mac"];
                byte[] frame = RelayGolden.Hex(c.Get("frame"));
                bool ret = phone.SendGroupVoice(frame, RelayGolden.Bool(c, "group_only"));
                Assert.That(B(ret) + " " + Num(GV.Int(phone.Grp.Get("seq", -1L))) + " " + Num(phone.RelayStallDrops),
                    Is.EqualTo(c.Get("ret") + " " + c.Get("seq") + " " + c.Get("drops")), c + ": ret, seq after, drops");
                List<(string Topic, byte[] Payload)> sent = Published(phone);
                string[] want = Items(c, "sent", ';');
                string[] opened = Items(c, "opened_hex", ';');
                Assert.That(sent, Has.Count.EqualTo(want.Length), c + ": what it publishes");
                for (int i = 0; i < want.Length; i++)
                {
                    int bar = want[i].IndexOf('|');
                    Assert.That(sent[i].Topic, Is.EqualTo(want[i].Substring(0, bar)), c + ": the topic");
                    var godots = (GDict)GodotJson.ParseString(Encoding.UTF8.GetString(RelayGolden.Hex(opened[i])));
                    Assert.That(GodotJson.Stringify(phone.Unseal(GStr.FromBase64(want[i].Substring(bar + 1)), aes, mac)),
                        Is.EqualTo(GodotJson.Stringify(godots)), c + ": Godot's packet opens here to what Godot opened");
                    GDict mine = phone.Unseal(sent[i].Payload, aes, mac);
                    Assert.That(mine.IsEmpty(), Is.False, c + ": its packet opens with the group's keys");
                    if (mine.Has("s") || godots.Has("s"))
                    {
                        // (_same_send: a GROUP frame is sealed under a random IV; both open to the frame with this phone's GROUP key)
                        var vk = (GDict)s["vk"];
                        foreach (GDict d in new[] { mine, godots })
                        {
                            Assert.That(Hex(VkPlain(GStr.FromBase64(GV.Str(d.Get("s", ""))), (byte[])vk["aes"], (byte[])vk["mac"], me)),
                                Is.EqualTo(Hex(frame)), c + ": its \"s\" holds the frame");
                            d.Erase("s");
                            d.Erase("gt");
                        }
                    }
                    Assert.That(GodotJson.Stringify(mine), Is.EqualTo(GodotJson.Stringify(godots)), c + ": what it says");
                }
            }
        }

        // ---------------------------------------------------------------- _on_group_voice (and _vk_on through it)

        [Test]
        public void OnGroupVoiceHearsAndKeepsWhatGodotDoes()
        {
            string me = KeyId(1);
            var failures = new List<string>();
            var waiting = new List<string>();
            List<GoldenLine> cases = RelayGolden.VoiceCases("recv");
            foreach (GoldenLine c in cases)
            {
                string name = c.Get("name");
                Assert.That(c.Get("me"), Is.EqualTo(me), name + ": golden key 1's id");
                Cloud phone = StatePhone(me, (GDict)Json(c, "state_hex"));
                Keyed(phone);
                var heard = new List<string>();
                phone.VoiceFrom += (f, id, mate) => heard.Add(Hex(f) + "|" + id + "|" + B(mate));
                bool waits = false;
                foreach (string packet in Items(c, "packets", ';'))
                {
                    try
                    {
                        phone.OnGroupVoice(GStr.FromBase64(packet));
                    }
                    catch (NotImplementedException)
                    {
                        waits = true;
                        break;
                    }
                }
                if (waits)
                {
                    waiting.Add(name);
                    continue;
                }
                var vpks = new List<string>();
                foreach (string id in phone.Vpks.Keys())
                {
                    if (id != "ch")
                        vpks.Add(id);
                }
                var vkeys = new GDict();
                foreach (string id in phone.Vkeys.Keys())
                {
                    var e = (GDict)phone.Vkeys[id];
                    vkeys[id] = new GDict
                    {
                        ["aes"] = Hex(e.Get("aes") as byte[]), ["mac"] = Hex(e.Get("mac") as byte[]), ["ch"] = GV.Str(e.Get("ch", "")),
                        ["v2"] = GV.Truthy(e.Get("v2", false)),
                    };
                }
                var kinds = new List<string>();
                foreach ((string _, byte[] payload) in Published(phone))
                    kinds.Add(GV.Str(phone.Unseal(payload, phone.Grp.Get("aes") as byte[], phone.Grp.Get("mac") as byte[]).Get("k", "?")));
                string got = string.Join(";", heard) + " / " + GodotJson.Stringify(phone.Grp.Get("vtheir", new GDict())) + " / "
                             + string.Join(",", vpks) + " / " + GodotJson.Stringify(vkeys) + " / " + string.Join(",", kinds);
                string want = c.Get("heard") + " / " + RelayGolden.TextOf(c, "vtheir_hex") + " / " + c.Get("vpks") + " / "
                              + RelayGolden.TextOf(c, "vkeys_hex") + " / " + c.Get("sent_kinds");
                if (got != want)
                    failures.Add(name + ": heard / vtheir / vpks / vkeys / sent \"" + got + "\", Godot's \"" + want + "\"");
            }
            SaySomeWait(failures, waiting, cases.Count);
        }

        // ---------------------------------------------------------------- _vk_sync

        [Test]
        public void VkSyncSendsWhatGodotSends()
        {
            string me = KeyId(1);
            foreach (GoldenLine c in RelayGolden.VoiceCases("vk_sync"))
            {
                var s = (GDict)Json(c, "state_hex");
                Cloud phone = StatePhone(me, s);
                Keyed(phone);
                phone.VkSync();
                byte[] raw = phone.Vk.Get("raw", new byte[0]) as byte[];
                var grp = (GDict)s["grp"];
                var msgs = new List<object>();
                foreach ((string _, byte[] payload) in Published(phone))
                {
                    GDict m = phone.Unseal(payload, (byte[])grp["aes"], (byte[])grp["mac"]);
                    Assert.That(m.IsEmpty(), Is.False, c + ": every message opens");
                    if (m.Has("s"))
                    {
                        byte[] opened = new byte[0];
                        for (int n = 1; n <= 3; n++)
                        {
                            if (KeyId(n) == GV.Str(m.Get("to", "")))
                                opened = GCrypto.Decrypt(RelayGolden.Key(n), GStr.FromBase64(GV.Str(m["s"])));
                        }
                        m["s"] = opened.Length > 0 && Hex(opened) == Hex(raw) ? "opens to raw" : "does not open to raw";
                    }
                    if (m.Has("pk"))
                        m["pk"] = GV.Str(m["pk"]) == Pem(1) ? "mine" : "not mine";
                    msgs.Add(m);
                }
                Assert.That(GodotJson.Stringify(msgs), Is.EqualTo(RelayGolden.TextOf(c, "msgs_hex")), c + ": its messages");
                byte[] before = ((GDict)s.Get("vk", new GDict())).Get("raw", new byte[] { 1 }) as byte[];
                string rawSaid = Hex(raw) == Hex(before) ? "kept" : Num(raw.Length) + " new";
                Assert.That(rawSaid + " " + GV.Str(phone.Vk.Get("ch", "")) + " " + string.Join(",", ((GDict)phone.Vk.Get("given", new GDict())).Keys())
                            + " " + string.Join(",", ((GDict)phone.Vk.Get("mates", new GDict())).Keys()),
                    Is.EqualTo(c.Get("raw") + " " + c.Get("ch") + " " + c.Get("given") + " " + c.Get("mates")), c + ": raw ch given mates");
            }
        }

        // ---------------------------------------------------------------- _gvk_pk, _gvk_tick, _on_gvk

        [Test]
        public void GvkPkPicksTheKeyGodotPicks()
        {
            foreach (GoldenLine c in RelayGolden.VoiceCases("gvk_pk"))
            {
                Cloud phone = StatePhone(c.Get("me"), (GDict)Json(c, "state_hex"));
                Assert.That(phone.GvkPk(c.Get("id")), Is.EqualTo(RelayGolden.TextOf(c, "out")), c.ToString());
            }
        }

        [Test]
        public void GvkTickGivesItsKeysWhenGodotDoesAndToWhom()
        {
            string me = KeyId(1), s = KeyId(2), t = KeyId(3);
            foreach (GoldenLine c in RelayGolden.VoiceCases("gvk"))
            {
                var st = (GDict)Json(c, "state_hex");
                Cloud phone = StatePhone(me, st);
                if (!GV.Truthy(st.Get("no_key", false)))
                    Keyed(phone);
                var ticks = new List<string>();
                foreach (string tick in Items(c, "ticks", ','))
                {
                    if (tick == "join")
                    {
                        ((List<object>)phone.Group["members"]).Add(M(t, -1));
                        phone.Directory[t] = new GDict { ["pk"] = Pem(3) };
                        ticks.Add("join");
                        continue;
                    }
                    long now = long.Parse(tick.Substring(0, tick.IndexOf(':')), CultureInfo.InvariantCulture);
                    phone.GvkTick(now);
                    // Its "gvk" went (through social's _group_send) when it took this tick as its last one's time
                    // (_grp.vt), with the wraps it holds (_grp.vw) of the group's members, in the group's order.
                    bool sent = phone.Grp.Get("vt") is long vt && vt == now;
                    var ids = new List<string>();
                    if (sent)
                    {
                        var vw = (GDict)phone.Grp["vw"];
                        var vo = (GDict)phone.Grp["vo"];
                        foreach (object m in (List<object>)phone.Group["members"])
                        {
                            string id = GV.Str(((GDict)m)["id"]);
                            if (!vw.Has(id))
                                continue;
                            ids.Add(id);
                            byte[] opened = GCrypto.Decrypt(RelayGolden.Key(id == s ? 2 : 3), GStr.FromBase64(GV.Str(vw[id])));
                            Assert.That(Hex(opened), Is.EqualTo(Hex((byte[])vo[id])), c + ": the wrap to " + id + " opens to its key");
                        }
                    }
                    ticks.Add(Num(now) + ":" + B(sent) + ":" + string.Join("+", ids));
                }
                Assert.That(string.Join(",", ticks), Is.EqualTo(c.Get("ticks")), c.ToString());
                Assert.That(string.Join(",", ((GDict)phone.Grp.Get("vo", new GDict())).Keys()), Is.EqualTo(c.Get("vo_ids")), c + ": vo");
            }
        }

        [Test]
        public void OnGvkTakesWhatGodotTakes()
        {
            string me = KeyId(1);
            var failures = new List<string>();
            var waiting = new List<string>();
            List<GoldenLine> cases = RelayGolden.VoiceCases("on_gvk");
            foreach (GoldenLine c in cases)
            {
                string name = c.Get("name"), from = c.Get("from");
                Cloud phone = Phone(me);
                Keyed(phone);
                phone.Grp = (GDict)Json(c, "vi_before");
                try
                {
                    phone.OnGvk(from, new GDict { ["k"] = "gvk", ["w"] = Json(c, "w_hex") });
                }
                catch (NotImplementedException)
                {
                    waiting.Add(name);
                    continue;
                }
                string vi = Hex(((GDict)phone.Grp.Get("vi", new GDict())).Get(from, new byte[0]) as byte[]);
                string vwi = GV.Str(((GDict)phone.Grp.Get("vwi", new GDict())).Get(from, ""));
                if (vi != c.Get("vi") || vwi != c.Get("vwi"))
                    failures.Add(name + ": vi " + vi + " vwi " + vwi + ", Godot's vi " + c.Get("vi") + " vwi " + c.Get("vwi"));
            }
            SaySomeWait(failures, waiting, cases.Count);
        }

        // ---------------------------------------------------------------- _sync_group_voice

        [Test]
        public void SyncGroupVoiceListensWhereGodotListens()
        {
            foreach (GoldenLine c in RelayGolden.VoiceCases("sync"))
            {
                var s = (GDict)Json(c, "state_hex");
                var game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
                game.Settings["speaker_mode"] = GV.Int(s.Get("speaker", 1L));
                game.Settings["mic_mode"] = GV.Int(s.Get("mic", 0L));
                Cloud phone = StatePhone(Id("me"), s, game);
                phone.GvTopic = GV.Str(s.Get("gv_topic", ""));
                phone.SyncGroupVoice();
                Assert.That(phone.GvTopic + " " + string.Join(",", Subscriptions(phone)), Is.EqualTo(c.Get("topic") + " " + c.Get("subs")),
                    c + ": the topic after, and what it subscribed");
            }
        }

        // ---------------------------------------------------------------- the C# differences

        /// Where Godot's run stops with an error (a value of another type), the C# function returns there: what it did
        /// before stays done, nothing throws into Process.
        [Test]
        public void WhereGodotStopsWithAnErrorTheFunctionReturnsThere()
        {
            string a = Id("alpha");
            Cloud phone = GroupPhone(clock, files, null, log);
            var heard = new List<string>();
            phone.VoiceFrom += (f, id, mate) => heard.Add(id);
            byte[] aes = Bytes(32, 51), mac = Bytes(32, 53);
            Cloud sender = Phone(a);
            byte[] said = sender.Seal(new GDict { ["k"] = "gv", ["g"] = "yes", ["a"] = "AQAAAAE=" }, a, 7, aes, mac);
            phone.OnGroupVoice(said);
            Assert.That(heard, Is.Empty, "d.get(\"g\") == true of a String: Godot's error, nothing heard");
            Assert.That(GodotJson.Stringify(phone.Grp["vtheir"]), Is.EqualTo("{\"" + a + "\":7}"), "what it kept before stays kept");
            phone.Grp["vtheir"] = new List<object>();
            phone.OnGroupVoice(sender.Seal(new GDict { ["k"] = "gv", ["a"] = "AQAAAAE=" }, a, 8, aes, mac));
            Assert.That(heard, Is.Empty, "var seen: Dictionary = _grp.vtheir of another type: Godot's error, nothing heard");

            phone.Grp["vo"] = "not a dictionary";
            phone.GvkTick(clock.TicksMs);
            Assert.That(phone.Grp["vo"], Is.EqualTo("not a dictionary"), "_gvk_tick: (_grp.vo as Dictionary) of another type stops it");
            var d = new GDict { ["k"] = "gv" };
            phone.GvTag(d, 1);
            Assert.That(d.Has("gt"), Is.False, "_gv_tag: the same");

            phone.InSession = true;
            phone.SessionMulti = true;
            phone.SessionRoster = new List<object> { "not a member" };
            Assert.That(phone.VkMateIds(), Is.Empty, "a roster entry that is no Dictionary: Godot's error, no mates");
            Assert.That(phone.VoiceMate(a), Is.False);
            Assert.That(phone.VoiceMates(), Is.EqualTo(0));
        }

        /// THE OWNER CHANGE: in a match the GROUP keys would go to the match room (_room_send), and the voice to the
        /// match's channel: that traffic is not ported, so nothing is sent, the group's voice topic is not listened to
        /// (sync's in_session case) and NetVoice has no channel (its microphone stays off).
        [Test]
        public void InAMatchTheGroupKeysGoNowhere()
        {
            var game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            Cloud phone = GroupPhone(clock, files, game, log);
            var voice = new NetVoice(game, null, clock, log, null, () => phone);
            Assert.That(voice.Channel(), Is.EqualTo("group"), "out of a match: the group");
            Keyed(phone);
            phone.InSession = true;
            phone.Room = "ROOMX";
            phone.Opponent = new GDict { ["id"] = Id("alpha") };
            phone.SessionTeam = new GDict { ["coop"] = true };
            Assert.That(phone.VkChannel(), Is.EqualTo("m:ROOMX"));
            phone.VkOut(new GDict { ["k"] = "vp", ["pk"] = phone.PkPem });
            phone.VkSync();
            Assert.That(phone.OutQ, Is.Empty, "nothing goes to the match room");
            Assert.That(voice.Channel() + voice.Mates(), Is.EqualTo("0"), "in a match: Godot's \"match\", not ported: no channel");
        }
    }
}
