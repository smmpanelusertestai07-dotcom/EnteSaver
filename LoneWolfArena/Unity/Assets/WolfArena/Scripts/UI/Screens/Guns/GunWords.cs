// Guns lane: the kinds of guns, in the words of the page GUNS.
using System;
using System.Collections.Generic;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.UI
{
    /// <summary>The classes of the page GUNS in its order, and the guns of each. A gun's name is the table's (WeaponDef.Name).</summary>
    public static class GunWords
    {
        /// <summary>The classes from the top of the page down: the table's short word (WeaponDef.Class) and the page's.</summary>
        public static readonly IReadOnlyList<(string of, string word)> CLASSES = Array.AsReadOnly(new[]
        {
            ("AR", "RIFLE"), ("SMG", "SMG"), ("SG", "SHOTGUN"), ("DMR", "MARKSMAN"), ("SNIPER", "SNIPER"), ("PISTOL", "PISTOL"),
        });

        /// <summary>The place of `id`'s class in CLASSES (0 for a class that is not there).</summary>
        public static int ClassOf(string id)
        {
            string of = Weapons.DefOrDefault(id).Class;
            for (int i = 0; i < CLASSES.Count; i++)
                if (string.Equals(CLASSES[i].of, of, StringComparison.Ordinal))
                    return i;
            return 0;
        }

        /// <summary>The guns of CLASSES[k], in the table's order.</summary>
        public static List<string> GunsOf(int k)
        {
            var guns = new List<string>();
            foreach (string id in Weapons.GunIds())
                if (ClassOf(id) == k)
                    guns.Add(id);
            return guns;
        }
    }
}
