// Wardrobe lane: WARDROBE's rules (WardrobeRules) against main (63d87e2): tests/menus_unit.gd _poses' checks of
// lobby_pose_clip, of the poses _sanitize_profile keeps and of LOBBY_POSES (each the game's own, RANDOM or a lobby
// gesture), tests/bundle_unit.gd's wardrobe checks for each outfit (its colour and its portrait; its profile picture
// is WardrobeSaveTests'), and lobby_wardrobe.gd's lists, texts, node names and lobby.gd's drag zone word for word.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core.Rules.Character;

namespace WolfArena.UI.Tests
{
    public class WardrobeRulesTests
    {
        static List<string> Gestures()
        {
            var names = new List<string>();
            foreach (int c in CharacterClips.LobbyGestures)
                names.Add(CharacterClips.ClipNames[c]);
            return names;
        }

        [Test]
        public void TheLobbysOwnPoseIsStandTallRandomTheRandomGestures()
        {
            // menus_unit.gd _poses: lobby_pose_clip("") == STANCE, ("random") == "", ("lobby_hip") == "lobby_hip"
            Assert.That(WardrobeRules.LobbyPoseClip(""), Is.EqualTo(CharacterClips.EASY), "the lobby's own pose: he stands at ease");
            Assert.That(WardrobeRules.LobbyPoseClip(null), Is.EqualTo(CharacterClips.EASY));
            Assert.That(WardrobeRules.LobbyPoseClip(CharacterClips.STANCE), Is.EqualTo(CharacterClips.STANCE), "STAND TALL by its own id");
            Assert.That(WardrobeRules.LobbyPoseClip("random"), Is.EqualTo(""), "RANDOM the random gestures");
            Assert.That(WardrobeRules.LobbyPoseClip("lobby_hip"), Is.EqualTo("lobby_hip"));
            Assert.That(CharacterClips.STANCE, Is.EqualTo("lobby_stance"));
        }

        [Test]
        public void EveryLobbyPoseIsTheGamesOwnRandomOrALobbyGesture()
        {
            // menus_unit.gd _poses' last check: clip in ["", "random"] or CharacterModel.LOBBY_GESTURES.has(clip)
            var gestures = Gestures();
            Assert.That(WardrobeRules.LOBBY_GESTURES, Is.EqualTo(gestures), "character_model.gd LOBBY_GESTURES, in its order");
            foreach (var clip in WardrobeRules.LOBBY_POSES)
                Assert.That(clip.Length == 0 || clip == "random" || clip == CharacterClips.STANCE || gestures.Contains(clip), Is.True, "lobby pose " + clip + " is a lobby gesture");
            Assert.That(WardrobeRules.LOBBY_POSES, Is.EqualTo(new[] { "", "random", "lobby_hip", "lobby_shift", "lobby_look", CharacterClips.STANCE }), "game.gd LOBBY_POSES, and STAND TALL by its own id");
            Assert.That(WardrobeRules.VICTORY_POSES, Is.EqualTo(new[] { "", "victory", "victory_pose" }), "game.gd VICTORY_POSES");
            foreach (var clip in WardrobeRules.VICTORY_POSES)
                if (clip.Length != 0)
                    Assert.That(CharacterClips.ClipOf(clip), Is.GreaterThanOrEqualTo(0), "the model has the victory clip " + clip);
            foreach (var g in gestures)
                Assert.That(WardrobeRules.IsGesture(g), Is.True, g);
            Assert.That(WardrobeRules.IsGesture(""), Is.False);
            Assert.That(WardrobeRules.IsGesture("random"), Is.False);
            Assert.That(WardrobeRules.IsGesture(CharacterClips.STANCE), Is.False);
            Assert.That(WardrobeRules.IsGesture(null), Is.False);
        }

