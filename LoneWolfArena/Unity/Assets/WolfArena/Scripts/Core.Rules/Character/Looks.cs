// People lane: the looks a player can wear, in one table for the whole game (engine-free). The save (SaveTables), the drawn
// model and the bots (CharacterBundles, CharacterModel, TeamRules), the WARDROBE (WardrobeRules) and the social pages
// (SocialTexts) all read this one: a new look is one line here and its files.
// The first nine are the Godot game's, word for word and in its order: character_model.gd BUNDLE_INFO (id, name, rarity,
// text, body) and BOT_BUNDLES, lobby_wardrobe.gd OUTFIT_COLORS. Tests: Tests/Core.Rules/Character/LooksTests.cs.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Character
{
    /// <summary>One look: a line of the table Looks.</summary>
    public sealed class LookInfo
    {
        /// <summary>Its id: saved, and sent to other players. Never changed and never given to another look.</summary>
        public readonly string Id;

        /// <summary>Its name on the screen, and the one line under it.</summary>
        public readonly string Name, Line;

        /// <summary>The word for how special it looks (it costs nothing and gives nothing): Looks.RARITIES.</summary>
        public readonly string Rarity;

        /// <summary>The colour of its name and of its card.</summary>
        public readonly GColor Color;

        /// <summary>Looks.WOMAN or Looks.MAN.</summary>
        public readonly char Sex;

        /// <summary>The body it wears, a key of Art/character/meshy/manifest.json ("" = its pieces of character.glb).</summary>
        public readonly string Body;

        /// <summary>Its body has open sheets (cloth without an inside), so both sides of them are drawn.</summary>
        public readonly bool OpenSheets;

        /// <summary>Its place, from 1, in the list a bot's look is picked from; 0: no bot wears it.</summary>
        public readonly int BotPlace;

        internal LookInfo(string id, string name, string rarity, string line, GColor color, char sex, string body, bool openSheets, int botPlace)
        {
            Id = id;
            Name = name;
            Rarity = rarity;
            Line = line;
            Color = color;
            Sex = sex;
            Body = body;
            OpenSheets = openSheets;
            BotPlace = botPlace;
        }
    }

    /// <summary>The table of the looks, in the wardrobe's order, and what is asked of it by id.</summary>
    public static class Looks
    {
        public const char WOMAN = 'w', MAN = 'm';

        /// <summary>The words a look's Rarity may be.</summary>
        public static readonly ReadOnlyCollection<string> RARITIES = Array.AsReadOnly(new[] { "common", "rare", "epic", "legendary" });

        /// <summary>Every look, in the wardrobe's order. The first is the one an unknown id wears.</summary>
        public static readonly ReadOnlyCollection<LookInfo> All = Array.AsReadOnly(new[]
        {
            //           id         name            rarity       line                                               colour (red, green, blue)  sex  body       open   bots
            new LookInfo("default", "ROOKIE",       "common",    "The classic starter look.",                       Rgb(0.80f, 0.82f, 0.86f), MAN, "",        false, 5),
            new LookInfo("desert",  "DESERT FOX",   "rare",      "Sun-baked tactical gear.",                        Rgb(0.88f, 0.67f, 0.38f), MAN, "",        false, 1),
            new LookInfo("neon",    "NEON STRIKER", "epic",      "Street style with a cyan edge.",                  Rgb(0.22f, 0.86f, 0.96f), MAN, "",        false, 2),
            new LookInfo("shadow",  "SHADOW OPS",   "epic",      "Silent black-ops kit.",                           Rgb(0.92f, 0.33f, 0.30f), MAN, "",        false, 3),
            new LookInfo("royal",   "ROYAL GOLD",   "legendary", "White and gold. Pure flex.",                      Rgb(1f, 0.74f, 0.18f),    MAN, "",        false, 4),
            new LookInfo("wolf",    "NIGHT ALPHA",  "legendary", "Black and neon blue. A spirit wolf at your back.", Rgb(0.20f, 0.56f, 1f),   MAN, "hero_75", false, 0),
            new LookInfo("blaze",   "BLAZE RUNNER", "epic",      "White hood, orange fire. Always first in.",       Rgb(1f, 0.52f, 0.12f),    MAN, "orange",  true,  6),
            new LookInfo("phantom", "VOID PHANTOM", "legendary", "Silver hair, a dark visor, a violet glow.",       Rgb(0.70f, 0.36f, 1f),    MAN, "purple",  true,  7),
            new LookInfo("strike",  "GOLD STRIKE",  "epic",      "Black cap, gold lightning. Fast and loud.",       Rgb(1f, 0.85f, 0.12f),    MAN, "yellow",  true,  8),
        });

        /// <summary>The ids, in the table's order.</summary>
        public static readonly ReadOnlyCollection<string> Ids = Array.AsReadOnly(IdsOf(All));

        static readonly Dictionary<string, LookInfo> byId = ById();

        /// <summary>The look with exactly this id (capitals and spaces count), null when there is none.</summary>
        public static LookInfo Find(string id) => id != null && byId.TryGetValue(id, out LookInfo l) ? l : null;

        /// <summary>The look an id wears: its own, or the first one for an id this game does not know.</summary>
        public static LookInfo Of(string id) => Find(id) ?? All[0];

        /// <summary>The ids of the looks a bot may wear, in the order it is picked from (LookInfo.BotPlace); `bodies`: also the
        /// ones that wear a body of their own.</summary>
        public static string[] ForBots(bool bodies)
        {
            var some = new List<LookInfo>();
            foreach (LookInfo l in All)
                if (l.BotPlace > 0 && (bodies || l.Body.Length == 0))
                    some.Add(l);
            some.Sort((a, b) => a.BotPlace.CompareTo(b.BotPlace));
            return IdsOf(some);
        }

        static string[] IdsOf(IList<LookInfo> some)
        {
            var ids = new string[some.Count];
            for (int i = 0; i < ids.Length; i++)
                ids[i] = some[i].Id;
            return ids;
        }

        static Dictionary<string, LookInfo> ById()
        {
            var all = new Dictionary<string, LookInfo>(StringComparer.Ordinal);
            foreach (LookInfo l in All)
                all.Add(l.Id, l);
            return all;
        }

        static GColor Rgb(float r, float g, float b) => new GColor(r, g, b, 1f);
    }
}
