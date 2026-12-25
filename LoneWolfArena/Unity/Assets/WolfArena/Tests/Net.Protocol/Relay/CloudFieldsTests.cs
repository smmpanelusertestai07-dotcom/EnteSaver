// Relay lane, STEP 2a (PLAN 3.3): Cloud.cs declares EVERY signal, const, var and static var of the whole of
// scripts/cloud.gd, by the mirror naming rule (PLAN 2.9), with Godot's types and Godot's values, and nothing
// else: Goldens/Relay/cloud_fields.txt is what Godot 4.7.2 gives at the pin 19eeff1 (make_cloud_fields.gd).
// The social lane's partial files declare no field (CS0102 at the merge otherwise): what they use is here.
// Not [Category("Golden")]: it reads declarations by reflection, which says nothing about IL2CPP (and the
// player build may strip members no code uses); dotnet (twice, the second under de-DE) and EditMode run it.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;

namespace WolfArena.Net.Protocol.Tests.Relay
{
    public class CloudFieldsTests
    {
        const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance |
                                      BindingFlags.Static | BindingFlags.DeclaredOnly;

        /// The names the mirror rule does not give (Cloud.cs's header): the rule's name is a function's.
        static readonly Dictionary<string, string> Renamed = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["_code_topic"] = "codeTopic",     // CodeTopic: the static func code_topic(code)
            ["_pairs"] = "pairs",              // Pairs: the func pairs()
        };

