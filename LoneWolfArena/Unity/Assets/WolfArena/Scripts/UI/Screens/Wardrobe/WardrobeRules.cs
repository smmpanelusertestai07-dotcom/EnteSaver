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
        /// <summary>CARD_SIZE: an outfit card.</summary>
        public static readonly Vector2 CARD_SIZE = new Vector2(168f, 156f);

        /// <summary>POSE_SIZE: a pose tile.</summary>
        public static readonly Vector2 POSE_SIZE = new Vector2(258f, 96f);

        /// <summary>lobby.gd WARD_X: where the hero stands on the screen while the wardrobe is open (a share of its width;
        /// the camera's x follows the screen's aspect), and the tag's anchor under him.</summary>
        public const float WARD_X = 0.78f;

        /// <summary>The layer's fade in: modulate:a from 0 to 1 over 0.2 s.</summary>
        public const float FADE_S = 0.2f;

        /// <summary>The page's line top left.</summary>
        public const string NOTE = "EVERYTHING IS FREE AND UNLOCKED";

        /// <summary>The page frame's title beside its X.</summary>
        public const string TITLE = "WARDROBE";

        /// <summary>EQUIP and what it turns into on the equipped item; the info strip's mark of the equipped item.</summary>
        public const string EQUIP = "EQUIP";
        public const string EQUIPPED = "EQUIPPED";

        // ---------------------------------------------------------------- the layout (open)

        /// <summary>The note's place (position) and height (custom_minimum_size.y).</summary>
        public static readonly Vector2 NOTE_AT = new Vector2(26f, 22f);
        public const float NOTE_H = 36f;
        public const int NOTE_FONT = 15;

        /// <summary>WardTabs: down the left from (26, 74), 8 px apart; each tab 150 x 58, its caption 18 px.</summary>
        public static readonly Vector2 TABS_AT = new Vector2(26f, 74f);
        public const int TABS_GAP = 8;
        public static readonly Vector2 TAB_SIZE = new Vector2(150f, 58f);
        public const int TAB_FONT = 18;

        /// <summary>The items' column: from 12 px right of the tabs, three cards and their two gaps wide, from 74 px down
        /// to 16 px over the bottom; the grid's gaps (both ways) and the column's.</summary>
        public const int GRID_GAP = 10;
        public const float COL_LEFT = 26f + 150f + 12f;
        /// <summary>The list's bar (UiScrollBar.DEFAULT_SCROLL_MIN): Godot's column grows by it, as its ScrollContainer's minimum
        /// is the content and the shown bar.</summary>
        public const float LIST_BAR = 8f;
        public const float COL_RIGHT = COL_LEFT + 3f * 168f + 2f * GRID_GAP + LIST_BAR;
        public const float COL_TOP = 74f;
        public const float COL_BOTTOM = -16f;

        /// <summary>The info strip: its header a card of the kit's with the upper left corner cut, its body the page's deep ink.</summary>
        public static readonly Color INFO_HEAD = UiColor.WithAlpha(UiKit.CARD, 0.95f);
        public static readonly Color INFO_BODY = UiColor.WithAlpha(UiKit.PAGE_BOTTOM, 0.9f);

        /// <summary>The word on the card of a look that is new (NewLooks).</summary>
        public const string NEW = "NEW";

        /// <summary>The info strip's line of a look with a light the others see in a match (this game's own), and how long its eye
        /// shows it (s: once round).</summary>
        public const string IN_A_MATCH = "IN A MATCH";
        public const double EYE_S = 3.0;
        public const float EYE_ROW_H = 38f;

        /// <summary>What the others see of an outfit's light in a match, one true line; "": nothing to say (Looks: InMatch).</summary>
        public static string InMatch(string id) => id != null ? Looks.Find(id)?.InMatch ?? "" : "";

        /// <summary>EQUIP, bottom right: its place from the screen's corner, its size (240 x 64) and its caption's (38 px). No BACK
        /// beside it: the X in the corner and Android's back leave.</summary>
        public static readonly Rect ROW_OFFSETS = Rect.MinMaxRect(-260f, -80f, -20f, -14f);
        public static readonly Vector2 EQUIP_SIZE = new Vector2(240f, 64f);
        public const int EQUIP_FONT = 38;

        /// <summary>The magnifier beside him, this game's own (Wardrobe.NextView): its place from the screen's lower right corner, over
        /// EQUIP and clear of it, and how dark its ground is.</summary>
        public static readonly Rect VIEW_OFFSETS = Rect.MinMaxRect(-104f, -268f, -48f, -212f);
        public const float VIEW_BG_A = 0.7f;

        /// <summary>The tick before EQUIPPED: its size and the gap to the word (px).</summary>
        public const float WORN_TICK = 26f, WORN_GAP = 10f;

        /// <summary>The shade over the left of the screen (gradient_rect across: dark to 0.66 of the width, clear
        /// beyond), so the items read over the stage.</summary>
        public static readonly ReadOnlyCollection<(float offset, Color color)> SHADE = Array.AsReadOnly(new[]
        {
            (0f, UiColor.WithAlpha(UiKit.INK, 0.94f)),
            (0.5f, UiColor.WithAlpha(UiKit.INK, 0.86f)),
            (0.66f, UiColor.WithAlpha(UiKit.INK, 0f)),
            (1f, UiColor.WithAlpha(UiKit.INK, 0f)),
        });

        // ---------------------------------------------------------------- the items' drawing

        /// <summary>A card's and a tile's ground.</summary>
        public static readonly Color ITEM_BG = new Color(0x12 / 255f, 0x30 / 255f, 0x3A / 255f, 0.97f);

        /// <summary>A card: the part of the outfit's picture that is over the whole card, from the cap to the belt (shares of it:
        /// x 25 to 275, y 0 to 232 of 300 x 400), the alpha of the outfit's colour as a glow behind it, the name strip at its foot (how high, how dark) and the colour's
        /// bar under it.</summary>
        public static readonly Rect CARD_PART = new Rect(25f / 300f, 0f, 250f / 300f, 232f / 400f);
        public const float GLOW_A = 0.62f;
        public const float STRIP_H = 36f, STRIP_A = 0.72f, BAR_H = 5f;

        /// <summary>The tick corner's size on a card (34) and on a tile (30).</summary>
        public const float CARD_TICK = 34f;
        public const float TILE_TICK = 30f;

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

        /// <summary>KINDS: the categories, [kind, tab caption].</summary>
        public static readonly ReadOnlyCollection<(string kind, string caption)> KINDS = Array.AsReadOnly(new[]
        {
            ("outfit", "OUTFIT"),
            ("lobby", "LOBBY POSE"),
            ("victory", "VICTORY POSE"),
        });

        /// <summary>
        /// game.gd LOBBY_POSES: what WARDROBE > LOBBY POSE offers, "" the game's own (AT EASE), "random" a gesture now
        /// and then: the profile's own list (GameState.LOBBY_POSES), so a saved RANDOM is kept at the next load.
        /// </summary>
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

        /// <summary>Bundle_&lt;id&gt;: an outfit's card.</summary>
        public static string CardNode(string id) => "Bundle_" + id;

        /// <summary>Pose_&lt;clip&gt;: a pose's tile; the game's own ("") is Pose_stance under LOBBY POSE (STAND TALL)
        /// and Pose_random under VICTORY POSE (the game's choice).</summary>
        public static string PoseNode(string kind, string clip) =>
            "Pose_" + (!string.IsNullOrEmpty(clip) ? clip : (string.Equals(kind, "lobby", StringComparison.Ordinal) ? "stance" : "random"));

        // ---------------------------------------------------------------- the drag (lobby.gd _in_drag_zone)

        /// <summary>lobby.gd _in_drag_zone with the wardrobe open: "Where a drag turns the character": right of the items,
        /// clear of the top bar and of EQUIP (`p` in pixels of a `vs` screen, from its top left). And not on the magnifier, whose
        /// touch is its own.</summary>
        public static bool InDragZone(Vector2 p, Vector2 vs)
        {
            float x = p.x / vs.x;
            float y = p.y / vs.y;
            return x > 0.62f && y > 0.1f && y < 0.86f && !OnTheMagnifier(p, vs);
        }

        /// <summary>`p` is on the magnifier, or within a finger's error of it (6 px).</summary>
        static bool OnTheMagnifier(Vector2 p, Vector2 vs)
        {
            float k = UiRoot.Scale(vs), right = (p.x - vs.x) / k, down = (p.y - vs.y) / k;
            return right > VIEW_OFFSETS.xMin - 6f && right < VIEW_OFFSETS.xMax + 6f && down > VIEW_OFFSETS.yMin - 6f && down < VIEW_OFFSETS.yMax + 6f;
        }
    }
}