        [Test]
        public void KnownPosesAreKeptAnythingElseReadsAsTheGamesOwn()
        {
            // menus_unit.gd _poses through _sanitize_profile's two lines (GameState's own: WardrobeSaveTests)
            foreach (var v in new[] { "", "random", "lobby_hip", "lobby_look" })
            {
                Assert.That(WardrobeRules.KeptPose("lobby_pose", v), Is.EqualTo(v), "known poses are kept (" + v + ")");
                Assert.That(WardrobeRules.KeptPose("victory_pose", "victory"), Is.EqualTo("victory"));
            }
            foreach (object bad in new object[] { "dance", 42L, null, new List<object> { "lobby_hip" }, "victory_pose ", CharacterClips.EASY })
            {
                Assert.That(WardrobeRules.KeptPose("lobby_pose", bad), Is.EqualTo(""), "an unknown pose reads as the game's own (" + bad + ")");
                Assert.That(WardrobeRules.KeptPose("victory_pose", bad), Is.EqualTo(""), "an unknown pose reads as the game's own (" + bad + ")");
            }
            Assert.That(WardrobeRules.KeptPose("lobby_pose", "victory"), Is.EqualTo(""), "a victory clip is no lobby pose");
            Assert.That(WardrobeRules.KeptPose("victory_pose", "lobby_hip"), Is.EqualTo(""), "nor a lobby gesture a victory pose");
        }

        [Test]
        public void TheGamesOwnPeopleStandFirstInTheWardrobe()
        {
            var names = new List<string>();
            foreach (var c in WardrobeRules.CARDS)
                names.Add(c.name);
            Assert.That(names, Is.EqualTo(new[]
            {
                "JUGNU", "KOEL", "GARAJ", "CHEEL",
                "ROOKIE", "DESERT FOX", "NEON STRIKER", "SHADOW OPS", "ROYAL GOLD", "NIGHT ALPHA", "BLAZE RUNNER", "VOID PHANTOM", "GOLD STRIKE",
            }));
        }

        [Test]
        public void EveryOutfitHasItsColourItsPortraitAndItsNameInTheGamesOrder()
        {
            // bundle_unit.gd, each outfit: the wardrobe has its colour (OUTFIT_COLORS) and its portrait (bundle_<id>.png)
            var ids = new List<string>();
            foreach (var o in WardrobeRules.OUTFITS)
                ids.Add(o.id);
            Assert.That(ids, Is.EqualTo(CharacterBundles.Ids), "every outfit, in BUNDLE_INFO's order (the starter first)");
            foreach (var id in CharacterBundles.Ids)
            {
                Assert.That(WardrobeRules.OUTFIT_COLORS.ContainsKey(id), Is.True, "the wardrobe has its colour (" + id + ")");
                Assert.That(WardrobeRules.OutfitColor(id), Is.EqualTo(WardrobeRules.OUTFIT_COLORS[id]));
                var portrait = UiKit.Texture("bundle_" + id + ".png");
                Assert.That(portrait, Is.Not.Null, "the wardrobe has its portrait (" + id + ")");
                Assert.That(new Vector2(portrait.width, portrait.height), Is.EqualTo(new Vector2(300f, 400f)), id + ": 3:4, as the card draws it");
            }
            Assert.That(WardrobeRules.OUTFIT_COLORS.Count, Is.EqualTo(CharacterBundles.Ids.Length), "no colour for an outfit the game lacks");
            var names = new List<string>();
            foreach (var o in WardrobeRules.OUTFITS)
                names.Add(o.name);
            Assert.That(names, Is.EqualTo(new[]
            {
                "ROOKIE", "DESERT FOX", "NEON STRIKER", "SHADOW OPS", "ROYAL GOLD", "NIGHT ALPHA", "BLAZE RUNNER", "VOID PHANTOM", "GOLD STRIKE",
                "JUGNU", "KOEL", "GARAJ", "CHEEL",
            }), "character_model.gd BUNDLE_INFO's names, then this game's own people");
            Assert.That(WardrobeRules.OutfitInfo("blaze"), Is.EqualTo(("BLAZE RUNNER", "White hood, orange fire. Always first in.")));
            Assert.That(WardrobeRules.OutfitInfo("wolf").line, Is.EqualTo("Black and neon blue. A spirit wolf at your back."));
            Assert.That(WardrobeRules.OutfitInfo("w_jugnu"), Is.EqualTo(("JUGNU", "Climbs the power poles. Brings the light back.")));
            Assert.That(WardrobeRules.OutfitInfo("w_koel"), Is.EqualTo(("KOEL", "Reads the flood warnings. Still on air.")));
            Assert.That(WardrobeRules.OutfitInfo("m_garaj"), Is.EqualTo(("GARAJ", "Keeps the last water pump running.")));
            Assert.That(WardrobeRules.OutfitInfo("m_cheel"), Is.EqualTo(("CHEEL", "First to see the flood, from the water tank.")));
            Assert.That(WardrobeRules.OutfitInfo("nope"), Is.EqualTo(("ROOKIE", "The classic starter look.")), "bundle_info: an unknown id is the first");
            Assert.That(WardrobeRules.OutfitInfo(null).name, Is.EqualTo("ROOKIE"));
            Assert.That(WardrobeRules.OutfitInfo("Blaze").name, Is.EqualTo("ROOKIE"), "ids are compared as Godot's == (ordinal)");
            Assert.That(WardrobeRules.OutfitColor("nope"), Is.EqualTo(UiKit.TEXT), "outfit_color: UI.TEXT for an unknown id");
            Assert.That(WardrobeRules.OutfitColor(null), Is.EqualTo(UiKit.TEXT));
            Assert.That(WardrobeRules.OUTFIT_COLORS["wolf"], Is.EqualTo(new Color(0.20f, 0.56f, 1f)));
            Assert.That(WardrobeRules.OUTFIT_COLORS["strike"], Is.EqualTo(new Color(1f, 0.85f, 0.12f)));
        }

