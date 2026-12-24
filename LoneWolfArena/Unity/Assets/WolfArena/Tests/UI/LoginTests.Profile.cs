using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The profile step (scripts/login.gd, pin 19eeff1: the second of its two commits, _open_profile through _welcome,
    /// CONFIRM and create_profile) against Goldens/UI/login.json "profile": the game's data the golden was made from,
    /// the step's tree at two sizes and with the restore copy on and the player ID made, the art each picture and
    /// card id gives, what create_profile writes, the die, Godot's back-out easing, LineEdit's default theme, the
    /// player ID's dots, the empty name's hint and shake, and WELCOME frame by frame with its cut to the lobby.
    /// tests/login_check.gd's _check_art, _check_create_profile, _check_routing, _check_confirm, _check_identity
    /// and the login's half of _check_delete_my_data; tests/shots_login.gd's _profile_tour on the screen laid out
    /// (on a live panel, at its three window sizes). (Its screenshots wait for uwrun shot.)
    /// </summary>
    public partial class LoginTests
    {
        /// <summary>make_ui.gd PLAYER_ID: the player ID of the golden's "the player ID made" tree.</summary>
        const string PLAYER_ID = "9f86d081884c7d659a2feaa0c55ad015";

        static Dictionary<string, object> P() => Golden.Obj(L()["profile"]);

        /// <summary>make_ui.gd _login_profile_of: a new install's profile whose player has the name `playerName`.</summary>
        static GDict ProfileOf(string playerName)
        {
            var p = GameState.DefaultProfile();
            p["name"] = playerName;
            p["name_set"] = true;
            return p;
        }

        /// <summary>The login of `viewport` with its profile step open (PLAY AS GUEST).</summary>
        static Login OpenedProfile(Vector2 viewport)
        {
            var view = Make(viewport);
            view.GuestButton.EmitPressed();
            Assert.That(view.Step, Is.EqualTo("profile"), "PLAY AS GUEST opens the profile step");
            return view;
        }

        /// <summary>The app's Cloud (RegisterNet's) with no network, its player ID `myId` (none: "").</summary>
        Cloud RegisterCloud(string myId)
        {
            var c = new Cloud(null, clock, files, game, null, log) { MyId = myId };
            Services.Register<Cloud>(c);
            return c;
        }

        static UiLineEdit Field(Login v) => v.ProfileBox.Q<UiLineEdit>("NameField");
        static Label Hint(Login v) => v.ProfileBox.Q<Label>("NameHint");
        static Label PlayerId(Login v) => v.ProfileBox.Q<Label>("PlayerId");
        // (the nodes login.gd keeps in fields and does not name: where _build_profile and _build_card put them)
        static Label IdNote(Login v) => (Label)v.ProfileBox[5];
        static UiTextureRect CardArt(Login v) => (UiTextureRect)v.NameCard[0];
        static UiTextureRect CardAvatar(Login v) => (UiTextureRect)v.NameCard[2][0];
        static Label CardName(Login v) => (Label)v.NameCard[3];
        static Label CardLevel(Login v) => (Label)v.NameCard[4][0];
        static Label CardId(Login v) => (Label)v.NameCard[5];

        static float Alpha(VisualElement e) => e.style.opacity.keyword == StyleKeyword.Undefined ? e.style.opacity.value : 1f;
        static float ScaleX(VisualElement e) => e.style.scale.keyword == StyleKeyword.Undefined ? e.style.scale.value.value.x : 1f;

        /// <summary>Control.is_visible_in_tree: it and every parent shown.</summary>
        static bool VisibleInTree(VisualElement e)
        {
            for (var c = e; c != null; c = c.hierarchy.parent)
                if (!UiLayout.IsVisible(c))
                    return false;
            return true;
        }

        // ------------------------------------------------------------------ the golden's own facts

        /// The outfits the Godot game added after login.json's pin (Goldens/Save/wardrobe_save.json, the later commit's
        /// Game.avatar_ids(): the Save tests' WardrobeSaveTests) and then this game's own looks (Core.Rules/Character/Looks.cs):
        /// their portraits are profile pictures after the pin's.
        static readonly string[] OutfitsAfterThePin = { "blaze", "phantom", "strike", "w_jugnu", "w_koel", "m_garaj", "m_cheel" };

        [Test]
        public void TheProfileGoldenWasMadeFromThisGamesData()
        {
            var g = Golden.Obj(P()["game"]);
            Assert.That(GameState.NAME_MAX, Is.EqualTo(Golden.I(g["NAME_MAX"])));
            Assert.That(GameState.BANNERS, Is.EqualTo(Golden.List(g["BANNERS"]).ConvertAll(x => (string)x)));
            Assert.That(GameState.AVATAR_ART, Is.EqualTo(Golden.List(g["AVATAR_ART"]).ConvertAll(x => (string)x)));
            var pinIds = Golden.List(g["avatar_ids"]).ConvertAll(x => (string)x);
            List<string> ids = game.AvatarIds();
            Assert.That(ids.GetRange(0, pinIds.Count), Is.EqualTo(pinIds), "Game.avatar_ids() at the pin");
            Assert.That(ids.GetRange(pinIds.Count, ids.Count - pinIds.Count), Is.EqualTo(OutfitsAfterThePin), "then the outfits after it");
            Assert.That(GV.Str(GameState.DEFAULT_PROFILE["avatar"]), Is.EqualTo((string)g["DEFAULT_PROFILE.avatar"]));
            Assert.That(GV.Str(GameState.DEFAULT_PROFILE["banner"]), Is.EqualTo((string)g["DEFAULT_PROFILE.banner"]));
        }

        // ------------------------------------------------------------------ PLAY AS GUEST and the tree

        [Test]
        public void PlayAsGuestOpensTheProfileStepFadingIn()
        {
            var view = Make(new Vector2(1280f, 720f));
            audio.Played.Clear();
            view.GuestButton.EmitPressed();
            Assert.That(audio.Played, Is.EqualTo(new List<(string, double)> { ("ui_select", -2.0) }), "hero_button's sound");
            Assert.That(view.Step, Is.EqualTo("profile"));
            Assert.That(view.ProfileStep, Is.Not.Null);
            Assert.That(UiLayout.IsVisible(view.ProfileStep), Is.True, "the profile step shows");
            Assert.That(UiLayout.IsVisible(view.GuestStep), Is.False, "in place of the guest step");
            Assert.That(view.IndexOf(view.ProfileStep), Is.EqualTo(4), "over the guest step");
            Assert.That(view[view.childCount - 1], Is.SameAs(view.Fade), "the Fade stays over everything (move_child(_fade, -1))");
            // modulate.a 0 -> 1 over 0.25 s (create_tween: linear)
            Assert.That(Alpha(view.ProfileStep), Is.EqualTo(0f));
            Assert.That(view.Tweens.Count, Is.EqualTo(1));
            view.Process(0.125);
            Assert.That(Alpha(view.ProfileStep), Is.EqualTo(0.5f).Within(1e-6f), "half way");
            view.Process(0.125);
            Assert.That(Alpha(view.ProfileStep), Is.EqualTo(1f), "in");
            view.Process(0.1);
            Assert.That(view.Tweens.Count, Is.EqualTo(0), "done");

            // with a popup open _open_profile does nothing
            var other = Make(new Vector2(1280f, 720f));
            other.GoBack();
            Assert.That(other.Modal, Is.Not.Null);
            other.GuestButton.EmitPressed();
            Assert.That(other.Step, Is.EqualTo("guest"));
            Assert.That(other.ProfileStep, Is.Null, "nothing built");
        }

        [TestCase("1280x720")]
        [TestCase("1560x720")]
        [TestCase("1280x720, restore on, the player ID made")]
        public void TheProfileStepIsLoginGds(string key)
        {
            bool restoreOn = key.Contains("restore on");
            restore.On = restoreOn;
            if (key.Contains("the player ID made"))
                RegisterCloud(PLAYER_ID);
            var view = OpenedProfile(CanvasOf(key));
            var t = Golden.Obj(Golden.Obj(P()["trees"])[key]);
            Assert.That(view.Step, Is.EqualTo((string)t["step"]));
            Assert.That(UiLayout.IsVisible(view.GuestStep), Is.EqualTo((bool)t["guest_visible"]), key + ": the guest step");
            Assert.That(view.IndexOf(view.ProfileStep), Is.EqualTo(Golden.I(t["index"])), key + ": the step's place");
            Assert.That(view.childCount, Is.EqualTo(Golden.I(t["children"])), key + ": the screen's children");
            Assert.That((bool)t["fade_last"], Is.True);
            Assert.That(view[view.childCount - 1], Is.SameAs(view.Fade), key + ": the Fade last");
            ScreenTree.AssertNode(view.ProfileStep, WithTheOutfitsAfterThePin(WithThePortsLeftColumn(WithOwnWords(Golden.Obj(t["profile_ui"]), "NameHint", "NAME_HINT", Login.NAME_HINT, key), key), key), key);
        }

        /// <summary>
        /// The golden step with the picture grid this game's data makes: each outfit after the pin (OutfitsAfterThePin,
        /// Goldens/Save/wardrobe_save.json's Game.avatar_ids()) adds its portrait's tile after the pin's fifteen, a tile
        /// as every outfit's (the golden's own "Avatar_wolf"). Six to a row, this game's own looks begin a fourth row: it is on
        /// the screen as the others are (TheProfileTourLaidOut).
        /// </summary>
        static Dictionary<string, object> WithTheOutfitsAfterThePin(Dictionary<string, object> step, string what)
        {
            var grid = NodeNamed(step, "Avatars");
            Assert.That(grid, Is.Not.Null, what + ": the picture grid");
            int columns = Golden.I(Golden.Obj(grid["props"])["columns"]);
            var tiles = Golden.List(grid["children"]);
            Assert.That(tiles.Count, Is.EqualTo(15), what + ": the pin's pictures");
            var wolf = tiles.Find(n => (string)Golden.Obj(n)["name"] == "Avatar_wolf");
            Assert.That(wolf, Is.Not.Null, what + ": an outfit's tile");
            foreach (string id in OutfitsAfterThePin)
            {
                var tile = (Dictionary<string, object>)Copy(wolf);
                tile["name"] = "Avatar_" + id;
                tiles.Add(tile);
            }
            Assert.That((tiles.Count + columns - 1) / columns, Is.EqualTo((15 + columns - 1) / columns + 1), what + ": one row more");
            return step;
        }

        static Dictionary<string, object> NodeNamed(Dictionary<string, object> node, string name)
        {
            if (node.TryGetValue("name", out object n) && n as string == name)
                return node;
            if (!node.TryGetValue("children", out object children))
                return null;
            foreach (object c in Golden.List(children))
            {
                var found = NodeNamed(Golden.Obj(c), name);
                if (found != null)
                    return found;
            }
            return null;
        }

        /// <summary>
        /// The golden step with the left column placed as the port places it. _build_profile gives it a position and
        /// size = (COL_W, 0), which Godot grows to LEFT_W across (the name rules' line measured out of the tree, in the
        /// engine's fallback font) and to its rows down; the port's column is LEFT_W wide and its content's height
        /// (TheProfileTourLaidOut checks the column laid out).
        /// </summary>
        static Dictionary<string, object> WithThePortsLeftColumn(Dictionary<string, object> step, string what)
        {
            var copy = (Dictionary<string, object>)Copy(step);
            var box = Golden.Obj(Golden.List(copy["children"])[2]);
            Assert.That((string)box["name"], Is.EqualTo("ProfileBox"), what);
            var left = Golden.Obj(Golden.List(box["children"])[1]);
            Assert.That((string)left["class"], Is.EqualTo("VBoxContainer"), what + ": the left column");
            var props = Golden.Obj(left["props"]);
            Assert.That(props.ContainsKey("offset_left"), Is.False, what + ": the column at x 0");
            Assert.That(Golden.F(props["offset_right"]), Is.EqualTo(Login.LEFT_W), what + ": Godot's column, LEFT_W wide");
            Assert.That(Golden.F(props["offset_top"]), Is.EqualTo(108f), what);
            Assert.That(Golden.F(props["offset_bottom"]), Is.GreaterThan(108f), what + ": as tall as its rows");
            props["offset_bottom"] = props["offset_top"];
            return copy;
        }

        // ------------------------------------------------------------------ the art (login_check _check_art)

        [Test]
        public void EveryPictureAndCardIdGivesLoginGdsArt()
        {
            var art = Golden.Obj(P()["art"]);
            Assert.That(art.Count, Is.EqualTo(game.AvatarIds().Count - OutfitsAfterThePin.Length + 1 + GameState.BANNERS.Count + 1),
                "every id of the pin and an unknown one of each");
            // The outfits after the pin: a portrait as every outfit's, PORTRAIT_CROP of its own bundle picture.
            var wolf = Golden.Obj(art["avatar wolf"]);
            foreach (string id in OutfitsAfterThePin)
            {
                var s = Login.AvatarTexture(id);
                Assert.That(s, Is.Not.Null, id + " has its art");
                Assert.That(Login.AvatarTexture(id), Is.SameAs(s), id + ": made once");
                Assert.That(s.texture, Is.SameAs(UiKit.Texture("bundle_" + id + ".png")), id + ": its outfit's picture");
                var atlasSize = Golden.List(Golden.Obj(wolf["atlas"])["texture_size"]);
                Assert.That(new Vector2(s.texture.width, s.texture.height), Is.EqualTo(new Vector2(Golden.F(atlasSize[0]), Golden.F(atlasSize[1]))),
                    id + ": as big as the other outfits' pictures");
                var region = Golden.List(wolf["region"]);
                Assert.That(Login.RegionOf(s), Is.EqualTo(new Rect(Golden.F(region[0]), Golden.F(region[1]), Golden.F(region[2]), Golden.F(region[3]))),
                    id + ": the head and shoulders");
                var size = Golden.List(wolf["texture_size"]);
                Assert.That(s.rect.size, Is.EqualTo(new Vector2(Golden.F(size[0]), Golden.F(size[1]))), id + " texture_size");
            }
            foreach (var pair in art)
            {
                string[] kv = pair.Key.Split(' ');
                var s = kv[0] == "avatar" ? Login.AvatarTexture(kv[1]) : Login.BannerTexture(kv[1]);
                if (pair.Value == null)
                {
                    Assert.That(s, Is.Null, pair.Key + ": an id the game does not know has no art");
                    continue;
                }
                Assert.That(s, Is.Not.Null, pair.Key + " has its art");
                Assert.That(kv[0] == "avatar" ? Login.AvatarTexture(kv[1]) : Login.BannerTexture(kv[1]), Is.SameAs(s), pair.Key + ": made once");
                var g = Golden.Obj(pair.Value);
                var size = Golden.List(g["texture_size"]);
                if ((string)g["class"] == "AtlasTexture")
                {
                    // an outfit's portrait: PORTRAIT_CROP of its bundle picture
                    UiKitTests.AssertTexture(s.texture, g["atlas"], pair.Key + "'s atlas");
                    var region = Golden.List(g["region"]);
                    Assert.That(Login.RegionOf(s), Is.EqualTo(new Rect(Golden.F(region[0]), Golden.F(region[1]), Golden.F(region[2]), Golden.F(region[3]))),
                        pair.Key + ": the head and shoulders");
                }
                else
                {
                    UiKitTests.AssertTexture(s.texture, g, pair.Key);
                    Assert.That(Login.RegionOf(s), Is.EqualTo(new Rect(0f, 0f, s.texture.width, s.texture.height)), pair.Key + ": the whole picture");
                }
                Assert.That(s.rect.size, Is.EqualTo(new Vector2(Golden.F(size[0]), Golden.F(size[1]))), pair.Key + " texture_size");
            }
            // every banner picture can be chosen
            var banners = Directory.GetFiles(Path.Combine(Application.dataPath, "WolfArena", "Resources", "Art", "UI", "banners"), "*.png");
            Assert.That(banners.Length, Is.EqualTo(GameState.BANNERS.Count), "every banner picture is a name card (" + banners.Length + " files)");
        }

        [Test]
        public void WithoutTheGamesStateAPortraitHasNoArtYetAndNothingIsKept()
        {
            Services.Reset();
            Services.Register<IUiFonts>(fonts);
            Login.ForgetPictures();
            Assert.That(Login.AvatarTexture("desert"), Is.Null, "the outfits are Game.avatar_ids()'s");
            Services.Register<GameState>(game);
            Assert.That(Login.AvatarTexture("desert"), Is.Not.Null, "asked again once there is one");
        }

        // ------------------------------------------------------------------ create_profile (login_check _check_create_profile)

        [Test]
        public void CreateProfileWritesWhatLoginGdsDoes()
        {
            foreach (var c in Golden.List(P()["create_profile"]))
            {
                var g = Golden.Obj(c);
                string what = "create_profile(\"" + (string)g["name"] + "\", " + (string)g["avatar"] + ", " + (string)g["banner"] + ")";
                game.Profile = ProfileOf("OLD NAME");
                game.Profile["name_set"] = false;
                files.Files.Clear();
                Login.CreateProfile(game, (string)g["name"], (string)g["avatar"], (string)g["banner"]);
                var want = Golden.Obj(g["profile"]);
                var p = game.Profile;
                Assert.That(GV.Str(p["name"]), Is.EqualTo((string)want["name"]), what + " name");
                Assert.That(GV.Str(p["avatar"]), Is.EqualTo((string)want["avatar"]), what + " avatar");
                Assert.That(GV.Str(p["banner"]), Is.EqualTo((string)want["banner"]), what + " banner");
                Assert.That(p["name_set"], Is.EqualTo((bool)want["name_set"]), what + " name_set");
                Assert.That(p["guest_ok"], Is.EqualTo((bool)want["guest_ok"]), what + " guest_ok");
                Assert.That(GV.Int(p.Get("created", 0L)) > 0, Is.EqualTo((bool)want["created"]), what + ": the first save stamps created");
                Assert.That(files.Exists(GameState.PROFILE_PATH), Is.True, what + ": and saves (the signed profile)");
            }
        }

        // ------------------------------------------------------------------ the die, the easing, LineEdit's theme

        /// <summary>The die's shape is login.gd's, pixel for pixel; it was drawn in the first game's ink and light grey, so each
        /// pixel lies as far between our ink and our cream as the golden's between those two.</summary>
        [Test]
        public void TheDieIsLoginGdsPixelForPixel()
        {
            Color hisInk = new Color(0.07f, 0.065f, 0.05f), hisLight = new Color(0.847f, 0.847f, 0.847f);
            int inks = 0, pips = 0;
            var d = Golden.Obj(P()["dice"]);
            var size = Golden.List(d["size"]);
            Assert.That(Golden.I(d["format"]), Is.EqualTo(5), "Image.FORMAT_RGBA8");
            int w = Golden.I(size[0]), h = Golden.I(size[1]);
            var rgba = Golden.List(d["rgba"]);
            var px = Login.DicePixels();
            Assert.That(px.Length * 4, Is.EqualTo(rgba.Count));
            for (int i = 0; i < px.Length; i++)
            {
                var want = new Color32((byte)Golden.I(rgba[i * 4]), (byte)Golden.I(rgba[i * 4 + 1]), (byte)Golden.I(rgba[i * 4 + 2]), (byte)Golden.I(rgba[i * 4 + 3]));
                string at = "the pixel (" + (i % w) + ", " + (i / w) + ")";
                Assert.That(px[i].a, Is.EqualTo(want.a), at + ": how solid");
                if (want.a == 0)
                    continue;
                float light = Mathf.Clamp01((want.r / 255f - hisInk.r) / (hisLight.r - hisInk.r));
                Color ours = Color.Lerp(UiKit.INK, UiKit.LIGHT, light);
                // (between the two the golden's byte says how far only to one step)
                foreach (var (mine, wanted) in new[] { (px[i].r, ours.r), (px[i].g, ours.g), (px[i].b, ours.b) })
                    Assert.That(Mathf.Abs(mine - wanted * 255f), Is.LessThanOrEqualTo(1.6f), at + ": " + px[i] + ", not " + (Color32)ours);
                if (want.r == 17)
                {
                    Assert.That(px[i], Is.EqualTo(new Color32(((Color32)UiKit.INK).r, ((Color32)UiKit.INK).g, ((Color32)UiKit.INK).b, want.a)), at + ": ink");
                    inks++;
                }
                else if (want.r == 215)
                    pips++;
            }
            Assert.That(inks, Is.GreaterThan(400), "the die");
            Assert.That(pips, Is.GreaterThan(30), "its three pips");
            var tex = Login.DiceTexture();
            Assert.That(Login.DiceTexture(), Is.SameAs(tex), "made once");
            Assert.That(new Vector2(tex.width, tex.height), Is.EqualTo(new Vector2(w, h)));
            Assert.That(tex.format, Is.EqualTo(TextureFormat.RGBA32));
            Assert.That(tex.mipmapCount, Is.EqualTo(1), "an ImageTexture of an Image without mipmaps");
            Assert.That(tex.filterMode, Is.EqualTo(FilterMode.Bilinear));
            var shown = tex.GetPixels32();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    Assert.That(shown[(h - 1 - y) * w + x], Is.EqualTo(px[y * w + x]), "the texture's rows go up: (" + x + ", " + y + ")");
        }

        [Test]
        public void BackOutIsGodotsTransBackEaseOut()
        {
            foreach (var e in Golden.List(P()["back_out"]))
            {
                var pair = Golden.List(e);
                float t = Golden.F(pair[0]);
                Assert.That(UiTween.Run(UiTween.Ease.BackOut, t, 0f, 1f, 1f), Is.EqualTo(Golden.F(pair[1])).Within(1e-6f), "back out at " + t);
            }
        }

        [Test]
        public void ALineEditStartsWithGodotsDefaultTheme()
        {
            var g = Golden.Obj(P()["line_edit_theme"]);
            var colors = Golden.Obj(g["colors"]);
            Assert.That(UiLineEdit.DEFAULT_COLORS.Count, Is.EqualTo(colors.Count));
            foreach (var pair in colors)
                UiKitTests.AssertColor(UiLineEdit.DEFAULT_COLORS[pair.Key], pair.Value, "LineEdit " + pair.Key);
            var styles = Golden.Obj(g["styles"]);
            UiKitTests.AssertStyleBox(UiLineEdit.DEFAULT_STYLES["normal"], Golden.Obj(styles["normal"]), "LineEdit normal");
            UiKitTests.AssertStyleBox(UiLineEdit.DEFAULT_STYLES["read_only"], Golden.Obj(styles["read_only"]), "LineEdit read_only");
            Assert.That(styles["focus"], Is.Not.Null);
            Assert.That(UiLineEdit.DEFAULT_STYLES.ContainsKey("focus"), Is.False, "its focus box is not ported: every field of the game overrides it");
            Assert.That(UiLineEdit.DEFAULT_FONT_SIZE, Is.EqualTo(Golden.I(g["font_size"])));
            var le = new UiLineEdit();
            Assert.That(le.Editable, Is.EqualTo((bool)g["editable"]));
            Assert.That(le.SelectAllOnFocus, Is.EqualTo((bool)g["select_all_on_focus"]));
            Assert.That(le.style.fontSize.value.value, Is.EqualTo(UiLineEdit.DEFAULT_FONT_SIZE));
            Assert.That(UiLayout.GetMouseFilter(le), Is.EqualTo(UiLayout.MOUSE_FILTER_STOP), "a Control's mouse_filter: the field takes the touches on it");
            Assert.That(le.CurrentBox, Is.SameAs(UiLineEdit.DEFAULT_STYLES["normal"]));
            Assert.That(le.CurrentFontColor, Is.EqualTo(UiLineEdit.DEFAULT_COLORS["font_placeholder_color"]), "empty: the placeholder shows");
            // text set by code emits no text_changed; text_changed.emit does
            var said = new List<string>();
            le.TextChanged += said.Add;
            le.Text = "ABC";
            Assert.That(said, Is.Empty);
            Assert.That(le.CurrentFontColor, Is.EqualTo(UiLineEdit.DEFAULT_COLORS["font_color"]), "a text");
            Assert.That(le.style.color.value, Is.EqualTo(le.CurrentFontColor), "drawn in it");
            le.EmitTextChanged();
            Assert.That(said, Is.EqualTo(new[] { "ABC" }));
            le.Editable = false;
            Assert.That(le.CurrentBox, Is.SameAs(UiLineEdit.DEFAULT_STYLES["read_only"]));
            Assert.That(le.CurrentFontColor, Is.EqualTo(UiLineEdit.DEFAULT_COLORS["font_uneditable_color"]), "not editable");
            Assert.That(le.style.color.value, Is.EqualTo(le.CurrentFontColor), "drawn in it");
            le.MaxLength = 2;
            le.Text = "ABCDE";
            Assert.That(le.Text, Is.EqualTo("AB"), "cut to max_length");
        }

        // ------------------------------------------------------------------ the player ID

        [Test]
        public void ThePlayerIdSaysCreatingUntilTheKeyIsMadeThenItsCode()
        {
            var view = OpenedProfile(new Vector2(1280f, 720f));
            var dots = Golden.List(P()["dots"]);
            var first = Golden.List(dots[0]);
            Assert.That(PlayerId(view).text, Is.EqualTo((string)first[1]), "the build's own _update_id(0.0)");
            Assert.That(IdNote(view).text, Is.EqualTo((string)first[2]));
            Assert.That(CardId(view).text, Is.EqualTo((string)first[3]));
            Assert.That(PlayerId(view).style.color.value, Is.EqualTo(UiKit.TEXT_DIM));
            for (int i = 1; i < dots.Count; i++)
            {
                var e = Golden.List(dots[i]);
                view.Process(0.1);       // _process: _update_id(delta) past the guest step
                Assert.That(PlayerId(view).text, Is.EqualTo((string)e[1]), "at " + Golden.Num(e[0]) + " s");
            }
            Assert.That(Login.ID_CREATING_NOTE, Is.EqualTo((string)first[2]));
            Assert.That(Login.ID_NONE, Is.EqualTo((string)first[3]));
            // the key is made (Cloud.my_id): the next frame shows the code friends add this player by
            RegisterCloud(PLAYER_ID);
            view.Process(0.1);
            Assert.That(PlayerId(view).text, Is.EqualTo("9F86D081"), "Cloud.friend_code");
            Assert.That(PlayerId(view).style.color.value, Is.EqualTo(UiKit.TEXT));
            Assert.That(IdNote(view).text, Is.EqualTo(Login.ID_MADE_NOTE));
            Assert.That(CardId(view).text, Is.EqualTo("ID  9F86D081"));
            view.Process(0.1);
            Assert.That(PlayerId(view).text, Is.EqualTo("9F86D081"), "and stays");
        }

        /// <summary>
        /// login_check _check_identity on the login: _open_profile asks the app's Cloud for the player ID
        /// (prepare_identity), which makes the phone's key on a worker thread without going online; the login shows
        /// CREATING meanwhile and the code once it is made; the next start loads the same ID from the key file.
        /// </summary>
        [Test]
        public void ThePlayerIdIsMadeOnThePhoneWithoutGoingOnline()
        {
            var cloud = RegisterCloud("");
            var view = OpenedProfile(new Vector2(1280f, 720f));
            Assert.That(cloud.Status, Is.EqualTo("preparing"), "_open_profile: Game.cloud_service().prepare_identity()");
            Assert.That(PlayerId(view).text, Does.StartWith("CREATING"));
            var clockTime = Stopwatch.StartNew();
            while (cloud.MyId == "" && clockTime.Elapsed.TotalSeconds < 60.0)
            {
                Thread.Sleep(10);
                cloud.Process(0.016);
            }
            Assert.That(game.IsPlayerId(cloud.MyId), Is.True, "prepare_identity makes the player ID on the phone (" + cloud.MyId + ")");
            Assert.That(cloud.Status, Is.Not.EqualTo("connecting").And.Not.EqualTo("online"), "prepare_identity does not go online");
            view.Process(1.0 / 60.0);
            Assert.That(PlayerId(view).text, Is.EqualTo(Cloud.FriendCode(cloud.MyId)), "the login shows it");
            Assert.That(CardId(view).text, Is.EqualTo("ID  " + Cloud.FriendCode(cloud.MyId)));
            var again = new Cloud(null, clock, files, game, null, log);
            again.PrepareIdentity();
            Assert.That(again.MyId, Is.EqualTo(cloud.MyId), "the next start loads the same player ID");
        }

        // ------------------------------------------------------------------ the first look (this game's own)

        [Test]
        public void ANewPlayerBeginsAsOneOfOurOwnPeopleAndIsNotAsked()
        {
            game.Profile = null;                 // a new install's
            var view = OpenedProfile(new Vector2(1280f, 720f));
            Field(view).Text = "NEO";
            Field(view).EmitTextChanged();
            Assert.That(game.Profile["bundle"], Is.EqualTo("default"), "nothing before CONFIRM");
            Button(view, "ConfirmButton").EmitPressed();
            string look = GV.Str(game.Profile["bundle"]);
            Assert.That(new[] { "w_jugnu", "w_koel", "m_garaj", "m_cheel" }, Does.Contain(look));
            var again = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            again.LoadAll();
            Assert.That(again.Profile["name"], Is.EqualTo("NEO"));
            Assert.That(again.Profile["bundle"], Is.EqualTo(look), "saved with the name");
            Login.FirstLook(game);
            Assert.That(game.Profile["bundle"], Is.EqualTo(look), "and never chosen a second time");
        }

        [Test]
        public void HalfOfTheNewPlayersAreWomenAndEachOfTheFourComesAsOftenAsTheNext()
        {
            const int PLAYERS = 4000;
            var times = new Dictionary<string, int>(StringComparer.Ordinal);
            int women = 0;
            Pcg32.Global.Seed = 20261227;
            for (int i = 0; i < PLAYERS; i++)
            {
                game.Profile = null;
                Login.FirstLook(game);
                string look = GV.Str(game.Profile["bundle"]);
                times[look] = times.TryGetValue(look, out int n) ? n + 1 : 1;
                women += look[0] == 'w' ? 1 : 0;
            }
            Pcg32.Global.Randomize();
            Assert.That(times, Has.Count.EqualTo(4));
            Assert.That(women, Is.InRange(PLAYERS * 46 / 100, PLAYERS * 54 / 100));
            foreach (var t in times)
                Assert.That(t.Value, Is.InRange(PLAYERS * 21 / 100, PLAYERS * 29 / 100), t.Key);
        }

        [TestCase("guest_ok", true, "default")]
        [TestCase("name_set", true, "default")]
        [TestCase("xp", 40L, "default")]
        [TestCase("matches", 1L, "default")]
        [TestCase("bundle", "neon", "neon")]
        [TestCase("bundle", "m_garaj", "m_garaj")]
        [TestCase("bundle", "w_later", "w_later")]
        public void WhoHasPlayedOrHasALookKeepsIt(string key, object value, string look)
        {
            for (int i = 0; i < 8; i++)
            {
                game.Profile = null;
                game.Profile[key] = value;
                Login.FirstLook(game);
                Assert.That(game.Profile["bundle"], Is.EqualTo(look), key);
            }
        }

        // ------------------------------------------------------------------ the first mode (this game's own)

        /// <summary>The way to the server on this phone: Answer (code and JSON body) to each call at once; Code 0: none, as without the
        /// internet; Late: the answer waits.</summary>
        sealed class ServerWay : IHttp
        {
            public readonly List<string> Asked = new List<string>();
            public int Code = 200;
            public string Cfg = "{}";
            public bool Late;

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                Asked.Add(req.Method + " " + new Uri(req.Url).AbsolutePath);
                if (!Late)
                    done(Code == 0 ? new HttpResp { Result = 2 }
                        : new HttpResp { Code = Code, Body = System.Text.Encoding.UTF8.GetBytes("{\"ok\": true, \"cfg\": " + Cfg + "}") });
            }
        }

        /// <summary>The app's server and phone (RegisterServer's, RegisterMobile's), and the player whose install is new.</summary>
        ServerWay ANewInstall(bool network = true)
        {
            var way = new ServerWay();
            Services.Register(new ServerApi(way, clock, files, game, log));
            var phone = new PhoneLife(clock);
            phone.SetNet(network ? NetSample.Up(NetKind.Mobile) : NetSample.Offline);
            Services.Register<IPhoneLife>(phone);
            game.LoadAll();             // (the app's own start without a file: every setting is there, the profile is new)
            return way;
        }

        static void Confirms(Login view)
        {
            Field(view).Text = "NEO";
            Field(view).EmitTextChanged();
            Button(view, "ConfirmButton").EmitPressed();
            Assert.That(view.Step, Is.EqualTo("welcome"));
        }

        string StartRoute() => LobbyRules.StartRoute(game.Mode, game.TeamSize, duel: game.Duel);

        [TestCase(false)]
        [TestCase(true)]
        public void ANewPlayersPlayStandsOnTheOnlineMatchAgainstAPerson(bool answerIsLate)
        {
            ServerWay way = ANewInstall();
            way.Late = answerIsLate;
            var view = OpenedProfile(new Vector2(1280f, 720f));
            Assert.That(way.Asked, Is.EqualTo(new[] { "GET /v1/status" }), "is online play open? One question, when the step opens");
            Assert.That(StartRoute(), Is.EqualTo("training"), "nothing before CONFIRM");
            Confirms(view);
            Assert.That(game.Mode, Is.EqualTo("lonewolf"));
            Assert.That(game.TeamSize, Is.EqualTo(1));
            Assert.That(game.Duel, Is.False);
            Assert.That(StartRoute(), Is.EqualTo("quick"), "START: QUICK MATCH");
            Assert.That(way.Asked, Has.Count.EqualTo(1));
            var again = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            again.LoadAll();
            Assert.That(again.Mode, Is.EqualTo("lonewolf"), "kept for the next start");
            Assert.That(GameState.DEFAULT_MODE, Is.EqualTo("training"), "the settings themselves begin as before");
        }

        [TestCase("no network", 200, "{}")]
        [TestCase("no answer", 0, "{}")]
        [TestCase("no good answer", 500, "{}")]
        [TestCase("closed for work", 200, "{\"maintenance\": \"BACK AT 6 PM\"}")]
        [TestCase("a newer version only", 200, "{\"min_version_code\": 999999}")]
        public void WhileNoOnlineMatchCanBeFoundPlayStandsOnThePracticeAsBefore(string why, int code, string cfg)
        {
            ServerWay way = ANewInstall(why != "no network");
            way.Code = code;
            way.Cfg = cfg;
            Confirms(OpenedProfile(new Vector2(1280f, 720f)));
            Assert.That(StartRoute(), Is.EqualTo("training"), why);
            Assert.That(game.TeamSize, Is.EqualTo(1));
        }

        /// <summary>One question that was lost, or a network that he switches on while he types his name, does not keep a new player on
        /// the practice: a server that gave no answer is asked again, and one that did is not.</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void AServerThatWasSilentIsAskedAgainWhileTheNameIsTyped(bool network)
        {
            ServerWay way = ANewInstall(network);
            way.Code = 0;
            var view = OpenedProfile(new Vector2(1280f, 720f));
            if (!network)
                Types(view, 60.0);
            way.Code = 200;
            Assert.That(Services.TryGet(out IPhoneLife phone), Is.True);
            ((PhoneLife)phone).SetNet(NetSample.Up(NetKind.Mobile));
            int asked = way.Asked.Count;
            Types(view, 4.2);
            Assert.That(way.Asked, Has.Count.EqualTo(asked + 1), "again after 4 s, however long it had no network");
            Types(view, 60.0);
            Assert.That(way.Asked, Has.Count.EqualTo(asked + 1), "it has answered");
            Confirms(view);
            Assert.That(StartRoute(), Is.EqualTo("quick"));
        }

        [Test]
        public void AServerThatStaysSilentIsAskedLessAndLess()
        {
            ServerWay way = ANewInstall();
            way.Code = 0;
            var view = OpenedProfile(new Vector2(1280f, 720f));
            Types(view, 60.0);
            Assert.That(way.Asked, Has.Count.EqualTo(5), "as the step opens, then after 4, 8, 16 and 20 s");
            Confirms(view);
            Assert.That(StartRoute(), Is.EqualTo("training"));
            Types(view, 60.0);
            Assert.That(way.Asked, Has.Count.EqualTo(5), "not after CONFIRM: the lobby asks");
        }

        static void Types(Login view, double seconds)
        {
            for (double t = 0; t < seconds; t += 0.1)
                view.Process(0.1);
        }

        [TestCase("mode", "lonewolf", 2)]
        [TestCase("mode", "training", 4)]
        [TestCase("duel", true, 1)]
        public void WhoHasChosenAModeOrATeamKeepsIt(string key, object value, int size)
        {
            ANewInstall();
            game.Settings[key] = value;
            game.TeamSize = size;
            string mode = game.Mode;
            bool duel = game.Duel;
            Confirms(OpenedProfile(new Vector2(1280f, 720f)));
            Assert.That(new object[] { game.Mode, game.TeamSize, game.Duel }, Is.EqualTo(new object[] { mode, size, duel }));
        }

        [TestCase("name_set", true)]
        [TestCase("matches", 3L)]
        [TestCase("xp", 40L)]
        public void AnOldPlayersTrainingGroundStays(string key, object value)
        {
            ANewInstall();
            game.Profile[key] = value;
            Confirms(OpenedProfile(new Vector2(1280f, 720f)));
            Assert.That(StartRoute(), Is.EqualTo("training"), "he has played with it (" + key + ")");
        }

        [Test]
        public void ProgressThatComesBackBringsNoSettingsSoPlayStandsOnTheOnlineMatchToo()
        {
            ANewInstall();
            var view = OpenedProfile(new Vector2(1280f, 720f));
            bool notice = false;
            view.RestoreNotice = () => notice;
            view.ClearRestoreNotice = () => notice = false;
            foreach (string key in new[] { "guest_ok", "name_set" })
                game.Profile[key] = true;
            game.Profile["name"] = "WOLFIE";
            game.Profile["xp"] = 4321L;
            notice = true;
            view.Process(0.1);
            Assert.That(view.Step, Is.EqualTo("welcome"));
            Assert.That(StartRoute(), Is.EqualTo("quick"));
        }

        // ------------------------------------------------------------------ CONFIRM

        [Test]
        public void AnEmptyNameIsNotTakenTheHintSaysSoAndTheFieldShakes()
        {
            var view = OpenedProfile(new Vector2(1280f, 720f));
            for (int i = 0; i < 12; i++)
                view.Process(0.1);       // (as the golden: the dots first; the fade in is over)
            var g = Golden.Obj(P()["empty_name"]);
            Assert.That(view.Tweens.Count, Is.EqualTo(0));
            var field = Field(view);
            field.Text = " ?! ";
            Button(view, "ConfirmButton").EmitPressed();
            Assert.That(view.Step, Is.EqualTo((string)g["step"]), "CONFIRM with an empty name writes nothing");
            Assert.That(game.Profile["guest_ok"], Is.EqualTo(false));
            Assert.That(game.Profile["name"], Is.EqualTo("NEO WOLF 7"));
            Assert.That(files.Exists(GameState.PROFILE_PATH), Is.False, "nothing saved");
            Assert.That(GameMarks.Marked("profile created"), Is.False);
            ScreenTree.AssertNode(Hint(view), Golden.Obj(g["hint"]), "the hint");
            Assert.That(Hint(view).text, Is.EqualTo(Login.NAME_EMPTY));
            Assert.That(view.Tweens.Count, Is.EqualTo(Golden.I(g["tweens"])), "one tween: the shake");
            foreach (var e in Golden.List(g["shake"]))
            {
                var f = Golden.List(e);
                view.Tweens.Step(0.02);
                Assert.That(field.style.translate.value.x.value, Is.EqualTo(Golden.F(f[1])).Within(1e-4f), "the field's x at " + Golden.Num(f[0]) + " s");
            }
            // a name again: the rules come back
            field.Text = "NEO";
            field.EmitTextChanged();
            ScreenTree.AssertNode(Hint(view), WithOwnWords(Golden.Obj(g["hint_after_refresh"]), "NameHint", "NAME_HINT", Login.NAME_HINT, "the hint after a name"), "the hint after a name");
        }

        /// <summary>
        /// login_check _check_confirm and _welcome: CONFIRM with a name writes it (cleaned), name_set, guest_ok, the
        /// chosen picture and card and saves; it reports "profile created"; WELCOME: the choices fade, the card moves
        /// to the middle and grows, the title pops in over it and the line under it, frame by frame as Godot's tweens;
        /// the cut to the lobby comes 1.7 s after CONFIRM, once.
        /// </summary>
        [Test]
        public void ConfirmMakesTheProfileAndWelcomeCutsToTheLobby()
        {
            var view = OpenedProfile(new Vector2(1280f, 720f));
            view.Tweens.Step(0.3);       // (the fade in is over)
            Assert.That(view.Tweens.Count, Is.EqualTo(0));
            var w = Golden.Obj(P()["welcome"]);
            var box = view.ProfileBox;
            var boxSize = Golden.List(w["box_size"]);
            Assert.That(box.style.width.value.value, Is.EqualTo(Golden.F(boxSize[0])), "the box's width");
            Assert.That(box.style.height.value.value, Is.EqualTo(Golden.F(boxSize[1])), "and height");
            var from = Golden.List(w["card_from"]);
            Assert.That(view.CardPosition(), Is.EqualTo(new Vector2(Golden.F(from[0]), Golden.F(from[1]))), "where the card starts");
            Button(view, "Avatar_shadow").EmitPressed();
            Button(view, "Banner_scope").EmitPressed();
            var field = Field(view);
            field.Text = "  neo wolf-7 ";
            field.EmitTextChanged();
            Button(view, "ConfirmButton").EmitPressed();
            var p = game.Profile;
            Assert.That(p["name"], Is.EqualTo("NEO WOLF-7"));
            Assert.That(p["name_set"], Is.EqualTo(true));
            Assert.That(p["guest_ok"], Is.EqualTo(true));
            Assert.That(p["avatar"], Is.EqualTo("shadow"));
            Assert.That(p["banner"], Is.EqualTo("scope"));
            Assert.That(GV.Int(p.Get("created", 0L)), Is.GreaterThan(0L), "saved: the first save stamps created");
            Assert.That(files.Exists(GameState.PROFILE_PATH), Is.True);
            Assert.That(GameMarks.Marked("profile created"), Is.True, "CONFIRM reports the profile");
            Assert.That(log.Lines, Does.Contain("[LoneWolf] profile created"));
            Assert.That(GameScenes.GuestOk(game), Is.True, "goto_login: a player who passed the guest login goes straight to the lobby");
            Assert.That(GameScenes.LoginScene(GameScenes.GuestOk(game)), Is.EqualTo(SceneNames.Lobby));
            // WELCOME
            Assert.That(view.Step, Is.EqualTo((string)w["step"]));
            Assert.That(field.Editable, Is.EqualTo((bool)w["editable"]), "the field takes no more typing");
            Assert.That(view.Fading.Count, Is.EqualTo(Golden.I(w["fading"])));
            Assert.That(view.Tweens.Count, Is.EqualTo(Golden.I(w["tweens"])), "the fades, the card's, the title's and the cut's tweens");
            var hi = box.Q<Label>("Welcome");
            var line = (Label)box[box.childCount - 1];
            ScreenTree.AssertNode(hi, Golden.Obj(w["welcome"]), "WELCOME");
            ScreenTree.AssertNode(line, Golden.Obj(w["line"]), "the line under it");
            var fading0 = view.Fading[0];
            foreach (var e in Golden.List(w["frames"]))
            {
                var f = Golden.List(e);
                string at = "at " + Golden.Num(f[0]) + " s";
                view.Tweens.Step(0.05);
                var pos = view.CardPosition();
                Assert.That(pos.x, Is.EqualTo(Golden.F(f[1])).Within(1e-3f), at + ": the card's x");
                Assert.That(pos.y, Is.EqualTo(Golden.F(f[2])).Within(1e-3f), at + ": the card's y");
                Assert.That(ScaleX(view.NameCard), Is.EqualTo(Golden.F(f[3])).Within(1e-5f), at + ": the card's scale");
                Assert.That(view.NameCard.style.scale.value.value.y, Is.EqualTo(ScaleX(view.NameCard)), at + ": both ways");
                Assert.That(Alpha(fading0), Is.EqualTo(Golden.F(f[4])).Within(1e-5f), at + ": the choices' fade");
                Assert.That(Alpha(hi), Is.EqualTo(Golden.F(f[5])).Within(1e-5f), at + ": the title's");
                Assert.That(ScaleX(hi), Is.EqualTo(Golden.F(f[6])).Within(1e-5f), at + ": the title's scale");
                Assert.That(Alpha(line), Is.EqualTo(Golden.F(f[7])).Within(1e-5f), at + ": the line's fade");
            }
            foreach (var c in view.Fading)
                Assert.That(Alpha(c), Is.EqualTo(0f), "every choice gone");
            Assert.That(flow.Calls, Is.Empty, "no cut before 1.7 s (1.65 s)");
            view.Tweens.Step(0.04);
            Assert.That(flow.Calls, Is.Empty, "1.69 s");
            view.Tweens.Step(0.02);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_lobby" }), "1.71 s: Game.goto_lobby(), a cut");
            view.Tweens.Step(1.0);
            Assert.That(flow.Count("goto_lobby"), Is.EqualTo(1), "once");
            Assert.That(view.Tweens.Count, Is.EqualTo(0));
            // CONFIRM again does nothing (the step is WELCOME)
            Button(view, "ConfirmButton").EmitPressed();
            Assert.That(view.Tweens.Count, Is.EqualTo(0));
        }

        [Test]
        public void ProgressThatComesBackWhileTheStepIsOpenSaysWelcomeBack()
        {
            var view = OpenedProfile(new Vector2(1280f, 720f));
            view.Process(0.3);
            int cleared = 0;
            bool notice = false;
            view.RestoreNotice = () => notice;
            view.ClearRestoreNotice = () =>
            {
                cleared++;
                notice = false;
            };
            view.Process(0.1);
            Assert.That(view.Step, Is.EqualTo("profile"), "no notice, nothing");
            // DeviceRestore.apply gave the profile this phone's progress back
            var p = game.Profile;
            p["name"] = "WOLFIE";
            p["avatar"] = "royal";
            p["banner"] = "hive";
            p["xp"] = 4321L;
            notice = true;
            view.Process(0.1);
            Assert.That(cleared, Is.EqualTo(1), "Game.cloud.restore.notice = false");
            Assert.That(view.Step, Is.EqualTo("welcome"));
            Assert.That(Field(view).Text, Is.EqualTo("WOLFIE"));
            Assert.That(view.Avatar, Is.EqualTo("royal"));
            Assert.That(view.Banner, Is.EqualTo("hive"));
            Assert.That(CardName(view).text, Is.EqualTo("WOLFIE"));
            Assert.That(CardAvatar(view).Art, Is.SameAs(Login.AvatarTexture("royal")));
            Assert.That(CardArt(view).Art, Is.SameAs(Login.BannerTexture("hive")));
            Assert.That(CardLevel(view).text, Is.EqualTo(GStr.Format("LV %d", (long)game.Level())), "the level that came back");
            Assert.That(game.Level(), Is.GreaterThan(1));
            Assert.That(GameMarks.Marked("profile restored"), Is.True);
            Assert.That(view.ProfileBox.Q<Label>("Welcome").text, Is.EqualTo("WELCOME BACK"));
            Assert.That(((Label)view.ProfileBox[view.ProfileBox.childCount - 1]).text, Is.EqualTo("NAME, LOOK AND LEVEL ARE BACK. COINS: TYPE YOUR RECOVERY CODE"), "(Godot's: YOUR PROGRESS WAS RESTORED)");
            Assert.That(GameMarks.Marked("profile created"), Is.False, "nothing made: the progress is the restore copy's");
            // (its line says what to do about the coins: it stays 3.2 s, not WELCOME's 1.7)
            Assert.That(UiKit.StringWidth("bold", Login.BACK_LINE, 24), Is.LessThan(Login.COL_W + 32f + Login.CARD.x), "one line under the card");
            view.Tweens.Step(3.1);
            Assert.That(flow.Calls, Is.Empty, "3.1 s: still to read");
            view.Tweens.Step(0.2);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_lobby" }), "3.3 s: the lobby");
        }

        /// <summary>
        /// login.gd _update_id reads `Game.cloud and Game.cloud.restore.notice` itself: the app's Cloud's restore (the
        /// DeviceRestore RegisterNet gives it: IRestoreNotice.Notice) says that progress came back, and _welcome_back sets
        /// it false, so the lobby does not say it again (lobby_friends.gd _say_welcome_back). Before, the login's hooks
        /// were false for good: the restored name and look were never put back and CONFIRM wrote the typed ones over
        /// them.
        /// </summary>
        [Test]
        public void TheCloudsRestoreSaysThatProgressCameBackAndHearsThatItWasSaid()
        {
            var view = OpenedProfile(new Vector2(1280f, 720f));
            view.Process(0.3);
            view.Process(0.1);
            Assert.That(view.Step, Is.EqualTo("profile"), "no Cloud yet: no notice");
            var cloud = RegisterCloud(PLAYER_ID);
            view.Process(0.1);
            Assert.That(view.Step, Is.EqualTo("profile"), "a Cloud that has no restore yet (RegisterNet gives it)");
            cloud.Restore = restore;
            view.Process(0.1);
            Assert.That(view.Step, Is.EqualTo("profile"), "the restore has nothing to say");
            // DeviceRestore.settled (or _take_late) gave the profile this phone's progress back: notice = true
            var p = game.Profile;
            p["name"] = "WOLFIE";
            p["avatar"] = "royal";
            p["banner"] = "hive";
            p["xp"] = 4321L;
            restore.Notice = true;
            view.Process(0.1);
            Assert.That(view.Step, Is.EqualTo("welcome"), "_welcome_back");
            Assert.That(restore.Notice, Is.False, "Game.cloud.restore.notice = false: said once");
            Assert.That(Field(view).Text, Is.EqualTo("WOLFIE"), "the name that came back");
            Assert.That(view.Avatar, Is.EqualTo("royal"));
            Assert.That(view.Banner, Is.EqualTo("hive"));
            Assert.That(view.ProfileBox.Q<Label>("Welcome").text, Is.EqualTo("WELCOME BACK"));
            Assert.That(GameMarks.Marked("profile restored"), Is.True);
            Button(view, "ConfirmButton").EmitPressed();
            Assert.That(GV.Str(game.Profile.Get("name")), Is.EqualTo("WOLFIE"), "CONFIRM writes nothing over it");
            Assert.That(GameMarks.Marked("profile created"), Is.False);
        }

        // ------------------------------------------------------------------ the choices, back

        [Test]
        public void TheTilesChooseTheTabsSwitchTheGridsAndTheCardFollows()
        {
            var view = OpenedProfile(new Vector2(1280f, 720f));
            Assert.That(view.Avatar, Is.EqualTo("emblem"), "the profile's");
            Assert.That(view.Banner, Is.EqualTo("default"));
            Assert.That(CardAvatar(view).Art, Is.SameAs(Login.AvatarTexture("emblem")));
            Assert.That(CardArt(view).Art, Is.SameAs(Login.BannerTexture("default")));
            Assert.That(CardName(view).text, Is.EqualTo("NEO WOLF 7"));
            var pics = view.ProfileBox.Q("Avatars");
            var cards = view.ProfileBox.Q("Banners");
            Assert.That(pics.childCount, Is.EqualTo(game.AvatarIds().Count), "every profile picture can be chosen");
            Assert.That(cards.childCount, Is.EqualTo(GameState.BANNERS.Count), "every name card");
            for (int i = 0; i < pics.childCount; i++)
                Assert.That(pics[i].name, Is.EqualTo("Avatar_" + game.AvatarIds()[i]));
            for (int i = 0; i < cards.childCount; i++)
                Assert.That(cards[i].name, Is.EqualTo("Banner_" + GameState.BANNERS[i]));
            Assert.That(UiLayout.IsVisible(pics) && !UiLayout.IsVisible(cards), Is.True, "the pictures open first");
            audio.Played.Clear();
            Button(view, "Avatar_royal").EmitPressed();
            Assert.That(audio.Played, Is.EqualTo(new List<(string, double)> { ("ui_select", -6.0) }));
            Assert.That(view.Avatar, Is.EqualTo("royal"));
            Assert.That(CardAvatar(view).Art, Is.SameAs(Login.AvatarTexture("royal")), "the preview shows the chosen picture");
            Button(view, "TabCards").EmitPressed();
            Assert.That(!UiLayout.IsVisible(pics) && UiLayout.IsVisible(cards), Is.True, "NAME CARD shows the cards instead");
            Button(view, "Banner_hive").EmitPressed();
            Assert.That(view.Banner, Is.EqualTo("hive"));
            Assert.That(CardArt(view).Art, Is.SameAs(Login.BannerTexture("hive")), "and the chosen card");
            Button(view, "TabPictures").EmitPressed();
            Assert.That(UiLayout.IsVisible(pics) && !UiLayout.IsVisible(cards), Is.True);
            // the field: the card's name follows the typing (cleaned), YOUR NAME dimmed while it has none
            var field = Field(view);
            field.Text = "neo wolf 7!";
            field.EmitTextChanged();
            Assert.That(CardName(view).text, Is.EqualTo("NEO WOLF 7"));
            Assert.That(Alpha(CardName(view)), Is.EqualTo(1f));
            field.Text = "";
            field.EmitTextChanged();
            Assert.That(CardName(view).text, Is.EqualTo("YOUR NAME"));
            Assert.That(Alpha(CardName(view)), Is.EqualTo(0.45f));
            Assert.That(field.MaxLength, Is.EqualTo(GameState.NAME_MAX));
            Assert.That(field.PlaceholderText, Is.EqualTo("YOUR NAME"));
        }

        [Test]
        public void BackReturnsToTheGuestStepAndPlayAsGuestComesBackToTheSameChoices()
        {
            var view = OpenedProfile(new Vector2(1280f, 720f));
            Button(view, "Avatar_royal").EmitPressed();
            Button(view, "Banner_hive").EmitPressed();
            audio.Played.Clear();
            Button(view, "BackButton").EmitPressed();
            Assert.That(audio.Played, Is.EqualTo(new List<(string, double)> { ("ui_back", -4.0) }));
            Assert.That(view.Step, Is.EqualTo("guest"), "the back button returns to the guest login");
            Assert.That(UiLayout.IsVisible(view.GuestStep) && !UiLayout.IsVisible(view.ProfileStep), Is.True);
            Assert.That(Alpha(view.GuestStep), Is.EqualTo(0f), "fading in");
            view.Process(0.1);
            Assert.That(Alpha(view.GuestStep), Is.EqualTo(0.5f).Within(1e-6f), "over 0.2 s");
            view.Process(0.1);
            Assert.That(Alpha(view.GuestStep), Is.EqualTo(1f));
            view.GuestButton.EmitPressed();
            Assert.That(view.Step, Is.EqualTo("profile"));
            Assert.That(view.Avatar, Is.EqualTo("royal"), "the choices are kept");
            Assert.That(view.Banner, Is.EqualTo("hive"));
            view.GoBack();               // Android back
            Assert.That(view.Step, Is.EqualTo("guest"), "back returns to the guest login");
            Assert.That(view.Modal, Is.Null, "without asking to quit");
            view.GoBack();
            Assert.That(view.Modal?.name, Is.EqualTo("QuitDialog"), "back on the guest step asks");
        }

        /// <summary>
        /// RANDOM (shots_login _profile_tour; login_check _check_confirm's "the name field offers a valid name" for a
        /// new player): a valid name, new each tap, and the card shows it (GameState.RandomName: Godot's global random
        /// numbers, Pcg32.Global).
        /// </summary>
        [Test]
        public void RandomRollsAValidNameAndTheCardShowsIt()
        {
            game.Profile["name_set"] = false;
            var view = OpenedProfile(new Vector2(1280f, 720f));
            var field = Field(view);
            Assert.That(field.Text.Length, Is.GreaterThan(0), "a new player's field offers a name");
            Assert.That(game.CleanName(field.Text), Is.EqualTo(field.Text), "a valid one");
            string before = field.Text;
            string rolled = before;
            for (int i = 0; i < 5 && rolled == before; i++)
            {
                Button(view, "NameRandom").EmitPressed();
                rolled = field.Text;
            }
            Assert.That(rolled, Is.Not.EqualTo(before), "RANDOM rolls a new name");
            Assert.That(game.CleanName(rolled), Is.EqualTo(rolled));
            Assert.That(CardName(view).text, Is.EqualTo(rolled), "the preview shows it");
        }

        /// <summary>
        /// login_check _check_delete_my_data, the login's half (and _check_routing): DELETE MY DATA leaves a new
        /// install's memory (GameState.Profile = null, no player ID) and opens the guest login, which starts over:
        /// the guest step, then the profile step with a new install's picture and card and CREATING. (The settings
        /// panel's half, asked twice, the waiting screen and the notice, comes with settings_account.gd.)
        /// </summary>
        [Test]
        public void AfterDeleteMyDataTheGuestLoginStartsOver()
        {
            Login.CreateProfile(game, "doomed", "royal", "hive");
            Assert.That(GameScenes.LoginScene(GameScenes.GuestOk(game)), Is.EqualTo(SceneNames.Lobby), "a player who passed it: the lobby");
            game.Profile = null;             // DELETE MY DATA: a new install's profile
            game.AfterDeleteMyData();
            Assert.That(game.Profile["guest_ok"], Is.EqualTo(false));
            Assert.That(GameScenes.LoginScene(GameScenes.GuestOk(game)), Is.EqualTo(SceneNames.Login), "a new player: the guest login");
            var view = Make(new Vector2(1280f, 720f));
            Assert.That(view.Step, Is.EqualTo("guest"));
            view.GuestButton.EmitPressed();
            Assert.That(view.Step, Is.EqualTo("profile"));
            Assert.That(view.Avatar, Is.EqualTo("emblem"), "a new install's picture");
            Assert.That(view.Banner, Is.EqualTo("default"), "and card");
            Assert.That(PlayerId(view).text, Is.EqualTo("CREATING."), "no player ID");
            Assert.That(CardLevel(view).text, Is.EqualTo("LV 1"));
            string n = Field(view).Text;
            Assert.That(n.Length > 0 && game.CleanName(n) == n, Is.True, "a random name: " + n);
            Assert.That(n, Is.Not.EqualTo("DOOMED"));
        }

        /// <summary>
        /// RANDOM and a picture tile tapped while the name is being typed (a real tap: a finger's and the mouse's
        /// events through the panel by position). Both are FOCUS_NONE in Godot, so the field keeps the focus (the
        /// phone's keyboard stays up) and RANDOM puts its new name in it, as in Godot (UiFocus).
        /// </summary>
        [TestCase(true)]
        [TestCase(false)]
        public void RandomAndATileTappedWhileTypingLeaveTheFieldTyping(bool touch)
        {
            using var s = new OnPanel(fonts, new Vector2(1280f, 720f));
            var view = s.View;
            view.GuestButton.EmitPressed();
            ScreenTree.LayOut(view);
            ScreenTree.LayOut(view);
            var field = Field(view);
            field.Focus();
            Assert.That(field.HasFocus, Is.True, "typing the name");
            string typed = field.Text;
            var dice = Button(view, "NameRandom");
            string rolled = typed;
            for (int i = 0; i < 5 && rolled == typed; i++)
            {
                Press.TapOn(dice, touch);
                Assert.That(field.HasFocus, Is.True, "RANDOM (FOCUS_NONE) leaves the field typing");
                rolled = field.Text;
            }
            Assert.That(rolled, Is.Not.EqualTo(typed), "RANDOM's name is in the field");
            Assert.That(game.CleanName(rolled), Is.EqualTo(rolled));
            string other = null;
            foreach (var id in game.AvatarIds())
                if (id != view.Avatar)
                {
                    other = id;
                    break;
                }
            Assert.That(other, Is.Not.Null);
            Press.TapOn(view.ProfileBox.Q<UiButton>("Avatar_" + other), touch);
            Assert.That(view.Avatar, Is.EqualTo(other), "the tile's tap chose its picture");
            Assert.That(field.HasFocus, Is.True, "a picture tile (FOCUS_NONE) leaves the field typing too");
        }

        // ------------------------------------------------------------------ what the step draws itself

        [Test]
        public void ATileDrawsItsArtCoveredOutlinedAndTickedWhenChosen()
        {
            var ci = new PolyCanvas();
            var hive = Login.BannerTexture("hive");
            Login.DrawTile(ci, Login.BANNER_TILE, hive, true, false);
            Assert.That(ci.Ops[0].Kind, Is.EqualTo(PolyCanvas.OpKind.Rect), "the dark ground");
            Assert.That(ci.Ops[0].Color, Is.EqualTo(new Color(0.1f, 0.1f, 0.12f, 0.92f)));
            var art = ci.Ops[1];
            Assert.That(art.Kind, Is.EqualTo(PolyCanvas.OpKind.Texture));
            Assert.That(art.Texture, Is.SameAs(hive.texture));
            Assert.That(art.Rect, Is.EqualTo(new Rect(3f, 3f, 180f, 56f)), "inside a 3 px frame");
            Assert.That(art.Color, Is.EqualTo(Color.white), "chosen: as it is");
            // _draw_cover: 600 x 200 over 180 x 56 is cut top and bottom (centred), never stretched
            float want = 180f / 56f, srcH = 600f / want, srcY = (200f - srcH) * 0.5f;
            Assert.That(art.Part.x, Is.EqualTo(0f));
            Assert.That(art.Part.width, Is.EqualTo(1f));
            Assert.That(art.Part.y, Is.EqualTo((200f - srcY - srcH) / 200f).Within(1e-6f), "v up");
            Assert.That(art.Part.height, Is.EqualTo(srcH / 200f).Within(1e-6f));
            var outline = ci.Ops[2];
            Assert.That(outline.Kind, Is.EqualTo(PolyCanvas.OpKind.Polyline), "the outline (draw_rect, not filled)");
            Assert.That(outline.Color, Is.EqualTo(UiKit.ACCENT));
            Assert.That(outline.Width, Is.EqualTo(3f));
            Assert.That(ci.Ops.Count, Is.GreaterThan(3), "and the tick corner");

            var other = new PolyCanvas();
            Login.DrawTile(other, Login.TILE, Login.AvatarTexture("royal"), false, true);
            Assert.That(other.Ops.Count, Is.EqualTo(4), "the ground, the art, the veil while held, the outline: no tick");
            Assert.That(other.Ops[1].Color, Is.EqualTo(new Color(0.82f, 0.82f, 0.82f)), "not chosen: dimmed");
            // the portrait's part of its bundle (PORTRAIT_CROP: 88, 2, 104 x 104 of 300 x 400), square in a square
            Assert.That(other.Ops[1].Part.x, Is.EqualTo(88f / 300f).Within(1e-6f));
            Assert.That(other.Ops[1].Part.y, Is.EqualTo((400f - 2f - 104f) / 400f).Within(1e-6f));
            Assert.That(other.Ops[1].Part.width, Is.EqualTo(104f / 300f).Within(1e-6f));
            Assert.That(other.Ops[1].Part.height, Is.EqualTo(104f / 400f).Within(1e-6f));
            Assert.That(other.Ops[2].Kind, Is.EqualTo(PolyCanvas.OpKind.Rect));
            Assert.That(other.Ops[2].Color, Is.EqualTo(new Color(1f, 1f, 1f, 0.12f)), "the veil");
            Assert.That(other.Ops[3].Color, Is.EqualTo(new Color(1f, 1f, 1f, 0.2f)));
            Assert.That(other.Ops[3].Width, Is.EqualTo(1f));
        }

        [Test]
        public void TheBackButtonDrawsAChevron()
        {
            var ci = new PolyCanvas();
            Login.DrawBackChevron(ci, new Vector2(56f, 56f));
            Assert.That(ci.Ops.Count, Is.EqualTo(1));
            var op = ci.Ops[0];
            Assert.That(op.Kind, Is.EqualTo(PolyCanvas.OpKind.Polyline));
            Assert.That(op.Color, Is.EqualTo(UiKit.TEXT));
            Assert.That(op.Width, Is.EqualTo(3.5f));
            Assert.That(op.Antialiased, Is.True);
            float r = 56f * 0.17f;
            var c = new Vector2(28f, 28f);
            Assert.That(ci.Points[op.Start], Is.EqualTo(c + new Vector2(r * 0.5f, -r * 1.25f)));
            Assert.That(ci.Points[op.Start + 1], Is.EqualTo(c + new Vector2(-r * 0.75f, 0f)));
            Assert.That(ci.Points[op.Start + 2], Is.EqualTo(c + new Vector2(r * 0.5f, r * 1.25f)));
        }

        // ------------------------------------------------------------------ the profile tour laid out (shots_login)

        /// <summary>
        /// tests/shots_login.gd _profile_tour on the screen laid out (its 1560 x 720, 1280 x 720 and 1024 x 768 runs):
        /// PLAY AS GUEST opens the profile setup, which reports itself, the name field and CONFIRM (where they are,
        /// once laid out); nothing is written before CONFIRM; the field offers a valid name and sits above the
        /// on-screen keyboard; every picture and card can be chosen, the pictures and the cards are two tabs; the
        /// controls on the screen, tall enough and apart; a tap picks a picture and a card and the preview shows
        /// them; an empty name is not taken; back returns to the guest login and PLAY AS GUEST to the same choices;
        /// CONFIRM writes the profile and WELCOME cuts to the lobby. (RANDOM: RandomRollsAValidNameAndTheCardShowsIt;
        /// the player ID made on the phone: ThePlayerIdIsMadeOnThePhoneWithoutGoingOnline; the lobby's own name
        /// prompt comes with the lobby; its screenshots wait for uwrun shot.)
        /// </summary>
        [TestCase(1560f, 720f)]
        [TestCase(1280f, 720f)]
        [TestCase(1024f, 768f)]
        public void TheProfileTourLaidOut(float windowW, float windowH)
        {
            var size = UiRoot.CanvasSize(new Vector2(windowW, windowH));
            using var s = new OnPanel(fonts, size);
            var view = s.View;
            view.Process(1.0 / 60.0);
            view.GuestButton.EmitPressed();
            view.Process(1.0 / 60.0);        // _mark_profile, on the next frame
            ScreenTree.LayOut(view);
            ScreenTree.LayOut(view);
            var field = Field(view);
            Assert.That(field, Is.Not.Null);
            Assert.That(view.Step, Is.EqualTo("profile"), "PLAY AS GUEST opens the profile setup");
            Assert.That(GameMarks.Marked("profile setup") && GameMarks.Marked("ui name_field") && GameMarks.Marked("ui confirm"), Is.True,
                "the profile setup reports itself, the name field and CONFIRM (" + string.Join(" | ", log.Lines) + ")");
            var scale = UiRoot.Scale(new Vector2(Screen.width, Screen.height));
            var confirm = Button(view, "ConfirmButton");
            foreach (var (what, c) in new[] { ("name_field", (VisualElement)field), ("confirm", (VisualElement)confirm) })
            {
                var mid = c.worldBound.center * scale;
                Assert.That(log.Lines, Does.Contain(GStr.Format("[LoneWolf] ui %s %d %d", what, (long)Math.Round(mid.x, MidpointRounding.AwayFromZero),
                    (long)Math.Round(mid.y, MidpointRounding.AwayFromZero))), what + ": its middle, in screen pixels");
            }
            Assert.That(game.Profile["guest_ok"], Is.EqualTo(false), "nothing is written before CONFIRM");
            Assert.That(game.CleanName(field.Text) == field.Text && field.Text.Length > 0 && field.MaxLength == GameState.NAME_MAX, Is.True,
                "the name field offers a valid name (" + field.Text + "), 14 characters at most");
            Assert.That(s.On(field).yMax, Is.LessThan(size.y * 0.42f), "the name field sits in the top part of the screen, above the on-screen keyboard");
            var pics = new List<VisualElement>();
            foreach (var id in game.AvatarIds())
                pics.Add(view.Q("Avatar_" + id));
            var cards = new List<VisualElement>();
            foreach (var id in GameState.BANNERS)
                cards.Add(view.Q("Banner_" + id));
            Assert.That(pics.Contains(null) || cards.Contains(null), Is.False, "every profile picture and name card can be chosen");
            var tabPics = Button(view, "TabPictures");
            var tabCards = Button(view, "TabCards");
            var card = view.NameCard;
            var pid = PlayerId(view);
            var badge = view.Q("GuestBadge");
            Assert.That(pics.TrueForAll(VisibleInTree) && cards.TrueForAll(c => !VisibleInTree(c)), Is.True,
                "the pictures and the cards are two tabs, the pictures open first");
            var controls = new List<VisualElement>(pics)
            {
                field, Button(view, "NameRandom"), Button(view, "BackButton"), tabPics, tabCards, card, pid, confirm, Hint(view), badge,
            };
            // the controls placed by their anchors at their own sizes (their minimum sizes too)
            Assert.That(s.On(confirm).size, Is.EqualTo(new Vector2(340f, 84f)), "CONFIRM 340 x 84");
            Assert.That(s.On(Button(view, "BackButton")).size, Is.EqualTo(new Vector2(56f, 56f)), "the back button 56 px square");
            Assert.That(s.On(card).size, Is.EqualTo(Login.CARD), "the card preview");
            foreach (var c in controls)
                AssertInside(s, c, size);
            var tall = new List<VisualElement>(pics) { field, Button(view, "NameRandom"), Button(view, "BackButton"), tabPics, tabCards, confirm };
            foreach (var c in tall)
                AssertTall(s, c, 56f);
            foreach (var c in new List<VisualElement>(pics) { tabPics, tabCards, card, pid, badge })
                AssertApart(s, c, confirm);
            AssertApart(s, card, badge);
            foreach (var c in new List<VisualElement>(pics) { tabPics, tabCards })
                AssertApart(s, card, c);
            // the left column LEFT_W wide as Godot's, the name field and the tabs filling it, the grids from its
            // left edge, the name rules in one line; short of the preview
            var left = s.On(view.ProfileBox[1]);
            Assert.That(left.width, Is.EqualTo(Login.LEFT_W), "the left column's width");
            Assert.That(s.On(field).width, Is.EqualTo(Login.LEFT_W - 10f - 164f), "the name field fills its row (RANDOM 164 px, 10 px apart)");
            Assert.That(s.On(tabPics).width, Is.EqualTo((Login.LEFT_W - 2f) * 0.5f), "the tabs share theirs");
            Assert.That(s.On(pics[0]).x, Is.EqualTo(left.x).Within(1f), "the pictures from the left edge (to a screen pixel)");
            Assert.That(s.On(pics[5]).xMax, Is.EqualTo(left.x + Login.COL_W).Within(1f), "six a row fill COL_W");
            Assert.That(s.On(Hint(view)).height, Is.LessThan(1.5f * (UiKit.Ascent("semi", 16) + UiKit.Descent("semi", 16))),
                "the name rules in one line");
            Assert.That(left.xMax, Is.LessThanOrEqualTo(s.On(card).xMin), "short of the preview");

            tabCards.EmitPressed();
            ScreenTree.LayOut(view);
            Assert.That(cards.TrueForAll(VisibleInTree) && pics.TrueForAll(c => !VisibleInTree(c)), Is.True, "NAME CARD shows the cards instead");
            foreach (var c in cards)
            {
                AssertInside(s, c, size);
                AssertTall(s, c, 56f);
                AssertApart(s, c, confirm);
                AssertApart(s, c, card);
            }
            tabPics.EmitPressed();
            Button(view, "Avatar_royal").EmitPressed();
            tabCards.EmitPressed();
            Button(view, "Banner_hive").EmitPressed();
            Assert.That(view.Avatar == "royal" && view.Banner == "hive", Is.True, "a tap picks a picture and a card");
            Assert.That(CardArt(view).Art == Login.BannerTexture("hive") && CardAvatar(view).Art == Login.AvatarTexture("royal"), Is.True,
                "the preview shows the chosen picture and card");
            // an empty name is not taken: the hint says what to do
            field.Text = "  !! ";
            field.EmitTextChanged();
            confirm.EmitPressed();
            view.Process(0.4);
            Assert.That(view.Step == "profile" && !GV.Truthy(game.Profile["guest_ok"]), Is.True, "CONFIRM with an empty name does nothing");
            Assert.That(Hint(view).text, Is.EqualTo(Login.NAME_EMPTY), "the hint asks for a name");
            // back returns to the guest login; PLAY AS GUEST comes back to the same choices
            view.GoBack();
            view.Process(0.4);
            ScreenTree.LayOut(view);
            Assert.That(view.Step == "guest" && VisibleInTree(view.GuestButton), Is.True, "back returns to the guest login");
            view.GuestButton.EmitPressed();
            view.Process(0.5);
            Assert.That(view.Step == "profile" && view.Avatar == "royal", Is.True, "the choices are kept");
            field.Text = "neo wolf 7";
            field.EmitTextChanged();
            confirm.EmitPressed();
            var p = game.Profile;
            Assert.That(GV.Str(p["name"]) == "NEO WOLF 7" && GV.Truthy(p["name_set"]) && GV.Truthy(p["guest_ok"]) && GV.Str(p["avatar"]) == "royal"
                && GV.Str(p["banner"]) == "hive" && GV.Int(p.Get("created", 0L)) > 0, Is.True,
                "CONFIRM writes the name, the picture, the card and the login, and saves");
            Assert.That(GameMarks.Marked("profile created"), Is.True, "the profile is reported created");
            for (int i = 0; i < 120 && flow.Calls.Count == 0; i++)
                view.Process(1.0 / 60.0);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_lobby" }), "WELCOME opens the lobby");
        }
    }
}
