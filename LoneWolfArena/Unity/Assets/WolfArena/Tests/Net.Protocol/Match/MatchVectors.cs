// unet lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchVectors.cs. Reads the match server's
// contract files in LoneWolfArena/Unity/Goldens/Match, copied byte for byte from the Godot branch lane/matchsrv at
// c59ec9c (Tools/ported_from/unet.txt): protocol_v1.json (server/match/test/vectors.mjs: the room's own codec's
// bytes for one example of every message both ways, the bytes a receiver must refuse and why, the wire
// conversions and the codes by name) and motion_vectors.json (the movement runs both FighterMotion and the room's
// motion.js replay; its body.stances, fighter.gd's capsules, for the engine side's drawing: MatchGoldens).
//
// A strict JSON reader of the tests' own (never code under test). Numbers are read exactly on every runtime: an
// integer literal is a long; any other number is the double nearest to its decimal text, a tie to the even one,
// as JavaScript's JSON.parse reads the text JSON.stringify wrote, computed here with BigInteger. Never the
// runtime's double.Parse: it differs between dotnet, Mono and IL2CPP (Scripts/Core/Godot/GodotNumbers.cs), and
// one bit decides a vector such as hp10(199.95) = 2000.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;
using NUnit.Framework;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    /// One message of protocol_v1.json: its exact bytes, or (in "bad") bytes the receiver must refuse.
    internal sealed class MatchVector
    {
        public string Name;
        public string Dir;                           // "c2s" the phone's, "s2c" the room's
        public byte[] Bytes;
        public Dictionary<string, object> Fields;    // "messages": the wire integers the bytes hold
        public string Error;                         // "bad": MALFORMED, UNKNOWN_TYPE or BAD_VERSION

        public bool FromRoom => Dir == "s2c";

        public override string ToString() => Name + " (" + Dir + ", " + Bytes.Length.ToString(CultureInfo.InvariantCulture) + " bytes)";
    }

    internal static class MatchVectors
    {
        /// The matchsrv commit the files were copied from (THE CONTRACT; Tools/ported_from/unet.txt).
        public const string Commit = "c59ec9c";

        static string folder;
        static Dictionary<string, object> root;
        static List<MatchVector> messages, bad;

        /// LoneWolfArena/Unity/Goldens/Match: the first one up from the working folder (the project folder in
        /// Unity, the goldens APK's runner's folder on a phone), else from the test assembly's folder (its bin folder
        /// under dotnet).
        public static string Folder => folder ?? (folder = FindFolder());

        static string FindFolder()
        {
            // The working folder first, alone (Tools/AGENTS.txt GOLDEN SUITES): the goldens runner unpacks Goldens/
            // there, and under IL2CPP NUnit's TestDirectory and AppContext.BaseDirectory may answer differently, or
            // throw; they are asked only when it has no Goldens/Match above it.
            string found = Above(Directory.GetCurrentDirectory());
            if (found == null) found = Above(TestContext.CurrentContext.TestDirectory);
            if (found == null) found = Above(AppContext.BaseDirectory);
            return found ?? throw new FileNotFoundException("Goldens/Match/protocol_v1.json is not above " + Directory.GetCurrentDirectory());
        }

        static string Above(string start)
        {
            if (string.IsNullOrEmpty(start)) return null;
            for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
            {
                string candidate = Path.Combine(dir.FullName, "Goldens", "Match");
                if (File.Exists(Path.Combine(candidate, "protocol_v1.json"))) return candidate;
            }
            return null;
        }

        public static object Load(string file) =>
            MatchJson.Parse(File.ReadAllText(Path.Combine(Folder, file), new UTF8Encoding(false, true)));

        /// protocol_v1.json's root object.
        public static Dictionary<string, object> Root => root ?? (root = (Dictionary<string, object>)Load("protocol_v1.json"));

        public static Dictionary<string, object> Constants => Obj(Root["constants"]);

        public static Dictionary<string, object> Quant => Obj(Root["quant"]);

        public static List<MatchVector> Messages => messages ?? (messages = Vectors("messages"));

        public static List<MatchVector> Bad => bad ?? (bad = Vectors("bad"));

        static List<MatchVector> Vectors(string section)
        {
            var list = new List<MatchVector>();
            foreach (object node in Arr(Root[section]))
            {
                var o = Obj(node);
                list.Add(new MatchVector {
                    Name = (string)o["name"],
                    Dir = (string)o["dir"],
                    Bytes = Hex((string)o["hex"]),
                    Fields = o.TryGetValue("fields", out object f) ? Obj(f) : null,
                    Error = o.TryGetValue("error", out object e) ? (string)e : null,
                });
            }
            return list;
        }

        public static MatchVector Message(string name)
        {
            foreach (MatchVector v in Messages)
                if (v.Name == name) return v;
            throw new KeyNotFoundException("no message vector \"" + name + "\"");
        }

        /// The refusal a "bad" vector names (codec.js ProtoError's code) as MatchDecodeError.
        public static MatchDecodeError Refusal(string error)
        {
            switch (error)
            {
                case "MALFORMED": return MatchDecodeError.Malformed;
                case "UNKNOWN_TYPE": return MatchDecodeError.UnknownType;
                case "BAD_VERSION": return MatchDecodeError.BadVersion;
            }
            throw new KeyNotFoundException("no refusal \"" + error + "\" in protocol v1");
        }

        // --- comparing a decoded message with a vector's fields ----------------------------------------------

        /// The vector has exactly the fields the codec knows: a field the contract adds is not silently dropped.
        public static void SameNames(Dictionary<string, object> fields, string[] names, string what)
        {
            var want = new HashSet<string>(names, StringComparer.Ordinal);
            var have = new HashSet<string>(fields.Keys, StringComparer.Ordinal);
            Assert.That(have.SetEquals(want), Is.True, what + ": the fields " + string.Join(", ", fields.Keys) + ", MatchCodec knows " + string.Join(", ", names));
        }

        /// Where two values of the file's shape (objects, arrays, numbers, strings) part, one line each. A number is
        /// a long (the file's integer literals and the wire's integers) or a double (an f32 field, and the file's
        /// other numbers): two numbers are the same when they are equal as doubles, every one of them exactly.
        public static void Differences(object want, object got, string path, List<string> diffs)
        {
            if (want is Dictionary<string, object> wd && got is Dictionary<string, object> gd)
            {
                foreach (var kv in wd)
                {
                    if (!gd.TryGetValue(kv.Key, out object g)) diffs.Add(path + kv.Key + ": missing");
                    else Differences(kv.Value, g, path + kv.Key + ".", diffs);
                }
                foreach (string key in gd.Keys)
                    if (!wd.ContainsKey(key)) diffs.Add(path + key + ": not in the file");
                return;
            }
            if (want is List<object> wl && got is List<object> gl)
            {
                if (wl.Count != gl.Count) diffs.Add(path + " " + Show(wl.Count) + " items, decoded " + Show(gl.Count));
                for (int i = 0; i < Math.Min(wl.Count, gl.Count); i++) Differences(wl[i], gl[i], path + "[" + Show(i) + "].", diffs);
                return;
            }
            bool same = (want is long || want is double) && (got is long || got is double) ? D(want) == D(got) : Equals(want, got);
            if (!same) diffs.Add(path.TrimEnd('.') + ": the room " + Show(want) + ", decoded " + Show(got));
        }

        public static string Show(object v)
        {
            switch (v)
            {
                case null: return "null";
                case long l: return l.ToString(CultureInfo.InvariantCulture);
                case int i: return i.ToString(CultureInfo.InvariantCulture);
                case double d: return d.ToString("R", CultureInfo.InvariantCulture);
                case string s: return "\"" + s + "\"";
                default: return v.GetType().Name;
            }
        }

        // --- an INPUT tick ---------------------------------------------------------------------------------

        /// The fields of an INPUT tick (codec.js TICK).
        public static readonly string[] InputTickNames = { "mx", "my", "yaw", "pitch", "buttons", "hand", "stance" };

        /// The INPUT tick a vector's tick fields describe (a value outside its C# field's range throws instead of
        /// being cut).
        public static MatchInputTick InputTick(Dictionary<string, object> t, string what)
        {
            SameNames(t, InputTickNames, what);
            return new MatchInputTick {
                MoveX = checked((sbyte)L(t["mx"])),
                MoveY = checked((sbyte)L(t["my"])),
                Yaw = checked((ushort)L(t["yaw"])),
                Pitch = checked((short)L(t["pitch"])),
                Buttons = checked((ushort)L(t["buttons"])),
                Hand = checked((byte)L(t["hand"])),
                Stance = checked((byte)L(t["stance"])),
            };
        }

        // --- reading the parsed values ---------------------------------------------------------------------

        public static Dictionary<string, object> Obj(object node) => (Dictionary<string, object>)node;

        public static List<object> Arr(object node) => (List<object>)node;

        /// A whole number (an integer literal of the file).
        public static long L(object node) => (long)node;

        /// Any number as a double (an integer literal exactly).
        public static double D(object node) => node is long l ? l : (double)node;

        public static byte[] Hex(string hex)
        {
            if (hex.Length % 2 != 0) throw new FormatException("hex of odd length");
            var bytes = new byte[hex.Length / 2];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)(Nibble(hex[2 * i]) << 4 | Nibble(hex[2 * i + 1]));
            return bytes;
        }

        static int Nibble(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            throw new FormatException("not lower-case hex: '" + c + "'");
        }

        public static string HexOf(byte[] bytes, int count)
        {
            var sb = new StringBuilder(count * 2);
            for (int i = 0; i < count; i++) sb.Append(bytes[i].ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }
    }

    /// RFC 8259 JSON, strictly: objects (ordinal keys, no key twice), arrays, strings, true, false, null and
    /// numbers (a long for an integer literal that fits, else the exact double).
    /// A fighter's body in one stance as the Godot game makes it (fighter.gd at the pin 19eeff1: setup_fighter and
    /// set_stance), as motion_vectors.json's body.stances holds it: its CapsuleShape3D's radius and height (float32
    /// numbers, written as the doubles they are), the collider's centre above the feet (collider_y) and the eye's.
    public struct MatchGoldenStance
    {
        public string Name;
        public MatchStance Stance;
        public double Radius, Height, ColliderY, EyeHeight;

        public override string ToString() => Name;
    }

    /// What the engine side's tests (Tests/Game.Online, the session's drawing) read of Goldens/Match.
    public static class MatchGoldens
    {
        /// motion_vectors.json's body.stances, in the file's order (STAND, CROUCH, PRONE): read from the file, never typed.
        public static MatchGoldenStance[] BodyStances()
        {
            var stances = MatchVectors.Obj(MatchVectors.Obj(MatchVectors.Obj(MatchVectors.Load("motion_vectors.json"))["body"])["stances"]);
            var list = new List<MatchGoldenStance>();
            foreach (var kv in stances)
            {
                var o = MatchVectors.Obj(kv.Value);
                list.Add(new MatchGoldenStance {
                    Name = kv.Key,
                    Stance = (MatchStance)MatchVectors.L(o["value"]),
                    Radius = MatchVectors.D(o["capsule_radius"]),
                    Height = MatchVectors.D(o["capsule_height"]),
                    ColliderY = MatchVectors.D(o["collider_y"]),
                    EyeHeight = MatchVectors.D(o["eye_height"]),
                });
            }
            return list.ToArray();
        }
    }

    internal static class MatchJson
    {
        public static object Parse(string text)
        {
            int at = 0;
            object value = Value(text, ref at, 0);
            Blanks(text, ref at);
            if (at != text.Length) throw Bad(text, at, "text after the value");
            return value;
        }

        static object Value(string s, ref int at, int depth)
        {
            if (depth > 256) throw Bad(s, at, "nested too deep");
            Blanks(s, ref at);
            if (at >= s.Length) throw Bad(s, at, "a value is missing");
            char c = s[at];
            if (c == '{')
            {
                at++;
                var obj = new Dictionary<string, object>(StringComparer.Ordinal);
                Blanks(s, ref at);
                if (Peek(s, at) == '}')
                {
                    at++;
                    return obj;
                }
                while (true)
                {
                    Blanks(s, ref at);
                    if (Peek(s, at) != '"') throw Bad(s, at, "a key");
                    string key = Str(s, ref at);
                    Blanks(s, ref at);
                    if (Peek(s, at) != ':') throw Bad(s, at, "':'");
                    at++;
                    if (obj.ContainsKey(key)) throw Bad(s, at, "the key \"" + key + "\" twice");
                    obj[key] = Value(s, ref at, depth + 1);
                    Blanks(s, ref at);
                    char next = Peek(s, at);
                    at++;
                    if (next == '}') return obj;
                    if (next != ',') throw Bad(s, at - 1, "',' or '}'");
                }
            }
            if (c == '[')
            {
                at++;
                var list = new List<object>();
                Blanks(s, ref at);
                if (Peek(s, at) == ']')
                {
                    at++;
                    return list;
                }
                while (true)
                {
                    list.Add(Value(s, ref at, depth + 1));
                    Blanks(s, ref at);
                    char next = Peek(s, at);
                    at++;
                    if (next == ']') return list;
                    if (next != ',') throw Bad(s, at - 1, "',' or ']'");
                }
            }
            if (c == '"') return Str(s, ref at);
            if (Word(s, ref at, "true")) return true;
            if (Word(s, ref at, "false")) return false;
            if (Word(s, ref at, "null")) return null;
            if (c == '-' || (c >= '0' && c <= '9')) return Number(s, ref at);
            throw Bad(s, at, "a value");
        }

        static bool Word(string s, ref int at, string word)
        {
            if (string.CompareOrdinal(s, at, word, 0, word.Length) != 0) return false;
            at += word.Length;
            return true;
        }

        static string Str(string s, ref int at)
        {
            at++;   // the opening quote
            var sb = new StringBuilder();
            while (true)
            {
                if (at >= s.Length) throw Bad(s, at, "the end of a string");
                char c = s[at++];
                if (c == '"') return sb.ToString();
                if (c < 0x20) throw Bad(s, at - 1, "a control character in a string");
                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }
                if (at >= s.Length) throw Bad(s, at, "an escape");
                char e = s[at++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (at + 4 > s.Length) throw Bad(s, at, "four hex digits");
                        int u = 0;
                        for (int i = 0; i < 4; i++)
                        {
                            char h = s[at++];
                            int d = h >= '0' && h <= '9' ? h - '0' : h >= 'a' && h <= 'f' ? h - 'a' + 10 : h >= 'A' && h <= 'F' ? h - 'A' + 10 : -1;
                            if (d < 0) throw Bad(s, at - 1, "a hex digit");
                            u = u * 16 + d;
                        }
                        sb.Append((char)u);
                        break;
                    default:
                        throw Bad(s, at - 1, "an escape");
                }
            }
        }

        /// -? (0 | [1-9][0-9]*) (. [0-9]+)? ([eE] [+-]? [0-9]+)?
        static object Number(string s, ref int at)
        {
            int start = at;
            bool negative = s[at] == '-';
            if (negative) at++;
            var digits = new StringBuilder();
            if (Peek(s, at) == '0')
            {
                digits.Append('0');
                at++;
            }
            else if (Peek(s, at) >= '1' && Peek(s, at) <= '9')
            {
                while (Peek(s, at) >= '0' && Peek(s, at) <= '9') digits.Append(s[at++]);
            }
            else throw Bad(s, at, "a digit");
            int fraction = 0;
            bool integer = true;
            if (Peek(s, at) == '.')
            {
                integer = false;
                at++;
                if (!(Peek(s, at) >= '0' && Peek(s, at) <= '9')) throw Bad(s, at, "a digit after '.'");
                while (Peek(s, at) >= '0' && Peek(s, at) <= '9')
                {
                    digits.Append(s[at++]);
                    fraction++;
                }
            }
            long exponent = 0;
            if (Peek(s, at) == 'e' || Peek(s, at) == 'E')
            {
                integer = false;
                at++;
                bool minus = false;
                if (Peek(s, at) == '+' || Peek(s, at) == '-') minus = s[at++] == '-';
                if (!(Peek(s, at) >= '0' && Peek(s, at) <= '9')) throw Bad(s, at, "a digit of the exponent");
                while (Peek(s, at) >= '0' && Peek(s, at) <= '9')
                {
                    exponent = exponent * 10 + (s[at++] - '0');
                    if (exponent > 100000) throw Bad(s, start, "an exponent out of range");
                }
                if (minus) exponent = -exponent;
            }
            if (integer)
            {
                // An integer literal that fits in a long stays one (exact, whatever its size as a double).
                long value = 0;
                bool fits = true;
                foreach (char d in digits.ToString())
                {
                    if (value > (long.MaxValue - (d - '0')) / 10)
                    {
                        fits = false;
                        break;
                    }
                    value = value * 10 + (d - '0');
                }
                if (fits) return negative ? -value : value;
            }
            return ExactDouble(negative, digits.ToString(), checked((int)(exponent - fraction)));
        }

        static readonly BigInteger TwoTo52 = BigInteger.One << 52;
        static readonly BigInteger TwoTo53 = BigInteger.One << 53;

        /// The double nearest to (-1)^negative x digits x 10^exp10, a tie to the even one (IEEE 754's
        /// round-to-nearest, what JavaScript's and correct C libraries' readers give). Normal doubles only:
        /// the contract's files hold nothing else, and anything else fails loudly here.
        public static double ExactDouble(bool negative, string digits, int exp10)
        {
            BigInteger m = BigInteger.Zero;
            foreach (char c in digits) m = m * 10 + (c - '0');
            if (m.IsZero) return negative ? -0.0 : 0.0;
            if (exp10 > 330 || exp10 < -400) throw new NotSupportedException("a number far outside the doubles: " + digits + "e" + exp10.ToString(CultureInfo.InvariantCulture));
            BigInteger num = exp10 >= 0 ? m * BigInteger.Pow(10, exp10) : m;
            BigInteger den = exp10 >= 0 ? BigInteger.One : BigInteger.Pow(10, -exp10);
            // num / den x 2^k has 53 bits before the point: 2^52 <= q < 2^53. The bit lengths give k to within one.
            int k = 52 - (BitLength(num) - BitLength(den));
            BigInteger q, r, d;
            while (true)
            {
                BigInteger n = k >= 0 ? num << k : num;
                d = k >= 0 ? den : den << -k;
                q = BigInteger.DivRem(n, d, out r);
                if (q < TwoTo52) k++;
                else if (q >= TwoTo53) k--;
                else break;
            }
            int half = (r << 1).CompareTo(d);
            if (half > 0 || (half == 0 && !q.IsEven))
            {
                q += 1;
                if (q == TwoTo53)
                {
                    q = TwoTo52;
                    k--;
                }
            }
            int e = 52 - k;     // the value is q / 2^52 x 2^e
            if (e > 1023 || e < -1022) throw new NotSupportedException("a number outside the normal doubles: " + digits + "e" + exp10.ToString(CultureInfo.InvariantCulture));
            ulong bits = ((ulong)(e + 1023) << 52) | ((ulong)(long)q - (1UL << 52));
            if (negative) bits |= 1UL << 63;
            return BitConverter.Int64BitsToDouble(unchecked((long)bits));
        }

        static int BitLength(BigInteger x)
        {
            byte[] bytes = x.ToByteArray();     // little-endian two's complement; x > 0 here
            int top = bytes.Length - 1;
            while (top > 0 && bytes[top] == 0) top--;
            int bits = top * 8;
            for (int b = bytes[top]; b != 0; b >>= 1) bits++;
            return bits;
        }

        static void Blanks(string s, ref int at)
        {
            while (at < s.Length && (s[at] == ' ' || s[at] == '\t' || s[at] == '\n' || s[at] == '\r')) at++;
        }

        static char Peek(string s, int at) => at < s.Length ? s[at] : '\0';

        static FormatException Bad(string s, int at, string wanted)
        {
            int line = 1;
            for (int i = 0; i < at && i < s.Length; i++) if (s[i] == '\n') line++;
            return new FormatException("JSON: " + wanted + " expected at line " + line.ToString(CultureInfo.InvariantCulture));
        }
    }
}
