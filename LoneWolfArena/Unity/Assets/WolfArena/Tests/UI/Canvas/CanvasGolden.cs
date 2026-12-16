// Test helpers (hud lane): the Godot-made goldens of Goldens/Hud read as JSON (a small reader: objects as
// Dictionary<string, object>, arrays as List<object>, numbers as double), their draw calls replayed on an ICanvas2D
// (Godot's parameter names, as make_canvas.gd and make_hud.gd write them), and a RecordingCanvas call compared with
// a golden one.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using WolfArena.UI;

namespace WolfArena.UI.Tests
{
    static class CanvasGolden
    {
        /// Goldens/<area>/<file>, found by walking up from the working folder (the Unity project in the Editor).
        public static object Load(string area, string file)
        {
            var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Goldens")))
                dir = dir.Parent;
            if (dir == null)
                throw new FileNotFoundException("no Goldens folder above " + Directory.GetCurrentDirectory());
            return Json.Parse(File.ReadAllText(Path.Combine(dir.FullName, "Goldens", area, file), Encoding.UTF8));
        }

        public static List<Dictionary<string, object>> Cases(object golden)
        {
            var list = new List<Dictionary<string, object>>();
            foreach (var c in (List<object>)((Dictionary<string, object>)golden)["cases"])
                list.Add((Dictionary<string, object>)c);
            return list;
        }

        public static float F(object v) => (float)(double)v;
        public static int I(object v) => (int)(double)v;
        public static bool B(object v) => (bool)v;

        public static Vector2 V(object v)
        {
            var a = (List<object>)v;
            return new Vector2(F(a[0]), F(a[1]));
        }

        public static Color C(object v)
        {
            var a = (List<object>)v;
            return new Color(F(a[0]), F(a[1]), F(a[2]), F(a[3]));
        }

        public static Rect R(object v)
        {
            var a = (List<object>)v;
            return new Rect(F(a[0]), F(a[1]), F(a[2]), F(a[3]));
        }

        public static List<Vector2> Vs(object v)
        {
            var list = new List<Vector2>();
            foreach (var e in (List<object>)v)
                list.Add(V(e));
            return list;
        }

        public static List<Color> Cs(object v)
        {
            var list = new List<Color>();
            foreach (var e in (List<object>)v)
                list.Add(C(e));
            return list;
        }

        /// make_canvas.gd's Transform2D: [x.x, x.y, y.x, y.y, origin.x, origin.y].
        public static Transform2D T(object v)
        {
            var a = (List<object>)v;
            return new Transform2D(new Vector2(F(a[0]), F(a[1])), new Vector2(F(a[2]), F(a[3])), new Vector2(F(a[4]), F(a[5])));
        }

        public static List<Dictionary<string, object>> Calls(Dictionary<string, object> golden)
        {
            var list = new List<Dictionary<string, object>>();
            foreach (var c in (List<object>)golden["calls"])
                list.Add((Dictionary<string, object>)c);
            return list;
        }

