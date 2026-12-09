// Godot's Dictionary for JSON-shaped data (core/variant/dictionary.cpp): string keys, kept in insertion order.
// Setting a key that is there keeps its place; erasing one and setting it again puts it at the end (Godot's
// HashMap keeps its entries in a linked list in insertion order; Goldens/Core/gdict.json shows it).
// Godot Engine: MIT licence, Copyright (c) 2014-present Godot Engine contributors, (c) 2007-2014 Juan
// Linietsky, Ariel Manzur.
using System;
using System.Collections;
using System.Collections.Generic;

namespace WolfArena.Core
{
    /// Godot's Dictionary for JSON-shaped data: string keys, insertion order kept (Erase then set appends at
    /// the end, as in Godot). Values: null, bool, long, double, string, GDict, List<object>.
    public sealed class GDict : IEnumerable<KeyValuePair<string, object>>
    {
        // The entries in insertion order: slot i holds keys[i] / values[i]; an erased slot has a null key until
        // the slots are packed again. slotOf finds a key's slot.
        readonly Dictionary<string, int> slotOf;
        string[] keys;
        object[] values;
        int used;      // slots in use, erased ones included
        int version;   // changes when a key comes or goes (an enumerator then stops, as C#'s Dictionary does)

        public GDict() : this(0)
        {
        }

        public GDict(int capacity)
        {
            if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            slotOf = new Dictionary<string, int>(capacity, StringComparer.Ordinal);
            keys = capacity == 0 ? NoKeys : new string[capacity];
            values = capacity == 0 ? NoValues : new object[capacity];
        }

        static readonly string[] NoKeys = new string[0];
        static readonly object[] NoValues = new object[0];

        public int Count => slotOf.Count;

        /// A missing key throws KeyNotFoundException: Godot's editor and a debug build stop the GDScript function
        /// there (a release export goes on with null: GV.cs); use Get for d.get(k, def).
        public object this[string key]
        {
            get
            {
                if (slotOf.TryGetValue(Key(key), out int slot)) return values[slot];
                throw new KeyNotFoundException("Invalid access to property or key '" + key +
                                               "' on a base object of type 'Dictionary'.");
            }
            set
            {
                if (slotOf.TryGetValue(Key(key), out int slot)) values[slot] = value;
                else Append(key, value);
            }
        }

        /// A dictionary literal's entry, for C#'s { { "a", 1 }, { "b", 2 } }: a key twice is an error, as
        /// GDScript's parser makes it in a literal.
        public void Add(string key, object value)
        {
            if (slotOf.ContainsKey(Key(key))) throw new ArgumentException("Key \"" + key + "\" was already used in this dictionary.", nameof(key));
            Append(key, value);
        }

        /// d.get(key, def).
        public object Get(string key, object def = null) => slotOf.TryGetValue(Key(key), out int slot) ? values[slot] : def;

        public bool TryGetValue(string key, out object value)
        {
            if (slotOf.TryGetValue(Key(key), out int slot))
            {
                value = values[slot];
                return true;
            }
            value = null;
            return false;
        }

        public bool Has(string key) => slotOf.ContainsKey(Key(key));

        /// d.erase(key): true when the key was there.
        public bool Erase(string key)
        {
            if (!slotOf.TryGetValue(Key(key), out int slot)) return false;
            slotOf.Remove(key);
            keys[slot] = null;
            values[slot] = null;
            version++;
            if (slotOf.Count == 0) used = 0;
            else if (used > 16 && slotOf.Count < used / 2) Pack();
            return true;
        }

        public void Clear()
        {
            slotOf.Clear();
            Array.Clear(keys, 0, used);
            Array.Clear(values, 0, used);
            used = 0;
            version++;
        }

        public bool IsEmpty() => slotOf.Count == 0;

        /// d.keys(): a new list, in the dictionary's order.
        public List<string> Keys()
        {
            var list = new List<string>(slotOf.Count);
            for (int i = 0; i < used; i++)
            {
                if (keys[i] != null) list.Add(keys[i]);
            }
            return list;
        }

        /// d.values(): a new list, in the dictionary's order.
        public List<object> Values()
        {
            var list = new List<object>(slotOf.Count);
            for (int i = 0; i < used; i++)
            {
                if (keys[i] != null) list.Add(values[i]);
            }
            return list;
        }

        /// d.duplicate(deep): the same keys in the same order; deep copies the dictionaries and arrays inside
        /// too (Godot stops 101 levels down with "Max recursion reached" and an empty one there).
        public GDict Duplicate(bool deep = false) => deep ? GV.DeepDict(this, 0) : CopyWith(null, 0);

        /// d.merge(other, overwrite): other's entries in other's order; a key d has keeps d's value and place
        /// unless overwrite (then only the value changes). The values are not copied.
        public void Merge(GDict other, bool overwrite = false)
        {
            if (other == null) throw new ArgumentNullException(nameof(other));
            if (ReferenceEquals(other, this)) return;   // every key is there already: nothing changes
            for (int i = 0; i < other.used; i++)
            {
                string k = other.keys[i];
                if (k == null) continue;
                if (slotOf.TryGetValue(k, out int slot))
                {
                    if (overwrite) values[slot] = other.values[i];
                }
                else Append(k, other.values[i]);
            }
        }

        public IEnumerator<KeyValuePair<string, object>> GetEnumerator()
        {
            int seen = version;
            for (int i = 0; i < used; i++)
            {
                if (seen != version) throw new InvalidOperationException("The GDict changed while it was being enumerated.");
                string k = keys[i];
                if (k != null) yield return new KeyValuePair<string, object>(k, values[i]);
            }
            if (seen != version) throw new InvalidOperationException("The GDict changed while it was being enumerated.");
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        /// str(d), Godot's text: { "a": 1, "b": [2.5] }.
        public override string ToString() => GV.Str(this);

        // --- inside the runtime ---------------------------------------------------------------------------

        /// A copy with the same keys in the same order, each value through map (null: the value itself) with
        /// the given recursion count (GV's deep copy).
        internal GDict CopyWith(Func<object, int, object> map, int recursion)
        {
            var copy = new GDict(slotOf.Count);
            for (int i = 0; i < used; i++)
            {
                string k = keys[i];
                if (k == null) continue;
                copy.Append(k, map == null ? values[i] : map(values[i], recursion));
            }
            return copy;
        }

        static string Key(string key) => key ?? throw new ArgumentNullException(nameof(key), "GDict keys are strings, never null.");

        void Append(string key, object value)
        {
            if (used == keys.Length)
            {
                if (slotOf.Count < used) Pack();
                if (used == keys.Length)
                {
                    int size = keys.Length == 0 ? 4 : keys.Length * 2;
                    Array.Resize(ref keys, size);
                    Array.Resize(ref values, size);
                }
            }
            keys[used] = key;
            values[used] = value;
            slotOf[key] = used;
            used++;
            version++;
        }

        // Moves the entries down over the erased slots, keeping their order.
        void Pack()
        {
            int to = 0;
            for (int i = 0; i < used; i++)
            {
                string k = keys[i];
                if (k == null) continue;
                if (to != i)
                {
                    keys[to] = k;
                    values[to] = values[i];
                    slotOf[k] = to;
                }
                to++;
            }
            Array.Clear(keys, to, used - to);
            Array.Clear(values, to, used - to);
            used = to;
        }
    }
}
