// Chars lane: the outfits as character_model.gd (BUNDLE_INFO, LEGENDARY_ID, BOT_BUNDLES, bundle_info, has_aura) and
// bundle_body.gd (key_of, BOT_BODIES_FROM, bot_bundles, pick_bot_bundle) list them, engine-free. The wardrobe's order and
// names are the data lane's tables (SaveTables.BUNDLE_INFO_IDS, SaveTables.BundleInfoId); here what the drawn model and
// the arena need: each outfit's body (a character of assets/character/meshy/ worn instead of character.glb's meshes),
// its lobby aura, and the outfits a bot may wear.
using System;

namespace WolfArena.Core.Rules.Character
{
    public static class CharacterBundles
    {
        /// BUNDLE_INFO's ids in the wardrobe's order.
        public static readonly string[] Ids = { "default", "desert", "neon", "shadow", "royal", "wolf", "blaze", "phantom", "strike" };

        /// BUNDLE_INFO "body": the body of each outfit in Ids' order ("" = its outfit in character.glb).
        static readonly string[] Bodies = { "", "", "", "", "", "hero_75", "orange", "purple", "yellow" };

        /// LEGENDARY_ID: NIGHT ALPHA, the legendary outfit with the lobby aura (BUNDLE_INFO "aura").
        public const string LEGENDARY_ID = "wolf";

        /// BOT_BUNDLES: the outfits bots wear (all but NIGHT ALPHA, the players' own with its aura).
        public static readonly string[] BotBundles = { "desert", "neon", "shadow", "royal", "default", "blaze", "phantom", "strike" };

        /// bundle_body.gd BOT_BODIES_FROM: the graphics level (HIGH) from which bots wear the outfits with a body too.
        public const int BOT_BODIES_FROM = 2;

        // bot_bundles below BOT_BODIES_FROM: BOT_BUNDLES without a body of their own, in their order
        static readonly string[] BotBundlesNoBody = { "desert", "neon", "shadow", "royal", "default" };

        /// bundle_info(id).id: a known outfit's id, else ROOKIE's ("default": an older or newer game's id, a broken save).
        public static string Id(string id) => Array.IndexOf(Ids, id) >= 0 ? id : Ids[0];

        /// bundle_info(id).get("body", ""): the body the outfit wears ("" = its outfit in character.glb).
        public static string Body(string id) => Bodies[Array.IndexOf(Ids, Id(id))];

        /// has_aura(): the outfit has a lobby aura (NIGHT ALPHA).
        public static bool HasAura(string id) => string.Equals(Id(id), LEGENDARY_ID, StringComparison.Ordinal);

        /// BundleBody.bot_bundles(graphics): BOT_BUNDLES from BOT_BODIES_FROM up, those without a body below it.
        public static string[] BotBundlesFor(int graphics) => graphics >= BOT_BODIES_FROM ? BotBundles : BotBundlesNoBody;

        /// BundleBody.pick_bot_bundle(rng, graphics): a bot's outfit, one randi of `rng` (arena.gd's _rng).
        public static string PickBotBundle(Pcg32 rng, int graphics)
        {
            string[] ids = BotBundlesFor(graphics);
            return ids[rng.Randi() % (uint)ids.Length];
        }
    }
}