        [Test]
        public void ThePosesHaveTheirNamesAndLines()
        {
            Assert.That(WardrobeRules.KINDS, Is.EqualTo(new[] { ("outfit", "OUTFIT"), ("lobby", "LOBBY POSE"), ("victory", "VICTORY POSE") }));
            Assert.That(WardrobeRules.PosesOf("lobby"), Is.SameAs(WardrobeRules.LOBBY_POSES));
            Assert.That(WardrobeRules.PosesOf("victory"), Is.SameAs(WardrobeRules.VICTORY_POSES));
            var lobby = new[] { "AT EASE", "RANDOM", "HAND ON HIP", "WEIGHT SHIFT", "LOOK AROUND", "STAND TALL" };
            for (int i = 0; i < lobby.Length; i++)
                Assert.That(WardrobeRules.PoseInfo("lobby", WardrobeRules.LOBBY_POSES[i]).name, Is.EqualTo(lobby[i]));
            var victory = new[] { "THE GAME'S CHOICE", "CHEER", "FIST UP" };
            for (int i = 0; i < victory.Length; i++)
                Assert.That(WardrobeRules.PoseInfo("victory", WardrobeRules.VICTORY_POSES[i]).name, Is.EqualTo(victory[i]));
            Assert.That(WardrobeRules.PoseInfo("lobby", ""), Is.EqualTo(("AT EASE", "The weight on one leg, arms loose.")));
            Assert.That(WardrobeRules.PoseInfo("lobby", CharacterClips.STANCE), Is.EqualTo(("STAND TALL", "Tall and calm, eyes front.")));
            Assert.That(WardrobeRules.PoseInfo("lobby", null).name, Is.EqualTo("AT EASE"));
            Assert.That(WardrobeRules.PoseInfo("victory", "victory_pose"), Is.EqualTo(("FIST UP", "A fist up, a hand on the hip.")));
            Assert.That(WardrobeRules.PoseInfo("lobby", "lobby_dance"), Is.EqualTo(("LOBBY_DANCE", "")), "POSE_INFO.get(clip, [clip.to_upper(), \"\"])");
            Assert.That(WardrobeRules.PoseInfo("victory", "lobby_hip"), Is.EqualTo(("LOBBY_HIP", "")), "each category its own");
        }

        [Test]
        public void TheNodesAreNamedAsTheWalkthroughFindsThem()
        {
            Assert.That(WardrobeRules.LAYER_NODE, Is.EqualTo("Wardrobe"));
            Assert.That(WardrobeRules.TabNode("lobby"), Is.EqualTo("WardTab_lobby"));
            Assert.That(WardrobeRules.CardNode("phantom"), Is.EqualTo("Bundle_phantom"));
            Assert.That(WardrobeRules.PoseNode("lobby", ""), Is.EqualTo("Pose_stance"), "STAND TALL");
            Assert.That(WardrobeRules.PoseNode("victory", ""), Is.EqualTo("Pose_random"), "the game's choice");
            Assert.That(WardrobeRules.PoseNode("lobby", "random"), Is.EqualTo("Pose_random"));
            Assert.That(WardrobeRules.PoseNode("victory", "victory_pose"), Is.EqualTo("Pose_victory_pose"));
            Assert.That((WardrobeRules.TITLE, WardrobeRules.EQUIP, WardrobeRules.EQUIPPED),
                Is.EqualTo(("WARDROBE", "EQUIP", "EQUIPPED")));
        }