        /// Replays one golden draw call (a Godot CanvasItem call, Godot's parameter names) on `canvas`; `textures`
        /// gives the texture of a golden's {"texture": name}.
        public static void Apply(ICanvas2D canvas, Dictionary<string, object> d, Func<string, Texture> textures = null)
        {
            switch ((string)d["op"])
            {
                case "draw_rect":
                    canvas.DrawRect(R(d["rect"]), C(d["color"]), B(d["filled"]), F(d["width"]), B(d["antialiased"]));
                    break;
                case "draw_circle":
                    canvas.DrawCircle(V(d["position"]), F(d["radius"]), C(d["color"]), B(d["filled"]), F(d["width"]), B(d["antialiased"]));
                    break;
                case "draw_arc":
                    canvas.DrawArc(V(d["center"]), F(d["radius"]), F(d["start_angle"]), F(d["end_angle"]), I(d["point_count"]), C(d["color"]),
                        F(d["width"]), B(d["antialiased"]));
                    break;
                case "draw_line":
                    canvas.DrawLine(V(d["from"]), V(d["to"]), C(d["color"]), F(d["width"]), B(d["antialiased"]));
                    break;
                case "draw_polyline":
                    canvas.DrawPolyline(Vs(d["points"]), C(d["color"]), F(d["width"]), B(d["antialiased"]));
                    break;
                case "draw_multiline":
                    canvas.DrawMultiline(Vs(d["points"]), C(d["color"]), F(d["width"]), B(d["antialiased"]));
                    break;
                case "draw_colored_polygon":
                    Untextured(d);
                    canvas.DrawColoredPolygon(Vs(d["points"]), C(d["color"]));
                    break;
                case "draw_polygon":
                    Untextured(d);
                    canvas.DrawPolygon(Vs(d["points"]), Cs(d["colors"]));
                    break;
                case "draw_string":
                    canvas.DrawString(FontKind(d["font"]), V(d["pos"]), (string)d["text"], (HAlign)I(d["alignment"]), F(d["width"]),
                        I(d["font_size"]), C(d["modulate"]));
                    break;
                case "draw_string_outline":
                    canvas.DrawStringOutline(FontKind(d["font"]), V(d["pos"]), (string)d["text"], (HAlign)I(d["alignment"]), F(d["width"]),
                        I(d["font_size"]), I(d["size"]), C(d["modulate"]));
                    break;
                case "draw_texture_rect":
                    if (B(d["tile"]) || B(d["transpose"]))
                        throw new NotSupportedException("ICanvas2D draws no tiled or transposed texture");
                    canvas.DrawTextureRect(textures((string)((Dictionary<string, object>)d["texture"])["texture"]), R(d["rect"]), C(d["modulate"]));
                    break;
                case "draw_texture_rect_region":
                    if (B(d["transpose"]) || !B(d["clip_uv"]))
                        throw new NotSupportedException("ICanvas2D draws no transposed texture region, and clips its UVs");
                    canvas.DrawTextureRectRegion(textures((string)((Dictionary<string, object>)d["texture"])["texture"]), R(d["rect"]), R(d["src_rect"]),
                        C(d["modulate"]));
                    break;
                case "draw_set_transform":
                    canvas.DrawSetTransform(V(d["position"]), F(d["rotation"]), V(d["scale"]));
                    break;
                case "draw_set_transform_matrix":
                    canvas.DrawSetTransformMatrix(T(d["xform"]));
                    break;
                default:
                    throw new ArgumentException("no such draw call in the goldens: " + d["op"]);
            }
        }

        /// make_hud.gd writes a font as {"font": its kind}.
        static string FontKind(object v) => (string)((Dictionary<string, object>)v)["font"];

        /// ICanvas2D's polygons have no UVs or texture: a golden call with them is not one it can replay.
        static void Untextured(Dictionary<string, object> d)
        {
            if ((d.TryGetValue("uvs", out var uvs) && ((List<object>)uvs).Count > 0) || (d.TryGetValue("texture", out var t) && t != null))
                throw new NotSupportedException("ICanvas2D draws no textured polygon");
        }

        /// Why the recorded call is not the golden one (Godot's parameter names; numbers within `tolerance`, and
        /// within a float's rounding of GDScript's 64-bit numbers; a font as its kind, a texture as its name), or
        /// null when it is.
        public static string Mismatch(CanvasCall call, Dictionary<string, object> golden, float tolerance)
        {
            if (!string.Equals(call.Op, (string)golden["op"], StringComparison.Ordinal))
                return "op " + call.Op + ", Godot's " + golden["op"];
            int names = 0;
            foreach (var kv in golden)
            {
                if (string.Equals(kv.Key, "op", StringComparison.Ordinal))
                    continue;
                names++;
                if (!call.Has(kv.Key))
                    return call.Op + " records no " + kv.Key;
                if (!Same(call[kv.Key], kv.Value, tolerance))
                    return call.Op + " " + kv.Key + ": " + call + " is not Godot's";
            }
            return names == call.Names.Length ? null : call.Op + " records " + call.Names.Length.ToString(CultureInfo.InvariantCulture)
                + " arguments, Godot's call " + names.ToString(CultureInfo.InvariantCulture);
        }

        static bool Same(object mine, object godot, float tol)
        {
            switch (mine)
            {
                case null:
                    return godot == null;
                case float f:
                    return godot is double d && Near(f, d, tol);
                case int n:
                    return godot is double e && e == n;
                case bool b:
                    return godot is bool g && g == b;
                case string s:
                    return (godot is string t && string.Equals(s, t, StringComparison.Ordinal))
                        || (godot is Dictionary<string, object> font && font.TryGetValue("font", out var k) && Same(s, k, tol));
                case Texture tex:
                    return godot is Dictionary<string, object> named && named.TryGetValue("texture", out var name)
                        && name is string ns && string.Equals(tex.name, ns, StringComparison.Ordinal);
                case Vector2 v:
                    return Numbers(godot, tol, v.x, v.y);
                case Color c:
                    return Numbers(godot, tol, c.r, c.g, c.b, c.a);
                case Rect r:
                    return Numbers(godot, tol, r.x, r.y, r.width, r.height);
                case Vector2[] vs:
                    return Each(vs.Length, godot, i => Same(vs[i], ((List<object>)godot)[i], tol));
                case Color[] cs:
                    return Each(cs.Length, godot, i => Same(cs[i], ((List<object>)godot)[i], tol));
                default:
                    return false;
            }
        }

