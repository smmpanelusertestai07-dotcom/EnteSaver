// Godot's Variant rules for the JSON-shaped values the port carries, from core/variant/variant.cpp
// (stringify, booleanize, hash_compare, recursive_duplicate), variant_op.cpp (==), variant_construct.cpp
// (int(), float()), array.cpp and dictionary.cpp (recursive_equal, recursive_duplicate), with Godot's limits
// and messages (Goldens/Core/variant.json; probe notes in Goldens/Core/make_core.gd's header).
// Godot Engine: MIT licence, Copyright (c) 2014-present Godot Engine contributors, (c) 2007-2014 Juan
// Linietsky, Ariel Manzur.
//
// A GDScript runtime error (int(null), 1 == "1", d["missing"]) stops the GDScript function in Godot's editor and
// a debug build (the goldens' build, PLAN 3.5); here it is an InvalidOperationException (KeyNotFoundException for a
// missing key) with Godot's message, which the caller's error handler logs (Core.Rules' ScriptError). A release
// export (the shipped game) prints nothing there and mostly goes on: a missing key gives null; an == or % with
// operand types Godot has no rule for gives null, or leaves the function with null (even a typed one) when that
// line meets those types first, so it depends on what the line ran before. Nothing here models that: which build
// a port follows for such inputs is the integrator's call (review round 4), the editor's until then.
// Godot's ERR_PRINT lines ("Max recursion reached") go to GodotLog as Godot prints them, in every build.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace WolfArena.Core
{
    /// Godot's Variant rules for the JSON-shaped values above.
    public static class GV
    {
        public enum T { Nil, Bool, Int, Float, String, Dictionary, Array, Other }

        /// Godot's MAX_RECURSION for str(), == and duplicate(true) of nested arrays and dictionaries.
        internal const int MaxRecursion = 100;

        /// typeof(v). Besides the contract's types, every C# integer type and enums count as int, float as
        /// float, any IList as Array (Godot's packed int, float and string arrays write and compare as arrays)
        /// except byte[], which is Godot's PackedByteArray: Other, whose str() is "[1, 2]".
        public static T TypeOf(object v)
        {
            switch (v)
            {
                case null: return T.Nil;
                case bool _: return T.Bool;
                case long _: return T.Int;
                case double _: return T.Float;
                case string _: return T.String;
                case GDict _: return T.Dictionary;
                case List<object> _: return T.Array;
                case int _: return T.Int;
                case float _: return T.Float;
                case short _:
                case sbyte _:
                case byte _:
                case ushort _:
                case uint _:
                case ulong _:
                case Enum _:
                    return T.Int;
                case byte[] _: return T.Other;
                case IList _: return T.Array;
                default: return T.Other;
            }
        }

        /// long or double (or another C# number).
        public static bool IsNum(object v)
        {
            T t = TypeOf(v);
            return t == T.Int || t == T.Float;
        }

        /// int(v): a float truncated toward zero (NaN and floats outside int64 give INT64_MIN, as Godot's x86-64
        /// build), a bool 1 / 0, a String through to_int() ("12.7" 12, "a1b2" 12, "1e3" 13). Nil, arrays and
        /// dictionaries: Godot's "Invalid call. Nonexistent 'int' constructor." error.
        public static long Int(object v)
        {
            switch (v)
            {
                case long l: return l;
                case int i: return i;
                case double d: return GodotNumbers.TruncToInt64(d);
                case bool b: return b ? 1L : 0L;
                case string s: return GodotNumbers.ToInt(s);
                case float f: return GodotNumbers.TruncToInt64(f);
                case short x: return x;
                case sbyte x: return x;
                case byte x: return x;
                case ushort x: return x;
                case uint x: return x;
                case ulong x: return unchecked((long)x);
                case Enum e: return EnumValue(e);
                default: throw new InvalidOperationException("Invalid call. Nonexistent 'int' constructor.");
            }
        }

        /// float(v): an int widened, a bool 1.0 / 0.0, a String through to_float() ("1e3" 1000.0, "0x1F" 0.0).
        /// Nil, arrays and dictionaries: Godot's "Invalid call. Nonexistent 'float' constructor." error.
        public static double Float(object v)
        {
            switch (v)
            {
                case double d: return d;
                case long l: return l;
                case int i: return i;
                case float f: return f;
                case bool b: return b ? 1.0 : 0.0;
                case string s: return GodotNumbers.ToFloat(s);
                case short x: return x;
                case sbyte x: return x;
                case byte x: return x;
                case ushort x: return x;
                case uint x: return x;
                case ulong x: return unchecked((long)x);
                case Enum e: return EnumValue(e);
                default: throw new InvalidOperationException("Invalid call. Nonexistent 'float' constructor.");
            }
        }

        /// str(v): "<null>", "true", itos, a float as String::num_real ("1.0", "0.1", "-0.0" as "0.0",
        /// "1e+20" as "100000000000000000000.0"), a String as it is; arrays "[1, \"a\", 2.5]" and dictionaries
        /// "{ \"k\": 1 }" ("{  }" when empty) with the strings inside quoted and C-escaped. More than 100 levels
        /// deep Godot writes "[...]" / "{ ... }" there and prints "Maximum array recursion reached!" /
        /// "Maximum dictionary recursion reached!".
        public static string Str(object v)
        {
            switch (TypeOf(v))
            {
                case T.Nil: return "<null>";
                case T.Bool: return (bool)v ? "true" : "false";
                case T.Int: return GodotNumbers.Itos(Int(v));
                case T.Float: return GodotNumbers.NumReal(Float(v));
                case T.String: return (string)v;
                default:
                    var sb = new StringBuilder();
                    AppendStr(sb, v, 0);
                    return sb.ToString();
            }
        }

        /// `if v:` (Variant::booleanize; bool(v) for a bool, int or float): null, false, 0, 0.0 (and -0.0), "",
        /// [] and {} are false; everything else is true, NaN too.
        public static bool Truthy(object v)
        {
            switch (v)
            {
                case null: return false;
                case bool b: return b;
                case string s: return s.Length != 0;
                case GDict d: return d.Count != 0;
                case byte[] bytes: return bytes.Length != 0;
                case IList list: return list.Count != 0;
            }
            switch (TypeOf(v))
            {
                case T.Int: return Int(v) != 0;
                case T.Float: return Float(v) != 0.0;
                default: return true;
            }
        }

        /// a == b: null equals only null (null == anything else is false, never an error); int and float compare
        /// as numbers (1 == 1.0; an int as a double: 9007199254740993 == 9007199254740992.0); arrays and
        /// dictionaries compare deep, where types must match exactly ([1] != [1.0], {"a": 0} != {"a": false}),
        /// floats with == ([NAN] != [NAN]) and a dictionary's order does not count. Comparing types Godot has no
        /// == for (1 == "1", true == 1, [] == {}) is Godot's "Invalid operands 'int' and 'String' in operator
        /// '=='." error. More than 50 levels deep Godot prints "Max recursion reached" and counts the rest as equal.
        public static bool Equal(object a, object b)
        {
            T ta = TypeOf(a), tb = TypeOf(b);
            if (ta == T.Nil || tb == T.Nil) return ta == tb;
            switch (ta)
            {
                case T.Bool:
                    if (tb == T.Bool) return (bool)a == (bool)b;
                    break;
                case T.Int:
                    if (tb == T.Int) return Int(a) == Int(b);
                    if (tb == T.Float) return (double)Int(a) == Float(b);
                    break;
                case T.Float:
                    if (tb == T.Float || tb == T.Int) return Float(a) == Float(b);
                    break;
                case T.String:
                    if (tb == T.String) return string.Equals((string)a, (string)b, StringComparison.Ordinal);
                    break;
                case T.Array:
                    if (tb == T.Array) return ListEqual((IList)a, (IList)b, 0);
                    break;
                case T.Dictionary:
                    if (tb == T.Dictionary) return DictEqual((GDict)a, (GDict)b, 0);
                    break;
                default:
                    if (tb == T.Other && a.GetType() == b.GetType()) return OtherEqual(a, b);
                    break;
            }
            throw new InvalidOperationException("Invalid operands '" + TypeName(a) + "' and '" + TypeName(b) + "' in operator '=='.");
        }

        /// v.duplicate(true) for any value: dictionaries and arrays copied all the way down (101 levels; deeper
        /// Godot prints "Max recursion reached" and puts an empty one there), everything else as it is.
        public static object Deep(object v) => DeepCopy(v, 0);

        // --- sort ---------------------------------------------------------------------------------------------

        /// array.sort(): Godot's own sort (GodotSort.cs: an introsort, NOT stable past 16 elements) with
        /// Variant's "<": numbers by value (an int against a float as a double), false before true, strings by
        /// code point, arrays element by element (elements of different types by type: null, bool, int, float,
        /// string, dictionary, array). Any other pair (null, dictionaries, a string against a number) is "not
        /// less", without an error, so those stay where the sort happens to leave them, as in Godot.
        /// NEVER List.Sort, Array.Sort or LINQ's OrderBy for a ported sort or sort_custom: they leave equal
        /// elements in another order than Godot (Goldens/Core/sort.json).
        public static void Sort(List<object> list) => GodotSort.Sort(list, VariantLessFn);

        /// sort() of strings (an Array[String] or a PackedStringArray): by code point, Godot's sort.
        public static void Sort(List<string> list) => GodotSort.Sort(list, StringLessFn);

        /// sort() of ints (an Array[int] or a PackedInt64Array): Godot's sort.
        public static void Sort(List<long> list) => GodotSort.Sort(list, LongLessFn);

        /// sort() of floats (an Array[float] or a PackedFloat64Array): Godot's sort; a NaN is never less nor
        /// greater, so it stays where the sort leaves it.
        public static void Sort(List<double> list) => GodotSort.Sort(list, DoubleLessFn);

        /// array.sort_custom(less): Godot's sort with the caller's "less" (the callable: true when a goes before
        /// b, a strict order). Elements it calls equal end up in Godot's order (cloud.gd's matchmaking sorts,
        /// lobby_friends.gd, server_api.gd). A "less" that is not strict (a <= b) can make Godot print "bad
        /// comparison function; sorting will be broken", and so does this.
        public static void SortCustom<TItem>(IList<TItem> list, Func<TItem, TItem, bool> less) => GodotSort.Sort(list, less);

        static readonly Func<object, object, bool> VariantLessFn = SortLess;
        static readonly Func<string, string, bool> StringLessFn = (x, y) => GodotJson.CompareCodePoints(x, y) < 0;
        static readonly Func<long, long, bool> LongLessFn = (x, y) => x < y;
        static readonly Func<double, double, bool> DoubleLessFn = (x, y) => x < y;

        /// Variant::evaluate(OP_LESS, a, b) as Array.sort() uses it (_ArrayVariantSort): false where Godot has no
        /// "<" for the pair (where GDScript's own a < b would stop the script).
        internal static bool SortLess(object a, object b)
        {
            T tb = TypeOf(b);
            switch (TypeOf(a))
            {
                case T.Bool:
                    return tb == T.Bool && !(bool)a && (bool)b;
                case T.Int:
                    if (tb == T.Int) return Int(a) < Int(b);
                    if (tb == T.Float) return (double)Int(a) < Float(b);
                    return false;
                case T.Float:
                    if (tb == T.Float || tb == T.Int) return Float(a) < Float(b);
                    return false;
                case T.String:
                    return tb == T.String && GodotJson.CompareCodePoints((string)a, (string)b) < 0;
                case T.Array:
                    return tb == T.Array && ArrayLess((IList)a, (IList)b);
                default:
                    return false;
            }
        }

        // Array::operator<: the first elements that differ decide (Variant::operator<), else the shorter one.
        static bool ArrayLess(IList a, IList b)
        {
            int n = Math.Min(a.Count, b.Count);
            for (int i = 0; i < n; i++)
            {
                if (ElementLess(a[i], b[i])) return true;
                if (ElementLess(b[i], a[i])) return false;
            }
            return a.Count < b.Count;
        }

        // Variant::operator<: by type first (Godot's Variant::Type order), then OP_LESS.
        static bool ElementLess(object a, object b)
        {
            T ta = TypeOf(a), tb = TypeOf(b);
            if (ta != tb) return TypeRank(ta) < TypeRank(tb);
            return SortLess(a, b);
        }

        // Variant::Type's numbers: NIL 0, BOOL 1, INT 2, FLOAT 3, STRING 4, DICTIONARY 27, ARRAY 28.
        static int TypeRank(T t)
        {
            switch (t)
            {
                case T.Nil: return 0;
                case T.Bool: return 1;
                case T.Int: return 2;
                case T.Float: return 3;
                case T.String: return 4;
                case T.Dictionary: return 27;
                case T.Array: return 28;
                default: return 100;
            }
        }

        // --- str() ----------------------------------------------------------------------------------------------

        static void AppendStr(StringBuilder sb, object v, int recursion)
        {
            switch (TypeOf(v))
            {
                case T.Dictionary:
                {
                    if (recursion > MaxRecursion)
                    {
                        GodotLog.Error("Maximum dictionary recursion reached!");
                        sb.Append("{ ... }");
                        return;
                    }
                    recursion++;
                    // Godot's comment: a leading and trailing space distinguishes it from array printing on fonts
                    // that have similar-looking {} and [] characters.
                    sb.Append("{ ");
                    bool first = true;
                    foreach (var kv in (GDict)v)
                    {
                        if (!first) sb.Append(", ");
                        first = false;
                        AppendClean(sb, kv.Key, recursion);
                        sb.Append(": ");
                        AppendClean(sb, kv.Value, recursion);
                    }
                    sb.Append(" }");
                    return;
                }
                case T.Array:
                {
                    if (recursion > MaxRecursion)
                    {
                        GodotLog.Error("Maximum array recursion reached!");
                        sb.Append("[...]");
                        return;
                    }
                    recursion++;
                    var list = (IList)v;
                    sb.Append('[');
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (i > 0) sb.Append(", ");
                        AppendClean(sb, list[i], recursion);
                    }
                    sb.Append(']');
                    return;
                }
                case T.Other:
                    if (v is byte[] bytes)
                    {
                        sb.Append('[');
                        for (int i = 0; i < bytes.Length; i++)
                        {
                            if (i > 0) sb.Append(", ");
                            sb.Append(GodotNumbers.Itos(bytes[i]));
                        }
                        sb.Append(']');
                    }
                    else sb.Append(Convert.ToString(v, CultureInfo.InvariantCulture));
                    return;
                default:
                    sb.Append(Str(v));
                    return;
            }
        }

        // A value inside an array or dictionary: strings quoted, C-escaped (stringify_variant_clean).
        static void AppendClean(StringBuilder sb, object v, int recursion)
        {
            if (v is string s)
            {
                sb.Append('"');
                CEscape(sb, s);
                sb.Append('"');
            }
            else AppendStr(sb, v, recursion);
        }

        /// String::c_escape(): \\ \a \b \f \n \r \t \v \' \" (not ?, and nothing else).
        internal static void CEscape(StringBuilder sb, string s)
        {
            foreach (char c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '\a': sb.Append("\\a"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\v': sb.Append("\\v"); break;
                    case '\'': sb.Append("\\'"); break;
                    case '"': sb.Append("\\\""); break;
                    default: sb.Append(c); break;
                }
            }
        }

        // --- == -------------------------------------------------------------------------------------------------

        // Array::recursive_equal: the same array, else the same size and each pair equal by hash_compare.
        static bool ListEqual(IList a, IList b, int recursion)
        {
            if (ReferenceEquals(a, b)) return true;
            int n = a.Count;
            if (n != b.Count) return false;
            if (recursion > MaxRecursion)
            {
                GodotLog.Error("Max recursion reached");
                return true;
            }
            recursion++;
            for (int i = 0; i < n; i++)
            {
                if (!HashCompare(a[i], b[i], recursion)) return false;
            }
            return true;
        }

        // Dictionary::recursive_equal: the same dictionary, else the same size and every key of a in b with an
        // equal value (order does not count).
        static bool DictEqual(GDict a, GDict b, int recursion)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a.Count != b.Count) return false;
            if (recursion > MaxRecursion)
            {
                GodotLog.Error("Max recursion reached");
                return true;
            }
            recursion++;
            foreach (var kv in a)
            {
                if (!b.TryGetValue(kv.Key, out object other) || !HashCompare(kv.Value, other, recursion)) return false;
            }
            return true;
        }

        // Variant::hash_compare (not semantic): the same type, then the same value; never an error.
        static bool HashCompare(object a, object b, int recursion)
        {
            T ta = TypeOf(a);
            if (ta != TypeOf(b)) return false;
            switch (ta)
            {
                case T.Nil: return true;
                case T.Bool: return (bool)a == (bool)b;
                case T.Int: return Int(a) == Int(b);
                case T.Float: return Float(a) == Float(b);
                case T.String: return string.Equals((string)a, (string)b, StringComparison.Ordinal);
                case T.Array: return ListEqual((IList)a, (IList)b, recursion + 1);
                case T.Dictionary: return DictEqual((GDict)a, (GDict)b, recursion + 1);
                default: return a.GetType() == b.GetType() && OtherEqual(a, b);
            }
        }

        static bool OtherEqual(object a, object b)
        {
            if (a is byte[] x && b is byte[] y)
            {
                if (x.Length != y.Length) return false;
                for (int i = 0; i < x.Length; i++)
                {
                    if (x[i] != y[i]) return false;
                }
                return true;
            }
            return a.Equals(b);
        }

        /// Variant::get_type_name for the error texts.
        internal static string TypeName(object v)
        {
            switch (TypeOf(v))
            {
                case T.Nil: return "Nil";
                case T.Bool: return "bool";
                case T.Int: return "int";
                case T.Float: return "float";
                case T.String: return "String";
                case T.Dictionary: return "Dictionary";
                case T.Array: return "Array";
                default: return v is byte[] ? "PackedByteArray" : v.GetType().Name;
            }
        }

        // --- duplicate(true) -----------------------------------------------------------------------------------

        static readonly Func<object, int, object> DeepCopyFunc = DeepCopy;

        // Variant::recursive_duplicate(true, recursion).
        static object DeepCopy(object v, int recursion)
        {
            switch (v)
            {
                case GDict d: return DeepDict(d, recursion);
                case byte[] bytes: return bytes.Clone();
                case IList list: return DeepList(list, recursion);
                default: return v;
            }
        }

        // Dictionary::recursive_duplicate(true, recursion): past MaxRecursion an empty dictionary and Godot's error.
        internal static GDict DeepDict(GDict d, int recursion)
        {
            if (recursion > MaxRecursion)
            {
                GodotLog.Error("Max recursion reached");
                return new GDict();
            }
            return d.CopyWith(DeepCopyFunc, recursion + 1);
        }

        // Array::recursive_duplicate(true, recursion). The copy has the list's own type where the port uses one
        // (List<object>, arrays, List<string> and the like); any other list comes back as a List<object>.
        static IList DeepList(IList list, int recursion)
        {
            bool tooDeep = recursion > MaxRecursion;
            if (tooDeep) GodotLog.Error("Max recursion reached");
            recursion++;
            switch (list)
            {
                case List<object> objects:
                {
                    var copy = new List<object>(tooDeep ? 0 : objects.Count);
                    if (!tooDeep)
                    {
                        foreach (object item in objects) copy.Add(DeepCopy(item, recursion));
                    }
                    return copy;
                }
                case Array array:
                {
                    Type element = array.GetType().GetElementType();
                    if (tooDeep) return Array.CreateInstance(element, 0);
                    var copy = (Array)array.Clone();
                    if (!element.IsValueType && element != typeof(string))
                    {
                        for (int i = 0; i < copy.Length; i++) copy.SetValue(DeepCopy(copy.GetValue(i), recursion), i);
                    }
                    return copy;
                }
                case List<string> strings: return tooDeep ? new List<string>() : new List<string>(strings);
                case List<long> longs: return tooDeep ? new List<long>() : new List<long>(longs);
                case List<double> doubles: return tooDeep ? new List<double>() : new List<double>(doubles);
                case List<int> ints: return tooDeep ? new List<int>() : new List<int>(ints);
                case List<float> floats: return tooDeep ? new List<float>() : new List<float>(floats);
                case List<bool> bools: return tooDeep ? new List<bool>() : new List<bool>(bools);
                case List<GDict> dicts:
                {
                    var copy = new List<GDict>(tooDeep ? 0 : dicts.Count);
                    if (!tooDeep)
                    {
                        foreach (GDict item in dicts) copy.Add(item == null ? null : DeepDict(item, recursion));
                    }
                    return copy;
                }
                default:
                {
                    var copy = new List<object>(tooDeep ? 0 : list.Count);
                    if (!tooDeep)
                    {
                        foreach (object item in list) copy.Add(DeepCopy(item, recursion));
                    }
                    return copy;
                }
            }
        }

        static long EnumValue(Enum e)
        {
            Type underlying = Enum.GetUnderlyingType(e.GetType());
            if (underlying == typeof(ulong)) return unchecked((long)Convert.ToUInt64(e, CultureInfo.InvariantCulture));
            return Convert.ToInt64(e, CultureInfo.InvariantCulture);
        }
    }
}
