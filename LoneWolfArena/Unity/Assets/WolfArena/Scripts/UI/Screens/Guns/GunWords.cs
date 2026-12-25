// Guns lane: what each gun is for, in words. One table, for the page GUNS and for the gun pick before a match.
using System;
using System.Collections.Generic;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.UI
{
    /// <summary>
    /// A gun in a few words (Short: five at most, for the gun pick) and in one line of advice (the page GUNS), by its id, and the
    /// classes in the page's order. No number and no gun's name stands here: numbers are GunFacts', the name is the
    /// table's (WeaponDef.Name). GunWordsTests holds each word that claims something against the numbers.
    /// </summary>
    public static class GunWords
    {
        static readonly Dictionary<string, (string brief, string advice)> WORDS =
            new Dictionary<string, (string brief, string advice)>(StringComparer.Ordinal)
        {
            ["ar"] = ("LIGHT, STEADY, EASY", "GOOD AT EVERY DISTANCE. START WITH THIS ONE."),
            ["ak"] = ("HARD HITS, IT CLIMBS", "FEWER HITS TO WIN. FIRE IN SHORT BURSTS."),
            ["groza"] = ("HARD HITS, LITTLE KICK", "KEEP THE TRIGGER DOWN: IT STAYS WHERE YOU AIM."),
            ["smg"] = ("RUN IN, FIRE FAST", "BEST UP CLOSE. FROM FAR AWAY IT IS WEAK."),
            ["bizon"] = ("LONG BURSTS, UP CLOSE", "EASY TO HOLD STILL. STAY NEAR THE ENEMY."),
            ["lever"] = ("TWO SHOTS, VERY CLOSE", "WIN WITH TWO QUICK SHOTS, THEN RELOAD IN COVER."),
            ["sg"] = ("DOORS AND CORNERS", "WAIT AT A CORNER. ACROSS THE HALL IT IS WEAK."),
            ["sks"] = ("TAP, TAP, FROM FAR", "ONE TAP, ONE BULLET. A HEAD SHOT ENDS THE FIGHT."),
            ["sniper"] = ("STAND STILL, ONE SHOT", "USE THE SCOPE. A HEAD SHOT ENDS THE FIGHT."),
            ["kar98k"] = ("QUICK SCOPE, SLOW RELOAD", "A HEAD SHOT ENDS THE FIGHT. RELOAD BEHIND COVER."),
            ["pistol"] = ("SMALL GUN, BIG HIT", "WAIT BETWEEN SHOTS. A HEAD SHOT ENDS THE FIGHT."),
            ["m1917"] = ("QUICK SHOTS, UP CLOSE", "TAP FAST AND STAY NEAR THE ENEMY."),
            ["sidearm"] = ("ALWAYS ON YOUR HIP", "EVERYONE CARRIES IT. DRAW IT WHEN THE BIG GUN IS EMPTY."),
        };

        /// <summary>The classes from the top of the page down: the table's short word (WeaponDef.Class) and the page's.</summary>
        public static readonly IReadOnlyList<(string of, string word)> CLASSES = Array.AsReadOnly(new[]
        {
            ("AR", "RIFLE"), ("SMG", "SMG"), ("SG", "SHOTGUN"), ("DMR", "MARKSMAN"), ("SNIPER", "SNIPER"), ("PISTOL", "PISTOL"),
        });

        /// <summary>What it is for, in five words at most ("" for a gun without words).</summary>
        public static string Short(string id) => id != null && WORDS.TryGetValue(id, out var w) ? w.brief : "";

        /// <summary>How to use it, in one line ("" for a gun without words).</summary>
        public static string Advice(string id) => id != null && WORDS.TryGetValue(id, out var w) ? w.advice : "";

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