        [Test]
        public void TheLayoutIsThisGamesOwn()
        {
            Assert.That(WardrobeRules.CARD_SIZE, Is.EqualTo(new Vector2(127f, 163f)), "one card for an outfit, a pose and an emote");
            Rect part = WardrobeRules.CARD_PART;
            Assert.That(part.width * 300f / (part.height * 400f), Is.EqualTo(127f / 163f).Within(0.002f), "the picture's part has the card's shape");
            Assert.That(WardrobeRules.LIST_BAR, Is.EqualTo(UiScrollBar.DEFAULT_SCROLL_MIN.x), "the list's bar");
            Assert.That(WardrobeRules.COL_LEFT, Is.GreaterThan(WardrobeRules.SIGNS_AT.x + WardrobeRules.SIGN_SIZE.x), "right of the signs");
            Assert.That(WardrobeRules.SIGNS_AT.x, Is.GreaterThan(WardrobeRules.TAB_SIZE.x), "which stand right of the words");
            Assert.That(WardrobeRules.COL_RIGHT, Is.EqualTo(666f), "three cards, their two gaps and the list's bar");
            Rect row = WardrobeRules.ROW_OFFSETS;
            Assert.That(row.size, Is.EqualTo(WardrobeRules.EQUIP_SIZE), "EQUIP alone in the corner");
            Color.RGBToHSV(WardrobeRules.ITEM_BG, out _, out _, out float light);
            Assert.That(light, Is.LessThan(0.05f), "a card's ground is nearly black");
        }

        /// He stands in the middle of what the list leaves free, on every screen.
        [TestCase(16.0 / 9.0, 666f, 0.7602)]
        [TestCase(20.0 / 9.0, 666f, 0.7081)]
        [TestCase(20.0 / 9.0, 531f, 0.6659)]
        public void HeStandsInTheMiddleOfWhatTheListLeavesFree(double aspect, float listEnd, double at) =>
            Assert.That(WardrobeRules.WardX(aspect, listEnd), Is.EqualTo(at).Within(1e-3));

        [Test]
        public void ADragTurnsTheHeroOnlyRightOfTheItems()
        {
            var vs = new Vector2(1280f, 720f);
            const float END = WardrobeRules.COL_RIGHT;
            Assert.That(WardrobeRules.InDragZone(new Vector2(973f, 360f), vs, END, 0f), Is.True, "on the hero");
            Assert.That(WardrobeRules.InDragZone(new Vector2(670f, 360f), vs, END, 0f), Is.False, "the list's edge");
            Assert.That(WardrobeRules.InDragZone(new Vector2(690f, 360f), vs, END, 0f), Is.True);
            Assert.That(WardrobeRules.InDragZone(new Vector2(1000f, 60f), vs, END, 0f), Is.False, "clear of the top bar (y > 0.1)");
            Assert.That(WardrobeRules.InDragZone(new Vector2(1000f, 90f), vs, END, 0f), Is.True);
            Assert.That(WardrobeRules.InDragZone(new Vector2(1000f, 600f), vs, END, 0f), Is.True, "down to his shoes (y < 0.86)");
            Assert.That(WardrobeRules.InDragZone(new Vector2(1000f, 720f + WardrobeRules.ROW_OFFSETS.yMin), vs, END, 0f), Is.False, "clear of EQUIP");
            Assert.That(WardrobeRules.InDragZone(new Vector2(400f, 360f), vs, END, 0f), Is.False, "the items scroll");
            Assert.That(WardrobeRules.InDragZone(new Vector2(1500f, 400f), new Vector2(2000f, 1000f), END, 0f), Is.True, "a share of any screen");
            // on the emotes' page between the wheel's halves
            Assert.That(WardrobeRules.InDragZone(new Vector2(905f, 360f), vs, 531f, 200f), Is.True, "on him");
            Assert.That(WardrobeRules.InDragZone(new Vector2(1120f, 360f), vs, 531f, 200f), Is.False, "on the wheel's right half");
        }
    }
}
