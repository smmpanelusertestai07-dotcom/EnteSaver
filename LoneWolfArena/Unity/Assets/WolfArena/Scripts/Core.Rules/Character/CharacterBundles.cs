// Chars lane: the outfits as character_model.gd (BUNDLE_INFO, LEGENDARY_ID, BOT_BUNDLES, bundle_info, has_aura) and
// bundle_body.gd (key_of, BOT_BODIES_FROM, bot_bundles, pick_bot_bundle) list them, engine-free. The list itself is the
// table Looks; here what the drawn model and the arena ask of it: each outfit's body (a character of
// assets/character/meshy/ worn instead of character.glb's meshes), its lobby aura, and the outfits a bot may wear.
using System;
using System.Collections.Generic;

namespace WolfArena.Core.Rules.Character
{
    public static class CharacterBundles
    {
        /// BUNDLE_INFO's ids in the wardrobe's order.
        public static readonly string[] Ids = new List<string>(Looks.Ids).ToArray();

        /// LEGENDARY_ID: NIGHT ALPHA, the legendary outfit with the lobby aura (BUNDLE_INFO "aura").
        public const string LEGENDARY_ID = "wolf";

        /// BOT_BUNDLES: the outfits bots wear (all but NIGHT ALPHA, the players' own with its aura).
        public static readonly string[] BotBundles = Looks.ForBots(true);

        /// bundle_body.gd BOT_BODIES_FROM: the graphics level (HIGH) from which bots wear the outfits with a body too.
        public const int BOT_BODIES_FROM = 2;

        // bot_bundles below BOT_BODIES_FROM: BOT_BUNDLES without a body of their own, in their order
        static readonly string[] BotBundlesNoBody = Looks.ForBots(false);

        /// bundle_info(id).id: a known outfit's id, else ROOKIE's ("default": an older or newer game's id, a broken save).
        public static string Id(string id) => Looks.Of(id).Id;

        /// bundle_info(id).get("body", ""): the body the outfit wears ("" = its outfit in character.glb).
        public static string Body(string id) => Looks.Of(id).Body;

        /// has_aura(): the outfit has a lobby aura (NIGHT ALPHA).
        public static bool HasAura(string id) => string.Equals(Looks.Of(id).Effect, Looks.AURA, StringComparison.Ordinal);

        /// BundleBody.bot_bundles(graphics): BOT_BUNDLES from BOT_BODIES_FROM up, those without a body below it.
        public static string[] BotBundlesFor(int graphics) => graphics >= BOT_BODIES_FROM ? BotBundles : BotBundlesNoBody;

        /// BundleBody.pick_bot_bundle(rng, graphics): a bot's outfit, one randi of `rng` (arena.gd's _rng).
        public static string PickBotBundle(Pcg32 rng, int graphics)
        {
            string[] ids = BotBundlesFor(graphics);
            return ids[rng.Randi() % (uint)ids.Length];
        }

        /// <summary>
        /// The same one draw for a match in which others are dressed already, so that a man is told from the next one by his
        /// clothes: from the drawn outfit on, the first one that the fewest of his team, and among those the fewest of the
        /// others, wear. `team` and `others`: the outfits they wear (the Godot game draws them all alone: two of three
        /// team-mates could look like the player himself).
        /// </summary>
        public static string PickBotBundle(Pcg32 rng, int graphics, IReadOnlyList<string> team, IReadOnlyList<string> others)
        {
            string[] ids = BotBundlesFor(graphics);
            int from = (int)(rng.Randi() % (uint)ids.Length), best = from, least = int.MaxValue;
            for (int i = 0; i < ids.Length && least > 0; i++)
            {
                int at = (from + i) % ids.Length;
                int worn = Wear(team, ids[at]) * (others.Count + 1) + Wear(others, ids[at]);
                if (worn >= least)
                    continue;
                least = worn;
                best = at;
            }
            return ids[best];
        }

        // how many of them are drawn in the outfit `id`
        static int Wear(IReadOnlyList<string> some, string id)
        {
            int n = 0;
            for (int i = 0; i < some.Count; i++)
                if (string.Equals(Id(some[i]), id, StringComparison.Ordinal))
                    n++;
            return n;
        }
    }
}