        /// The cloud.gd vars that are no C# member, and why.
        static readonly Dictionary<string, string> NoMember = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["_crypto"] = "Crypto.new(): GCrypto's functions are static, there is no object to keep",
        };

        /// The vars whose C# type is not their Godot type's usual one: that type and the C# first value's text.
        static readonly Dictionary<string, (Type type, string value)> Retyped =
            new Dictionary<string, (Type type, string value)>(StringComparer.Ordinal)
            {
                ["_keygen"] = (typeof(Task), "null"),                           // the worker's task id (-1 none): its Task (null none)
                ["_keygen_out"] = (typeof(ConcurrentQueue<CryptoKey>), "[]"),   // the worker thread appends to it
                ["_rx"] = (typeof(List<byte>), "bytes:"),                       // a PackedByteArray that grows as frames come
                ["_peer_pings"] = (typeof(Dictionary<long, long>), "{}"),       // int keys (a GDict's keys are strings)
                ["restore"] = (typeof(IRestoreLink), "null"),                   // DeviceRestore.new(): App sets the IRestoreLink (RegisterNet)
                ["direct"] = (typeof(object), "null"),                          // NetDirect: not ported (the owner's change of 5 Dec 22:40)
            };

        /// Cloud's members that are not cloud.gd declarations: the services its constructor takes.
        static readonly string[] ServiceFields = { "net", "clock", "files", "game", "server", "log" };

        /// ... and the port's own fields (Cloud.cs "the port's own"), none public, and why each is there.
        static readonly Dictionary<string, string> PortFields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["GrpBeatT"] = "_grp.beat_t, counted down every frame in a group (_tick_group): a field, as a GDict value would box a double a frame",
            ["GrpJoinT"] = "_grp.join_t, counted down every frame while joining a group (_tick_group): a field, for the same reason",
            ["KeyUnreadable"] = "THE CARRY-OVER RULES (PLAN 2.5b): a key file that does not load is quarantined once a run, and no key is made over it",
            ["deferred"] = "call_deferred: Godot's message queue, run by Process",
            ["keySaveT"] = "a first run's key that could not be put on the disk is tried again when it runs out (Cloud.Identity.cs; gap_keep.txt)",
            ["randf"] = "Godot's global randf() (the connection's jitter): the system's random numbers until the foundation's Pcg32.Global is on this branch; tests set their own",
            ["linkPass"] = "the sign-in of the link being opened, made once a try (_connect): its request's headers and its CONNECT (gap_relay_door.txt)",
            ["NextSignIn"] = "the next try's sign-in, made by a worker in the wait before it: a relay that cannot be reached costs a match no stutter (SignInAhead; gap_relay_door.txt)",
            ["publishTap"] = "what _on_publish is handed, for the tests (Godot's tests replace the section's function; a C# class is sealed); null in the game",
            ["RoomTransport"] = "the match room's transport (the lan lane's Cloud.MatchRoom): lan.gd overrides _room_send and _leave_room, and a C# class is sealed; null for the online Cloud",
            ["AppsHeard"] = "MIXED APPS IN ONE GROUP (Cloud.Apps.cs, Unity only): what each sender said it is, the group, the leader's notice, the marker switch",
            ["cardAsk"] = "A FRIEND BY THE WHOLE ID (Cloud.Cards.cs, Unity only): the one player whose card is asked for, and what came of it",
            ["turnsAway"] = "DELETE MY DATA (Cloud.QuickMatch.cs, Unity only): challenges and requests are turned away while it waits for the relay",
            ["Ak"] = "TALK TO EVERYONE (Cloud.MatchTalk.All.cs, Unity only): this phone's ALL key in the match's talk room",
            ["Akeys"] = "TALK TO EVERYONE (Cloud.MatchTalk.All.cs, Unity only): the players' ALL keys given to this phone",
            ["akT"] = "TALK TO EVERYONE (Cloud.MatchTalk.All.cs, Unity only): the ALL key's timer",
            ["away"] = "THE HOST IN ANOTHER APP (Rooms/GroupAway.cs, Unity only): who of the group is away, and whether this phone was (gap_away.txt)",
            ["emoteOutMs"] = "EMOTES (Cloud.Emotes.cs, Unity only): when this phone's last one went into the match",
            ["groupEmoteOutMs"] = "EMOTES (Cloud.Emotes.cs, Unity only): when this phone's last one went to the team",
            ["notReadyIn"] = "READY (Cloud.Ready.cs, Unity only): the team this player says he is not ready in",
            ["readyPaused"] = "READY (Cloud.Ready.cs, Unity only): he is on another page of the lobby",
            ["bellOutMs"] = "READY (Cloud.Ready.cs, Unity only): when this phone last rang",
        };

        /// The port's own constants, none public, and why each is there.
        static readonly Dictionary<string, string> PortConsts = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["EMOTE_KIND"] = "EMOTES (Cloud.Emotes.cs, Unity only): the kind of the line that names an emote in a match",
            ["GROUP_EMOTE_KIND"] = "EMOTES (Cloud.Emotes.cs, Unity only): the kind of the line that names an emote in the lobby's team",
            ["EMOTE_RATE"] = "EMOTES (Cloud.Emotes.cs, Unity only): how many a second one player's bucket lets through",
            ["EMOTE_BURST"] = "EMOTES (Cloud.Emotes.cs, Unity only): how many that bucket holds",
            ["BELL_KIND"] = "READY (Cloud.Ready.cs, Unity only): the kind of the line that rings for a member",
            ["BELL_S"] = "READY (Cloud.Ready.cs, Unity only): one ring in so many seconds from a player",
            ["READY_SOON_S"] = "READY (Cloud.Ready.cs, Unity only): a change of one's own word goes out so soon",
            ["READY_RATE"] = "READY (Cloud.Ready.cs, Unity only): how many changes of a member a second the leader passes on at once",
            ["READY_BURST"] = "READY (Cloud.Ready.cs, Unity only): how many that bucket holds",
        };

        /// The port's own events (public, as the pages listen to them), and why each is there.
        static readonly Dictionary<string, string> PortEvents = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["EmoteFrom"] = "EMOTES (Cloud.Emotes.cs, Unity only): a player of this match makes one, or stops it",
            ["GroupEmoteFrom"] = "EMOTES (Cloud.Emotes.cs, Unity only): a member of the team makes one in the lobby",
            ["BellRung"] = "READY (Cloud.Ready.cs, Unity only): a member of the team rings for this player",
        };

        /// The mirror naming rule (PLAN 2.9): snake_case, a leading "_" dropped, to PascalCase; consts keep their name.
        internal static string Mirror(CloudDecl d)
        {
            if (d.Kind == "const")
                return d.Name;
            if (Renamed.TryGetValue(d.Name, out string renamed))
                return renamed;
            var sb = new StringBuilder();
            foreach (string part in d.Name.TrimStart('_').Split('_'))
            {
                if (part.Length > 0)
                    sb.Append(char.ToUpperInvariant(part[0])).Append(part, 1, part.Length - 1);
            }
            return sb.ToString();
        }

        static List<CloudDecl> Decls(params string[] kinds)
        {
            var list = new List<CloudDecl>();
            foreach (CloudDecl d in RelayGolden.CloudDecls())
            {
                if (Array.IndexOf(kinds, d.Kind) >= 0)
                    list.Add(d);
            }
            return list;
        }

        static void NoFailures(List<string> failures) =>
            Assert.That(failures, Is.Empty, failures.Count + " differences from cloud.gd:\n" + string.Join("\n", failures));

        // ---------------------------------------------------------------- the golden itself

        [Test]
        public void TheGoldenHasEveryDeclarationItsHeaderCounts()
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal) { ["signal"] = 0, ["const"] = 0, ["var"] = 0, ["static"] = 0 };
            foreach (CloudDecl d in RelayGolden.CloudDecls())
            {
                Assert.That(counts.ContainsKey(d.Kind), Is.True, d.ToString());
                counts[d.Kind]++;
            }
            // cloud.gd at the pin: 29 signals, 126 consts, 190 vars and 2 static vars (lines 1-540 and the 43 later).
            Assert.That(counts["signal"], Is.EqualTo(29));
            Assert.That(counts["const"], Is.EqualTo(126));
            Assert.That(counts["var"], Is.EqualTo(190));
            Assert.That(counts["static"], Is.EqualTo(2));
            int later = 0;
            foreach (CloudDecl d in RelayGolden.CloudDecls())
            {
                if (d.Line > 540)
                    later++;
            }
            Assert.That(later, Is.EqualTo(43), "the declarations after cloud.gd's line 540 (Cloud.cs's contract header lists them)");
        }

        // ---------------------------------------------------------------- signals

        [Test]
        public void EverySignalIsAPublicEventWithItsArguments()
        {
            var failures = new List<string>();
            foreach (CloudDecl d in Decls("signal"))
            {
                EventInfo e = typeof(Cloud).GetEvent(Mirror(d), Declared);
                if (e == null)
                {
                    failures.Add(d + ": no event " + Mirror(d));
                    continue;
                }
                var args = new List<Type>();
                foreach (string arg in d.Get("args").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string godotType = arg.Substring(arg.IndexOf(':') + 1);
                    Type t = ArgType(godotType);
                    if (t == null)
                        failures.Add(d + ": no C# type for the argument type " + godotType);
                    args.Add(t ?? typeof(void));
                }
                Type want = ActionOf(args);
                if (e.EventHandlerType != want)
                    failures.Add(d + ": " + e.Name + " is " + e.EventHandlerType + ", not " + want);
                if (!e.AddMethod.IsPublic)
                    failures.Add(d + ": " + e.Name + " is not public");
            }
            NoFailures(failures);
        }

        static Type ArgType(string godotType) => godotType switch
        {
            "String" => typeof(string),
            "bool" => typeof(bool),
            "int" => typeof(long),
            "float" => typeof(double),
            "Array" => typeof(List<object>),
            "PackedFloat32Array" => typeof(float[]),
            "PackedByteArray" => typeof(byte[]),
            "Vector3" => typeof(GVec3),
            _ => null,
        };

        static Type ActionOf(List<Type> args)
        {
            switch (args.Count)
            {
                case 0: return typeof(Action);
                case 1: return typeof(Action<>).MakeGenericType(args.ToArray());
                case 2: return typeof(Action<,>).MakeGenericType(args.ToArray());
                case 3: return typeof(Action<,,>).MakeGenericType(args.ToArray());
                case 4: return typeof(Action<,,,>).MakeGenericType(args.ToArray());
            }
            throw new ArgumentException("a signal with " + args.Count + " arguments");
        }

        // ---------------------------------------------------------------- consts

        [Test]
        public void EveryConstIsPublicWithGodotsValue()
        {
            var failures = new List<string>();
            foreach (CloudDecl d in Decls("const"))
            {
                FieldInfo f = typeof(Cloud).GetField(d.Name, Declared);
                if (f == null)
                {
                    failures.Add(d + ": no const " + d.Name);
                    continue;
                }
                if (!f.IsPublic || !f.IsStatic)
                    failures.Add(d + ": not public, or not static");
                string kind = ConstKind(f);
                string want = d.Type switch
                {
                    "int" => "const long",
                    "float" => "const double",
                    "String" => "const string",
                    "bool" => "const bool",
                    "Array" => "readonly IReadOnlyList<string>",
                    "Dictionary" => "readonly IReadOnlyDictionary",
                    _ => "(Godot type " + d.Type + ")",
                };
                if (kind != want)
                    failures.Add(d + ": " + kind + ", not " + want);
                object v = f.IsLiteral ? f.GetRawConstantValue() : f.GetValue(null);
                string text = Text(v);
                if (text != d.Value)
                    failures.Add(d + ": " + text + ", Godot " + d.Value);
            }
            NoFailures(failures);
        }

        /// How a const is declared: a C# const of a Godot scalar's type, or a static readonly list / map (Godot's
        /// const arrays and dictionaries are read-only: no code may change them).
        static string ConstKind(FieldInfo f)
        {
            if (f.IsLiteral)
                return "const " + (f.FieldType == typeof(long) ? "long" : f.FieldType == typeof(double) ? "double" :
                    f.FieldType == typeof(string) ? "string" : f.FieldType == typeof(bool) ? "bool" : f.FieldType.Name);
            if (!f.IsInitOnly)
                return "a static field that can change";
            if (f.FieldType == typeof(IReadOnlyList<string>))
                return "readonly IReadOnlyList<string>";
            if (f.FieldType.IsGenericType && f.FieldType.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>) &&
                f.FieldType.GetGenericArguments()[0] == typeof(string))
                return "readonly IReadOnlyDictionary";
            return "readonly " + f.FieldType;
        }

        // ---------------------------------------------------------------- vars and static vars

        [Test]
        public void EveryVarIsAMemberWithGodotsTypeAndFirstValue()
        {
            var cloud = new Cloud(null, null, null, null, null, null);
            var failures = new List<string>();
            foreach (CloudDecl d in Decls("var", "static"))
            {
                string name = Mirror(d);
                FieldInfo f = typeof(Cloud).GetField(name, Declared);
                PropertyInfo p = f == null ? typeof(Cloud).GetProperty(name, Declared) : null;
                if (NoMember.ContainsKey(d.Name))
                {
                    if (f != null || p != null)
                        failures.Add(d + ": " + name + " is declared, but " + NoMember[d.Name]);
                    continue;
                }
                if (f == null && p == null)
                {
                    failures.Add(d + ": no field or property " + name);
                    continue;
                }
                MethodInfo get = p?.GetMethod;
                Type type = f != null ? f.FieldType : p.PropertyType;
                Type want = VarType(d);
                if (type != want)
                    failures.Add(d + ": " + name + " is " + type + ", not " + want);
                bool isStatic = f != null ? f.IsStatic : get.IsStatic;
                if (isStatic != (d.Kind == "static"))
                    failures.Add(d + ": " + name + (isStatic ? " is static" : " is not static"));
                // A var other scripts may set (no "_") is public, as in Godot; a "_" one internal (the tests').
                bool open = f != null ? f.IsPublic : get.IsPublic;
                bool inner = f != null ? f.IsAssembly : get.IsAssembly;
                if (d.Name.StartsWith("_", StringComparison.Ordinal) ? !inner : !open)
                    failures.Add(d + ": " + name + (d.Name.StartsWith("_", StringComparison.Ordinal) ? " is not internal" : " is not public"));
                if (d.Get("getter") == "1")
                {
                    // friend_requests: a getter over the profile (Game.profile.friend_in), nothing kept in Cloud.
                    if (p == null || p.SetMethod != null)
                        failures.Add(d + ": " + name + " is not a property with only a getter");
                    continue;
                }
                object v = f != null ? f.GetValue(isStatic ? null : cloud) : p.GetValue(isStatic ? null : cloud);
                // A static var lives for the whole run, and _pk_rx is the cache key_text_ok fills at its first call
                // (cloud.gd 2941-2942, as KeyTextOk does): a test that ran before this one (any key text checked)
                // filled it, with exactly that regex. Its first value is still null (Godot's) while nothing did.
                if (d.Name == "_pk_rx" && v is Regex filled && filled.ToString() == Cloud.PK_PATTERN &&
                    filled.Options == RegexOptions.CultureInvariant)
                    continue;
                string text = Text(v);
                string wantText = Retyped.TryGetValue(d.Name, out var r) ? r.value : d.Value;
                if (text != wantText)
                    failures.Add(d + ": " + name + " starts as " + text + ", Godot " + d.Value +
                                 (wantText != d.Value ? " (here " + wantText + ")" : ""));
            }
            NoFailures(failures);
        }

        static Type VarType(CloudDecl d)
        {
            if (Retyped.TryGetValue(d.Name, out var r))
                return r.type;
            string t = d.Type == "Object" ? d.Get("class") : d.Type;
            switch (t)
            {
                case "int": return typeof(long);
                case "float": return typeof(double);
                case "String": return typeof(string);
                case "bool": return typeof(bool);
                case "Dictionary": return typeof(GDict);
                case "Array":
                    switch (d.Get("elem"))
                    {
                        case null: return typeof(List<object>);
                        case "PackedByteArray": return typeof(List<byte[]>);
                    }
                    break;
                case "PackedByteArray": return typeof(byte[]);
                case "WebSocketPeer": return typeof(IWebSocketPeer);
                case "CryptoKey": return typeof(CryptoKey);
                case "RegEx": return typeof(Regex);
            }
            return typeof(void);       // (no C# type for it: the type check reports the var)
        }

        // ---------------------------------------------------------------- nothing else

        [Test]
        public void CloudDeclaresNothingCloudGdDoesNot()
        {
            var expected = new HashSet<string>(StringComparer.Ordinal);
            foreach (CloudDecl d in RelayGolden.CloudDecls())
            {
                if (!NoMember.ContainsKey(d.Name))
                    expected.Add(Mirror(d));
            }
            var events = new HashSet<string>(StringComparer.Ordinal);
            var extra = new List<string>();
            foreach (EventInfo e in typeof(Cloud).GetEvents(Declared))
            {
                events.Add(e.Name);
                if (!expected.Contains(e.Name) && !PortEvents.ContainsKey(e.Name))
                    extra.Add("event " + e.Name);
            }
            foreach (FieldInfo f in typeof(Cloud).GetFields(Declared))
            {
                // (compiler-made: an auto-property's backing field "<X>k__BackingField", an event's field of its name)
                if (f.Name.StartsWith("<", StringComparison.Ordinal) || events.Contains(f.Name) ||
                    Array.IndexOf(ServiceFields, f.Name) >= 0 || PortFields.ContainsKey(f.Name) || PortConsts.ContainsKey(f.Name))
                    continue;
                if (!expected.Contains(f.Name))
                    extra.Add("field " + f.Name);
            }
            foreach (PropertyInfo p in typeof(Cloud).GetProperties(Declared))
            {
                if (!expected.Contains(p.Name))
                    extra.Add("property " + p.Name);
            }
            Assert.That(extra, Is.Empty, "Cloud declares what cloud.gd does not:\n" + string.Join("\n", extra));
            foreach (string s in ServiceFields)
            {
                FieldInfo f = typeof(Cloud).GetField(s, Declared);
                Assert.That(f != null && f.IsPrivate && f.IsInitOnly, Is.True, "the service field " + s);
            }
            foreach (KeyValuePair<string, string> p in PortFields)
            {
                FieldInfo f = typeof(Cloud).GetField(p.Key, Declared);
                Assert.That(f != null && !f.IsPublic && !f.IsStatic, Is.True, "the port's own field " + p.Key + " (" + p.Value + ")");
                Assert.That(expected.Contains(p.Key), Is.False, p.Key + " is a cloud.gd name now: it is no port field");
            }
            foreach (KeyValuePair<string, string> p in PortConsts)
            {
                FieldInfo f = typeof(Cloud).GetField(p.Key, Declared);
                Assert.That(f != null && !f.IsPublic && f.IsLiteral, Is.True, "the port's own constant " + p.Key + " (" + p.Value + ")");
                Assert.That(expected.Contains(p.Key), Is.False, p.Key + " is a cloud.gd name now: it is no constant of the port's own");
            }
            foreach (KeyValuePair<string, string> p in PortEvents)
            {
                Assert.That(events.Contains(p.Key), Is.True, "the port's own event " + p.Key + " (" + p.Value + ")");
                Assert.That(expected.Contains(p.Key), Is.False, p.Key + " is a cloud.gd name now: it is no event of the port's own");
            }
        }

        // ---------------------------------------------------------------- the contract

        [Test]
        public void TheContractsMembersAreCloudGdsVars()
        {
            var cloud = new Cloud(null, null, null, null, null, null);
            ICloudLink link = cloud;
            Assert.That(link.InSession(), Is.False);
            cloud.InSession = true;                      // in_session: a var in Godot, a call in ICloudLink
            Assert.That(link.InSession(), Is.True);
            cloud.MyId = "c0ffee";
            cloud.RoomTid = "t1";
            cloud.JoinState = "asking";
            cloud.SessionMulti = true;
            var group = new GDict { { "gid", "g" } };
            cloud.Group = group;
            Assert.That(link.MyId, Is.EqualTo("c0ffee"));
            Assert.That(link.RoomTid, Is.EqualTo("t1"));
            Assert.That(link.JoinState, Is.EqualTo("asking"));
            Assert.That(link.SessionMulti, Is.True);
            Assert.That(link.Group, Is.SameAs(group));
            Assert.That(cloud.Restore, Is.Null, "no IRestoreLink until App gives one (RegisterNet)");
        }

        // ---------------------------------------------------------------- values as Godot writes them

        /// A C# value as make_cloud_fields.gd writes a Godot value: JSON.stringify(v, "", false, true) (GodotJson),
        /// a byte array as bytes:<hex>, the read-only lists and maps of the consts as Godot's Array and Dictionary.
        static string Text(object v)
        {
            switch (v)
            {
                case null:
                    return "null";
                case byte[] bytes:
                    return "bytes:" + Hex(bytes);
                case List<byte> grown:
                    return "bytes:" + Hex(grown.ToArray());
                case ConcurrentQueue<CryptoKey> queue:
                    return queue.IsEmpty ? "[]" : "(" + queue.Count.ToString(CultureInfo.InvariantCulture) + " keys)";
                case Dictionary<long, long> pings:
                    return pings.Count == 0 ? "{}" : "(" + pings.Count.ToString(CultureInfo.InvariantCulture) + " pings)";
                case IReadOnlyList<string> strings:
                    return GodotJson.Stringify(new List<object>(strings), "", false, true);
                case IReadOnlyDictionary<string, string> map:
                    return GodotJson.Stringify(ToGDict(map), "", false, true);
                case IReadOnlyDictionary<string, double> map:
                    return GodotJson.Stringify(ToGDict(map), "", false, true);
                case IReadOnlyDictionary<string, object> map:
                    return GodotJson.Stringify(ToGDict(map), "", false, true);
            }
            return GodotJson.Stringify(v, "", false, true);
        }

        static GDict ToGDict<T>(IReadOnlyDictionary<string, T> map)
        {
            var d = new GDict();
            foreach (KeyValuePair<string, T> kv in map)
                d[kv.Key] = kv.Value;
            return d;
        }

        static string Hex(byte[] bytes)
        {
            var sb = new StringBuilder(bytes.Length * 2);
            foreach (byte b in bytes)
                sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }
    }
}
