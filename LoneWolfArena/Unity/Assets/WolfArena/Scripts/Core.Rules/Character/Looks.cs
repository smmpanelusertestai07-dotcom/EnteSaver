// People lane: the looks a player can wear, in one table for the whole game (engine-free). The save (SaveTables), the drawn
// model and the bots (CharacterBundles, CharacterModel, TeamRules), the WARDROBE (WardrobeRules) and the social pages
// (SocialTexts) all read this one: a new look is one line here and its files.
// The first nine are the Godot game's, word for word and in its order: character_model.gd BUNDLE_INFO (id, name, rarity,
// text, body) and BOT_BUNDLES, lobby_wardrobe.gd OUTFIT_COLORS. The ones after them are this game's own.
// Tests: Tests/Core.Rules/Character/LooksTests.cs.
//
// THE IDS OF NEW LOOKS begin with w_ (a woman) or m_ (a man), then small letters, digits and _, at most ID_MAX characters.
// So a game that does not have a look yet still knows two things about it: that it is one, and whether it is a woman or a
// man. It shows our first woman or our first man for it, and it keeps the id (Keep): in the save, in the list of a group or
// a room, on a player's card, towards the match server. Any other id is none: the first look, as the Godot game has it.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Character
{
    /// <summary>The light in a look's clothes: where its body's glow picture (grey: Art/character/meshy/&lt;body&gt;_glow) is bright,
    /// in this colour, in soft bands that climb him (Character.shader, the branch of _EmissionEnergy). From MEDIUM up; in a match
    /// weaker and only near (CharacterModel.MATCH_GLOW, GLOW_OFF_M).</summary>
    public sealed class LookGlow
    {
        /// <summary>Its colour: one of Looks.LIGHTS.</summary>
        public readonly GColor Color;

        /// <summary>How bright it is where the picture is white (1: as the colour is written; over 1 it shines).</summary>
        public readonly float Energy;

        /// <summary>Its bands: how many a metre, how many climb past a place each second, and how much darker it is between
        /// them (0: no bands, 1: dark).</summary>
        public readonly float Bands, Speed, Depth;

        internal LookGlow(GColor color, float energy, float bands = 0f, float speed = 0f, float depth = 0f)
        {
            Color = color;
            Energy = energy;
            Bands = bands;
            Speed = speed;
            Depth = depth;
        }
    }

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

        /// <summary>How far each of its shoulders goes in where it stands without a gun (m): in the lobby, a group, the
        /// WARDROBE and on the result page, never in a match. The skeleton is one man's for everybody, so with the arms
        /// hanging down a woman's or a slim man's shoulders are too wide on it (CharacterModel.PagePose), and so are those of
        /// the five looks that are made of the pieces of character.glb. 0: as the clips have them, which the four bodies of the
        /// Godot game were made for.</summary>
        public readonly float ShouldersIn;

        /// <summary>The effect around it in the lobby and the WARDROBE, by its name (Looks.AURA); "": none.</summary>
        public readonly string Effect;

        /// <summary>What the others see of its light in a match, one short line for the WARDROBE; "": nothing.</summary>
        public readonly string InMatch;

        /// <summary>The light in its clothes; null: none, or its body's own picture has the colours in it (NIGHT ALPHA's, whose
        /// energy stands in manifest.json).</summary>
        public readonly LookGlow Glow;

        internal LookInfo(string id, string name, string rarity, string line, GColor color, char sex, string body, bool openSheets, int botPlace,
            float shouldersIn = 0f, string effect = "", string inMatch = "", LookGlow glow = null)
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
            ShouldersIn = shouldersIn;
            Effect = effect;
            InMatch = inMatch;
            Glow = glow;
        }
    }

    /// <summary>The table of the looks, in the wardrobe's order, and what is asked of it by id.</summary>
    public static class Looks
    {
        public const char WOMAN = 'w', MAN = 'm';

        /// <summary>The longest id of a look: what the match server passes on.</summary>
        public const int ID_MAX = 24;

        /// <summary>The words a look's Rarity may be.</summary>
        public static readonly ReadOnlyCollection<string> RARITIES = Array.AsReadOnly(new[] { "common", "rare", "epic", "legendary" });

        /// <summary>An Effect: blue fire around the fighter and a spirit wolf at his back (Game/World/LobbyAura.cs).</summary>
        public const string AURA = "aura";

        /// <summary>An Effect: the shadow of a kite, the bird, crosses him and its feathers turn down (LookFxKite.cs). What an
        /// effect does and what drives it: Game/World/LookFx.cs.</summary>
        public const string KITE = "kite";

        /// <summary>An Effect: one hit with the wrench, and water runs out over the plate (LookFxPump.cs).</summary>
        public const string PUMP = "pump";

        /// <summary>An Effect: rain round her, and rings from her headset (LookFxRadio.cs).</summary>
        public const string RADIO = "radio";

        /// <summary>An Effect: the hall goes dark, the lamps on her chest come on, and fireflies go round her (LookFxLamps.cs).</summary>
        public const string LAMPS = "lamps";

        /// <summary>The colours a look's light may have: a marigold, the teal of the flood, vermilion, a lamp's white.</summary>
        public static readonly GColor MARIGOLD = Rgb(0xF0 / 255f, 0xA2 / 255f, 0x1C / 255f), TEAL = Rgb(0x0F / 255f, 0xA6 / 255f, 0x9B / 255f),
            VERMILION = Rgb(0xE8 / 255f, 0x45 / 255f, 0x2C / 255f), LAMP_WHITE = Rgb(1f, 0.93f, 0.8f);

        /// <summary>The four.</summary>
        public static readonly ReadOnlyCollection<GColor> LIGHTS = Array.AsReadOnly(new[] { MARIGOLD, TEAL, VERMILION, LAMP_WHITE });

        /// <summary>Every look, in the wardrobe's order. The first is the one an id that names no look wears.</summary>
        public static readonly ReadOnlyCollection<LookInfo> All = Array.AsReadOnly(new[]
        {
            //           id         name            rarity       line                                               colour (red, green, blue)  sex  body       open   bots  shoulders in, effect, in a match, light
            new LookInfo("default", "ROOKIE",       "common",    "The classic starter look.",                       Rgb(0.80f, 0.82f, 0.86f), MAN, "",        false, 5,  0.036f),
            new LookInfo("desert",  "DESERT FOX",   "rare",      "Sun-baked tactical gear.",                        Rgb(0.88f, 0.67f, 0.38f), MAN, "",        false, 1,  0.036f),
            new LookInfo("neon",    "NEON STRIKER", "epic",      "Street style with a cyan edge.",                  Rgb(0.22f, 0.86f, 0.96f), MAN, "",        false, 2,  0.036f),
            new LookInfo("shadow",  "SHADOW OPS",   "epic",      "Silent black-ops kit.",                           Rgb(0.92f, 0.33f, 0.30f), MAN, "",        false, 3,  0.036f),
            new LookInfo("royal",   "ROYAL GOLD",   "legendary", "White and gold. Pure flex.",                      Rgb(1f, 0.74f, 0.18f),    MAN, "",        false, 4,  0.036f),
            new LookInfo("wolf",    "NIGHT ALPHA",  "legendary", "Black and neon blue. A spirit wolf at your back.", Rgb(0.20f, 0.56f, 1f),   MAN, "hero_75", false, 0,  effect: AURA,
                         inMatch: "The blue lines of the suit glow faintly."),
            new LookInfo("blaze",   "BLAZE RUNNER", "epic",      "White hood, orange fire. Always first in.",       Rgb(1f, 0.52f, 0.12f),    MAN, "orange",  true,  6),
            new LookInfo("phantom", "VOID PHANTOM", "legendary", "Silver hair, a dark visor, a violet glow.",       Rgb(0.70f, 0.36f, 1f),    MAN, "purple",  true,  7),
            new LookInfo("strike",  "GOLD STRIKE",  "epic",      "Black cap, gold lightning. Fast and loud.",       Rgb(1f, 0.85f, 0.12f),    MAN, "yellow",  true,  8),
            // the people of the flooded town: made for this game alone, free for everybody from the first day
            new LookInfo("w_jugnu", "JUGNU",        "epic",      "Climbs the power poles. Brings the light back.",  Rgb(0.76f, 0.88f, 0.23f), WOMAN, "jugnu", false, 9,  0.028f, LAMPS,
                         "The chest lamps and the strips glow faintly.", new LookGlow(MARIGOLD, 1.2f)),
            new LookInfo("w_koel",  "KOEL",         "epic",      "Reads the flood warnings. Still on air.",         Rgb(0.80f, 0.68f, 0.94f), WOMAN, "koel",  false, 10, 0.028f, RADIO,
                         "A small red lamp is lit on the radio.", new LookGlow(VERMILION, 1.25f)),
            new LookInfo("m_garaj", "GARAJ",        "epic",      "Keeps the last water pump running.",              Rgb(0.27f, 0.68f, 0.68f), MAN,   "garaj", false, 11, 0.036f, PUMP,
                         "Wet teal light runs up the overalls.", new LookGlow(TEAL, 0.75f, 0.7f, 0.2f, 0.75f)),
            new LookInfo("m_cheel", "CHEEL",        "epic",      "First to see the flood, from the water tank.",    Rgb(0.78f, 0.60f, 0.46f), MAN,   "cheel", false, 12, 0.036f, KITE,
                         "The cream edges of the poncho glow faintly.", new LookGlow(LAMP_WHITE, 0.55f, 0.9f, 0.16f, 0.4f)),
        });

        /// <summary>The ids, in the table's order.</summary>
        public static readonly ReadOnlyCollection<string> Ids = Array.AsReadOnly(IdsOf(All));

        static readonly Dictionary<string, LookInfo> byId = ById();

        // this game's own people, in the table's order
        static readonly LookInfo[] women = OwnOf(WOMAN), men = OwnOf(MAN);

        /// <summary>The light in the clothes of a body (LookInfo.Body), null when it has none of ours.</summary>
        public static LookGlow GlowOf(string body)
        {
            if (!string.IsNullOrEmpty(body))
                foreach (LookInfo l in All)
                    if (string.Equals(l.Body, body, StringComparison.Ordinal))
                        return l.Glow;
            return null;
        }

        /// <summary>The look with exactly this id (capitals and spaces count), null when there is none.</summary>
        public static LookInfo Find(string id) => id != null && byId.TryGetValue(id, out LookInfo l) ? l : null;

        /// <summary>Whether an id is one of a newer game's looks: written as ours are (w_ or m_, then small letters, digits and
        /// _, at most ID_MAX characters in all) and not in this game's table.</summary>
        public static bool Newer(string id)
        {
            if (id == null || id.Length < 3 || id.Length > ID_MAX || id[1] != '_' || (id[0] != WOMAN && id[0] != MAN))
                return false;
            for (int i = 2; i < id.Length; i++)
            {
                char c = id[i];
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_'))
                    return false;
            }
            return Find(id) == null;
        }

        /// <summary>What this game saves and passes on for an id from outside: the id itself for a look it has and for a newer
        /// game's (Newer), the first look's for anything else.</summary>
        public static string Keep(string id) => Find(id) != null || Newer(id) ? id : All[0].Id;

        /// <summary>The look shown for an id: its own; for a newer game's look the first woman or the first man of ours whose id
        /// begins as its does; null for anything else.</summary>
        public static LookInfo Named(string id)
        {
            LookInfo own = Find(id);
            if (own != null || !Newer(id))
                return own;
            LookInfo[] some = id[0] == WOMAN ? women : men;
            return some.Length > 0 ? some[0] : All[0];
        }

        /// <summary>The look an id wears (Named), or the first one for an id that names none.</summary>
        public static LookInfo Of(string id) => Named(id) ?? All[0];

        /// <summary>The id of the look a new player begins with, from two chance numbers: one of our own people, a woman for an
        /// even `coin` and a man for an odd one, and with `pick` each of the women, or of the men, as likely as the next.</summary>
        public static string First(uint coin, uint pick)
        {
            LookInfo[] some = (coin & 1u) == 0u ? women : men;
            return some.Length > 0 ? some[(int)(pick % (uint)some.Length)].Id : All[0].Id;
        }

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

        static LookInfo[] OwnOf(char sex)
        {
            var some = new List<LookInfo>();
            foreach (LookInfo l in All)
                if (l.Id[0] == sex && l.Id.Length > 2 && l.Id[1] == '_')
                    some.Add(l);
            return some.ToArray();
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
