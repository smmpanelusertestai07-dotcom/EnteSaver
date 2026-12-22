// Looks lane: character.glb without its pictures. Godot's GLB holds the 21 pictures of the skin and of the older outfits;
// glTFast imports a picture inside a GLB uncompressed, and the game keeps this GLB for its whole life: 58 MB of a phone's
// memory, most of it for outfits nobody wears. Godot's import writes them as files beside its GLB (character_skin_body.jpg
// ...). Those files are in Resources/Art/character, imported compressed (CharacterImport) and loaded with the outfit that
// wears them (CharacterModel.Look.cs), and the GLB beside them is Godot's without them: its meshes, skin, clips and
// materials stay what they were.
// When Godot's GLB changes: copy it and its character_*.jpg and *.png over the copies here (keep the .meta files), then run
// the menu "Wolf Arena/Take the pictures out of the character's GLB". CharacterPicturesTests says so when it was forgotten.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using WolfArena.Core;
using WolfArena.Game;

namespace WolfArena.EditorTools
{
    public static class CharacterPictures
    {
        public const string GLB = "Assets/WolfArena/Resources/" + CharacterModel.GlbPath + ".glb";

        [MenuItem("Wolf Arena/Take the pictures out of the character's GLB")]
        public static void TakeOut()
        {
            byte[] glb = File.ReadAllBytes(GLB), without = Without(glb);
            if (without == glb)
                return;
            File.WriteAllBytes(GLB, without);
            AssetDatabase.ImportAsset(GLB);
        }

        /// <summary>A GLB without its images, its textures and its materials' slots for them; the very same array when it has
        /// no image. Every other part keeps its bytes (each buffer view on a multiple of four, as before) and its
        /// text.</summary>
        public static byte[] Without(byte[] glb)
        {
            int length = BitConverter.ToInt32(glb, 12), bin = 20 + length + 8;        // a header of 12, two chunks with 8 each
            if (!(new Json(Encoding.UTF8.GetString(glb, 20, length)).Value() is GDict root))
                throw new InvalidDataException("not a GLB");
            if (!(root.Get("images") is List<object> images))
                return glb;
            var pictures = new HashSet<int>();
            foreach (object image in images)
                pictures.Add(Int(((GDict)image)["bufferView"]));

            var views = (List<object>)root["bufferViews"];
            var kept = new List<object>();
            var number = new int[views.Count];
            var data = new MemoryStream();
            for (int i = 0; i < views.Count; i++)
            {
                if (pictures.Contains(i))
                    continue;
                var view = (GDict)views[i];
                int from = Int(view.Get("byteOffset", "0"));
                Pad(data, 0);
                view["byteOffset"] = Text(data.Length);
                data.Write(glb, bin + from, Int(view["byteLength"]));
                number[i] = kept.Count;
                kept.Add(view);
            }
            Pad(data, 0);
            root["bufferViews"] = kept;
            ((GDict)((List<object>)root["buffers"])[0])["byteLength"] = Text(data.Length);
            foreach (object accessor in (List<object>)root["accessors"])
                ((GDict)accessor)["bufferView"] = Text(number[Int(((GDict)accessor)["bufferView"])]);
            foreach (object material in (List<object>)root["materials"])
                DropSlots((GDict)material);
            root.Erase("images");
            root.Erase("textures");
            root.Erase("samplers");

            var json = new MemoryStream();
            var text = new StringBuilder();
            Write(text, root);
            byte[] utf8 = Encoding.UTF8.GetBytes(text.ToString());
            json.Write(utf8, 0, utf8.Length);
            Pad(json, 0x20);
            var file = new MemoryStream();
            using (var w = new BinaryWriter(file))
            {
                w.Write(glb, 0, 8);                                                     // "glTF", version 2
                w.Write((uint)(12 + 8 + json.Length + 8 + data.Length));
                w.Write((uint)json.Length);
                w.Write(glb, 16, 4);                                                    // "JSON"
                w.Write(json.ToArray());
                w.Write((uint)data.Length);
                w.Write(glb, bin - 4, 4);                                               // "BIN"
                w.Write(data.ToArray());
            }
            return file.ToArray();
        }

        // a material's textures (baseColorTexture ...), wherever they are
        static void DropSlots(GDict o)
        {
            foreach (string key in o.Keys())
            {
                if (key.EndsWith("Texture", StringComparison.Ordinal))
                    o.Erase(key);
                else if (o[key] is GDict inner)
                    DropSlots(inner);
            }
        }

        static void Pad(MemoryStream s, byte with)
        {
            while (s.Length % 4 != 0)
                s.WriteByte(with);
        }

        static int Int(object number) => int.Parse((string)number, CultureInfo.InvariantCulture);

        static string Text(long number) => number.ToString(CultureInfo.InvariantCulture);

        /// <summary>JSON as it is written: an object is a GDict, a list a List, and a text, a number or a word its own
        /// characters. (GodotJson reads a number as Godot's JSON does, which can be a last digit off, and writes a whole one
        /// as "1.0", which an index of glTF may not be.)</summary>
        sealed class Json
        {
            readonly string text;
            int at;

            public Json(string text) => this.text = text;

            public object Value()
            {
                char open = Next();
                if (open != '{' && open != '[')
                    return Token();
                at++;
                var o = new GDict();
                var list = new List<object>();
                while (Next() != (open == '{' ? '}' : ']'))
                {
                    if (text[at] == ',')
                        at++;
                    else if (open == '[')
                        list.Add(Value());
                    else
                    {
                        string key = Token();
                        Next();
                        at++;                                                           // the colon
                        o[key.Substring(1, key.Length - 2)] = Value();
                    }
                }
                at++;
                return open == '{' ? o : (object)list;
            }

            char Next()
            {
                while (char.IsWhiteSpace(text[at]))
                    at++;
                return text[at];
            }

            string Token()
            {
                int from = at;
                if (Next() != '"')
                    while (at < text.Length && ",]}".IndexOf(text[at]) < 0 && !char.IsWhiteSpace(text[at]))
                        at++;
                else
                {
                    from = at++;
                    while (text[at] != '"')
                        at += text[at] == '\\' ? 2 : 1;
                    at++;
                }
                return text.Substring(from, at - from);
            }
        }

        static void Write(StringBuilder text, object v)
        {
            string before = "";
            if (v is GDict o)
            {
                text.Append('{');
                foreach (KeyValuePair<string, object> e in o)
                {
                    text.Append(before).Append('"').Append(e.Key).Append("\":");
                    Write(text, e.Value);
                    before = ",";
                }
                text.Append('}');
            }
            else if (v is List<object> list)
            {
                text.Append('[');
                foreach (object e in list)
                {
                    text.Append(before);
                    Write(text, e);
                    before = ",";
                }
                text.Append(']');
            }
            else
                text.Append((string)v);
        }
    }
}
