// Wardrobe lane: WARDROBE's rules without a screen, on main (63d87e2): scripts/lobby_wardrobe.gd's constants and texts
// (CARD_SIZE, OUTFIT_COLORS, KINDS, POSE_INFO, POSE_SIZE, outfit_color, the node names of its walkthrough), game.gd's
// LOBBY_POSES, VICTORY_POSES and lobby_pose_clip, character_model.gd BUNDLE_INFO's names and lines and LOBBY_GESTURES, and
// lobby.gd's WARD_X and _in_drag_zone with the wardrobe open. The screen is Wardrobe.cs.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>
    /// WARDROBE's rules: what it lists (every outfit in BUNDLE_INFO's order, the lobby's and the victory's poses), what
    /// each item is called and says, each outfit's own colour, the names of its nodes, where a drag turns the hero while
    /// it is open, and what a LOBBY POSE has the hero do (lobby_pose_clip). Static, so EditMode tests check them word for
    /// word.
    /// </summary>
    public static class WardrobeRules
    {
        /// <summary>A card: an outfit's, a pose's, an emote's.</summary>
        public static readonly Vector2 CARD_SIZE = new Vector2(127f, 163f);

        /// <summary>Where he stands, a share of the screen's width: in the middle of what the list leaves free, whose right end is
        /// `listEnd` (COL_RIGHT; the emotes' list is narrower). Not as lobby.gd (WARD_X 0.78).</summary>
        public static double WardX(double aspect, float listEnd)
        {
            double width = PAGE_H * aspect;
            return (listEnd + width) * 0.5 / width;
        }

        /// <summary>The page's height (units).</summary>
        public const float PAGE_H = 720f;

        /// <summary>The layer's fade in: modulate:a from 0 to 1 over 0.2 s.</summary>
        public const float FADE_S = 0.2f;

        /// <summary>The page's name, beside the X.</summary>
        public const string TITLE = "VAULT";

        /// <summary>EQUIP and what it turns into on the equipped item; the info strip's mark of the equipped item.</summary>
        public const string EQUIP = "EQUIP";
        public const string EQUIPPED = "EQUIPPED";

        // ---------------------------------------------------------------- the layout (open)

        /// <summary>The words of the kinds down the left edge.</summary>
        public static readonly Vector2 TABS_AT = new Vector2(0f, 62f);
        public const int TABS_GAP = 34;
        public static readonly Vector2 TAB_SIZE = new Vector2(177f, 51f);
        public const int TAB_FONT = 22;

        /// <summary>The darker column behind the words, how strong.</summary>
        public const float TABS_SHADE = 0.72f;

        /// <summary>The small signs beside the words: what the open kind has.</summary>
        public static readonly Vector2 SIGNS_AT = new Vector2(181f, 62f);
        public static readonly Vector2 SIGN_SIZE = new Vector2(74f, 75f);
        public const int SIGNS_GAP = 10;

        /// <summary>The list: three cards beside each other, from here down to the page's foot.</summary>
        public const int GRID_GAP = 8;
        public const float LIST_BAR = 8f;
        public const float COL_LEFT = 261f;
        public const float COL_RIGHT = COL_LEFT + 3f * 127f + 2f * GRID_GAP + LIST_BAR;
        public const float COL_TOP = 62f;
        public const float COL_BOTTOM = -14f;

        /// <summary>The strip with the shown one's name, right of the list, beside his feet; a pose's line under it.</summary>
        public const float STRIP_LEFT = 5f, STRIP_TOP = 519f;
        public static readonly Vector2 STRIP_SIZE = new Vector2(230f, 28f);
        public const int NAME_FONT = 20, LINE_FONT = 17;

        /// <summary>The word on the card of a look that is new (NewLooks).</summary>
        public const string NEW = "NEW";

        /// <summary>EQUIP, bottom right (the row's offsets from the corner).</summary>
        public static readonly Rect ROW_OFFSETS = Rect.MinMaxRect(-178f, -100f, -23f, -54f);
        public static readonly Vector2 EQUIP_SIZE = new Vector2(155f, 46f);
        public const int EQUIP_FONT = 22;

        // ---------------------------------------------------------------- the items' drawing

        /// <summary>A card's ground.</summary>
        public static readonly Color ITEM_BG = new Color(0x05 / 255f, 0x03 / 255f, 0x08 / 255f, 1f);

        /// <summary>A card: the part of the outfit's picture that is over the whole card, from the cap to the knees (shares of its 300 x
        /// 400), how strong the light of its rarity is behind it, and that light's line at the card's foot.</summary>
        public static readonly Rect CARD_PART = new Rect(8f / 300f, 0f, 284f / 300f, 364f / 400f);
        public const float GLOW_A = 0.5f;
        public const float BAR_H = 4f, FRAME = 2f;

        /// <summary>The worn one's corner with its tick.</summary>
        public const float CARD_TICK = 22f;

        /// <summary>The colours of a rarity: its line's first part and the rest of it, the strip's ground from its left to its right.</summary>
        public readonly struct RarityLook
        {
            public readonly Color Bright, Rest, Left, Right;

            public RarityLook(uint bright, uint rest, uint left, uint right)
            {
                Bright = Of(bright);
                Rest = Of(rest);
                Left = Of(left);
                Right = Of(right);
            }

            static Color Of(uint c) => new Color((c >> 16) / 255f, (c >> 8 & 255u) / 255f, (c & 255u) / 255f, 1f);
        }

        static readonly RarityLook common = new RarityLook(0xBBB198, 0x817662, 0x5A5348, 0x37342F), rare = new RarityLook(0x04A5C1, 0x007199, 0x0A4C66, 0x1D3542),
            epic = new RarityLook(0xF640F5, 0x9A1CF1, 0x591785, 0x342544), legendary = new RarityLook(0xFAD52E, 0xF19B24, 0x905909, 0x584A49);

        /// <summary>The colours of a rarity by its word in the table of looks; anything else: the plain ones.</summary>
        public static RarityLook Rarity(string word)
        {
            switch (word)
            {
                case "rare": return rare;
                case "epic": return epic;
                case "legendary": return legendary;
                default: return common;
            }
        }

        /// <summary>The rarity of an emote (they are all alike).</summary>
        public const string EMOTE_RARITY = "rare";

        // ---------------------------------------------------------------- the outfits

        /// <summary>OUTFIT_COLORS: "Each outfit's own accent (card glow and bar, its name in the lobby): a colour that goes
        /// with the clothes, not a rank."</summary>
        public static readonly ReadOnlyDictionary<string, Color> OUTFIT_COLORS = ColorsOfLooks();

        /// <summary>character_model.gd BUNDLE_INFO's name, rarity and line of each outfit, in its order (the table Looks).</summary>
        public static readonly ReadOnlyCollection<(string id, string name, string rarity, string line)> OUTFITS = TextsOfLooks();

        /// <summary>WARDROBE > OUTFIT's cards in their order: the people made for this game first (Looks: w_ and m_), then the
        /// Godot game's nine as they were.</summary>
        public static readonly ReadOnlyCollection<(string id, string name)> CARDS = CardsOfLooks();

        static ReadOnlyCollection<(string id, string name)> CardsOfLooks()
        {
            var own = new List<(string id, string name)>();
            var others = new List<(string id, string name)>();
            foreach (LookInfo l in Looks.All)
                (l.Id.Length > 2 && l.Id[1] == '_' ? own : others).Add((l.Id, l.Name));
            own.AddRange(others);
            return own.AsReadOnly();
        }

        static ReadOnlyDictionary<string, Color> ColorsOfLooks()
        {
            var colors = new Dictionary<string, Color>(StringComparer.Ordinal);
            foreach (LookInfo l in Looks.All)
                colors.Add(l.Id, new Color(l.Color.r, l.Color.g, l.Color.b, l.Color.a));
            return new ReadOnlyDictionary<string, Color>(colors);
        }

        static ReadOnlyCollection<(string id, string name, string rarity, string line)> TextsOfLooks()
        {
            var texts = new List<(string id, string name, string rarity, string line)>();
            foreach (LookInfo l in Looks.All)
                texts.Add((l.Id, l.Name, l.Rarity, l.Line));
            return texts.AsReadOnly();
        }

        /// <summary>outfit_color: an outfit's accent colour (OUTFIT_COLORS; the plain text colour for an unknown id).</summary>
        public static Color OutfitColor(string id) => Looks.Named(id) is LookInfo l ? OUTFIT_COLORS[l.Id] : UiKit.TEXT;

        /// <summary>CharacterModel.bundle_info(id)'s name and line: the outfit with exactly that id, else the first
        /// (ROOKIE).</summary>
        public static (string name, string line) OutfitInfo(string id)
        {
            LookInfo l = Looks.Of(id);
            return (l.Name, l.Line);
        }

        // ---------------------------------------------------------------- the categories and the poses

        /// <summary>The kind of the emotes' page.</summary>
        public const string EMOTES = "emotes";

        /// <summary>The kinds down the left, with their words. POSTURE has two: how he stands in the lobby, and after a win (SignsOf).</summary>
        public static readonly ReadOnlyCollection<(string kind, string caption)> KINDS = Array.AsReadOnly(new[]
        {
            ("outfit", "FASHION"),
            (EMOTES, "EMOTE"),
            ("lobby", "POSTURE"),
        });

        /// <summary>
        /// game.gd LOBBY_POSES: what WARDROBE > LOBBY POSE offers, "" the game's own (AT EASE), "random" a gesture now
        /// and then: the profile's own list (GameState.LOBBY_POSES), so a saved RANDOM is kept at the next load.
        /// </summary>
        /// <summary>The kinds the signs beside the words open, for the word that is open.</summary>
        public static IReadOnlyList<string> SignsOf(string kind) => IsPose(kind) ? POSES : kind == EMOTES ? EMOTES_ALONE : OUTFITS_ALONE;

        static readonly string[] POSES = { "lobby", "victory" }, EMOTES_ALONE = { EMOTES }, OUTFITS_ALONE = { "outfit" };

        public static bool IsPose(string kind) => kind == "lobby" || kind == "victory";

        /// <summary>The word that is open for a kind.</summary>
        public static string WordOf(string kind) => IsPose(kind) ? "lobby" : kind;

        public static readonly ReadOnlyCollection<string> LOBBY_POSES = GameState.LOBBY_POSES;

        /// <summary>game.gd VICTORY_POSES: what WARDROBE > VICTORY POSE offers, "" the game's own choice (GameState's).</summary>
        public static readonly ReadOnlyCollection<string> VICTORY_POSES = GameState.VICTORY_POSES;

        /// <summary>character_model.gd LOBBY_GESTURES: the lobby's gesture clips.</summary>
        public static readonly ReadOnlyCollection<string> LOBBY_GESTURES = Array.AsReadOnly(new[] { "lobby_hip", "lobby_shift", "lobby_look" });

        /// <summary>POSE_INFO: each pose's name and line ("" = the game's choice), per category.</summary>
        public static readonly ReadOnlyDictionary<string, ReadOnlyDictionary<string, (string name, string line)>> POSE_INFO =
            new ReadOnlyDictionary<string, ReadOnlyDictionary<string, (string name, string line)>>(
                new Dictionary<string, ReadOnlyDictionary<string, (string name, string line)>>(StringComparer.Ordinal)
                {
                    {
                        "lobby", Poses(
                            ("", "AT EASE", "The weight on one leg, arms loose."),
                            ("random", "RANDOM", "A new gesture now and then."),
                            ("lobby_hip", "HAND ON HIP", "A hand on the hip."),
                            ("lobby_shift", "WEIGHT SHIFT", "From one foot to the other."),
                            ("lobby_look", "LOOK AROUND", "A look round the yard."),
                            (CharacterClips.STANCE, "STAND TALL", "Tall and calm, eyes front."))
                    },
                    {
                        "victory", Poses(
                            ("", "THE GAME'S CHOICE", "The results pick the pose."),
                            ("victory", "CHEER", "Both arms up after a win."),
                            ("victory_pose", "FIST UP", "A fist up, a hand on the hip."))
                    },
                });

        static ReadOnlyDictionary<string, (string name, string line)> Poses(params (string clip, string name, string line)[] list)
        {
            var d = new Dictionary<string, (string name, string line)>(StringComparer.Ordinal);
            foreach (var p in list)
                d[p.clip] = (p.name, p.line);
            return new ReadOnlyDictionary<string, (string name, string line)>(d);
        }

        /// <summary>The poses a category offers in its order (LOBBY_POSES for "lobby", else VICTORY_POSES).</summary>
        public static ReadOnlyCollection<string> PosesOf(string kind) =>
            string.Equals(kind, "lobby", StringComparison.Ordinal) ? LOBBY_POSES : VICTORY_POSES;

        /// <summary>POSE_INFO[kind].get(clip, [clip.to_upper(), ""]): a pose's name and line; an unknown one its clip in
        /// capitals and no line.</summary>
        public static (string name, string line) PoseInfo(string kind, string clip)
        {
            clip ??= "";
            if (kind != null && POSE_INFO.TryGetValue(kind, out var poses) && poses.TryGetValue(clip, out var info))
                return info;
            return (GStr.ToUpper(clip), "");
        }

        /// <summary>
        /// game.gd lobby_pose_clip(v): "What a LOBBY POSE value (LOBBY_POSES) has the hero do
        /// (CharacterModel.pose_choice): "" stands tall (CharacterModel.STANCE), "random" makes a random gesture now and
        /// then (""), a gesture clip is itself." Not as Godot: "" stands at ease (CharacterClips.EASY), and STAND TALL has an id
        /// of its own, its clip's.
        /// </summary>
        public static string LobbyPoseClip(string v)
        {
            if (string.IsNullOrEmpty(v))
                return CharacterClips.EASY;
            return string.Equals(v, "random", StringComparison.Ordinal) ? "" : v;
        }

        /// <summary>CharacterModel.LOBBY_GESTURES.has(clip).</summary>
        public static bool IsGesture(string clip) => clip != null && LOBBY_GESTURES.Contains(clip);

        /// <summary>
        /// _sanitize_profile's line for the two pose keys (game.gd): a known value (LOBBY_POSES for "lobby_pose",
        /// VICTORY_POSES for "victory_pose", strings only) is kept, anything else reads as "" (the game's own).
        /// </summary>
        public static string KeptPose(string key, object v)
        {
            var known = string.Equals(key, "lobby_pose", StringComparison.Ordinal) ? LOBBY_POSES : VICTORY_POSES;
            return v is string s && known.Contains(s) ? s : "";
        }

        // ---------------------------------------------------------------- node names (the walkthrough's)

        /// <summary>The wardrobe layer.</summary>
        public const string LAYER_NODE = "Wardrobe";

        /// <summary>WardTab_&lt;kind&gt;: a category's side tab.</summary>
        public static string TabNode(string kind) => "WardTab_" + kind;
        /// <summary>A sign's name; the first of a word's signs has its own, as the word has the kind's.</summary>
        public static string SignNode(string kind) => (kind == "victory" ? "WardTab_" : "WardSign_") + kind;

        /// <summary>Bundle_&lt;id&gt;: an outfit's card.</summary>
        public static string CardNode(string id) => "Bundle_" + id;

        /// <summary>Pose_&lt;clip&gt;: a pose's tile; the game's own ("") is Pose_stance under LOBBY POSE (STAND TALL)
        /// and Pose_random under VICTORY POSE (the game's choice).</summary>
        public static string PoseNode(string kind, string clip) =>
            "Pose_" + (!string.IsNullOrEmpty(clip) ? clip : (string.Equals(kind, "lobby", StringComparison.Ordinal) ? "stance" : "random"));

        // ---------------------------------------------------------------- the drag (lobby.gd _in_drag_zone)

        /// <summary>lobby.gd _in_drag_zone with the wardrobe open: "Where a drag turns the character": right of the items,
        /// clear of the top bar and of EQUIP (`p` in pixels of a `vs` screen, from its top left).</summary>
        /// <summary>Where a finger turns him: right of the list, from the page's top bar down to EQUIP; on the emotes' page between the
        /// wheel's two halves, `beside` units to each side of him (0: up to the edge). `p` on a canvas of `vs`, `listEnd` in units.</summary>
        public static bool InDragZone(Vector2 p, Vector2 vs, float listEnd, float beside)
        {
            float unit = vs.y / PAGE_H, y = p.y / vs.y;
            if (y <= 0.1f || y >= 0.86f || p.x <= (listEnd + 8f) * unit)
                return false;
            return beside <= 0f || Mathf.Abs(p.x - (float)WardX(vs.x / vs.y, listEnd) * vs.x) < beside * unit;
        }
    }
}