        static bool Numbers(object godot, float tol, params float[] mine)
        {
            if (!(godot is List<object> a) || a.Count != mine.Length)
                return false;
            for (int i = 0; i < mine.Length; i++)
                if (!(a[i] is double d) || !Near(mine[i], d, tol))
                    return false;
            return true;
        }

        static bool Near(float mine, double godot, float tol) => Math.Abs(mine - godot) <= tol + Math.Abs(godot) * 6e-8;

        static bool Each(int count, object godot, Func<int, bool> same)
        {
            if (!(godot is List<object> a) || a.Count != count)
                return false;
            for (int i = 0; i < count; i++)
                if (!same(i))
                    return false;
            return true;
        }

        /// A minimal JSON reader for the goldens.
        static class Json
        {
            public static object Parse(string s)
            {
                int i = 0;
                var v = Value(s, ref i);
                Space(s, ref i);
                if (i != s.Length)
                    throw new FormatException("JSON: text after the value at " + i.ToString(CultureInfo.InvariantCulture));
                return v;
            }

            static void Space(string s, ref int i)
            {
                while (i < s.Length && (s[i] == ' ' || s[i] == '\n' || s[i] == '\r' || s[i] == '\t'))
                    i++;
            }

            static object Value(string s, ref int i)
            {
                Space(s, ref i);
                char c = s[i];
                if (c == '{')
                {
                    var d = new Dictionary<string, object>();
                    i++;
                    Space(s, ref i);
                    if (s[i] == '}')
                    {
                        i++;
                        return d;
                    }
                    while (true)
                    {
                        Space(s, ref i);
                        var key = Str(s, ref i);
                        Space(s, ref i);
                        Expect(s, ref i, ':');
                        d[key] = Value(s, ref i);
                        Space(s, ref i);
                        if (s[i] == ',')
                        {
                            i++;
                            continue;
                        }
                        Expect(s, ref i, '}');
                        return d;
                    }
                }
                if (c == '[')
                {
                    var a = new List<object>();
                    i++;
                    Space(s, ref i);
                    if (s[i] == ']')
                    {
                        i++;
                        return a;
                    }
                    while (true)
                    {
                        a.Add(Value(s, ref i));
                        Space(s, ref i);
                        if (s[i] == ',')
                        {
                            i++;
                            continue;
                        }
                        Expect(s, ref i, ']');
                        return a;
                    }
                }
                if (c == '"')
                    return Str(s, ref i);
                if (string.CompareOrdinal(s, i, "true", 0, 4) == 0)
                {
                    i += 4;
                    return true;
                }
                if (string.CompareOrdinal(s, i, "false", 0, 5) == 0)
                {
                    i += 5;
                    return false;
                }
                if (string.CompareOrdinal(s, i, "null", 0, 4) == 0)
                {
                    i += 4;
                    return null;
                }
                int start = i;
                while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0)
                    i++;
                return double.Parse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
            }

            static string Str(string s, ref int i)
            {
                Expect(s, ref i, '"');
                var sb = new StringBuilder();
                while (s[i] != '"')
                {
                    if (s[i] == '\\')
                    {
                        i++;
                        char e = s[i];
                        if (e == 'u')
                        {
                            sb.Append((char)int.Parse(s.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            i += 4;
                        }
                        else
                            sb.Append(e == 'n' ? '\n' : e == 't' ? '\t' : e == 'r' ? '\r' : e == 'b' ? '\b' : e == 'f' ? '\f' : e);
                    }
                    else
                        sb.Append(s[i]);
                    i++;
                }
                i++;
                return sb.ToString();
            }

            static void Expect(string s, ref int i, char c)
            {
                if (s[i] != c)
                    throw new FormatException("JSON: expected '" + c + "' at " + i.ToString(CultureInfo.InvariantCulture));
                i++;
            }
        }
    }
}
