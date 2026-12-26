using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using WolfArena.Core.Rules.Character;
using static WolfArena.UI.Tests.Golden;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// STEP 1d: the images of the Godot game's assets/ui that the kit and LOADING draw (and since STEP 2's login, the
    /// profile step's pictures, name cards and outfit portraits; since the settings' first part, DISPLAY's pictures, and
    /// since its second part, the preview pages' and the HUD page's)
    /// are copied into Resources/Art/UI under the same names, byte for byte the pin's files, and
    /// Scripts/Editor/Import/UiImport.cs
    /// imports each one as Godot imports it: Goldens/UI/ui_art.json holds every assets/ui file at the pin with the
    /// [params] of its .import file, its size and its SHA-256. An icon that the HUD draws, the guns' too, lies in
    /// Resources/Art/Hud alone: the screens find it there (UiKit.Picture). Goldens/UI/pictures.json holds every picture and model
    /// of the game (assets), and each one that this game has too is Godot's file, but for the few named here. Both are made
    /// again with make_ui.gd "--art" when a picture of the Godot game changes; then copy the changed files over their copies.
    /// </summary>
    public sealed class UiArtTests
    {
        const string FOLDER = "Assets/WolfArena/Resources/Art/UI/";
        const string GODOT_FOLDER = "assets/ui/";
        const string ICONS = GODOT_FOLDER + "icons/";
        const string HUD_FOLDER = "Assets/WolfArena/Resources/Art/Hud/";

        /// <summary>The game's own pictures that fill a page, none of them Godot's: their folder, each file and what it shows
        /// (Tools/ported_from/look.txt).</summary>
        const string LOOK_FOLDER = "Resources/Art/Look/";
        static readonly Dictionary<string, string> Large = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["results_place.jpg"] = "the hall the results' hero stands in",
            ["duel.jpg"] = "two of our people aiming at each other in that hall, the picture of the 1 VS 1",
            ["squad.jpg"] = "all four of them running, the picture of a team's match",
            ["practice.jpg"] = "one of them shooting at a target, the picture of TRAINING GROUND",
        };

        /// <summary>Godot's icons that nothing here draws, so the app does not carry them, and why.</summary>
        static readonly Dictionary<string, string> Undrawn = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["v_profile"] = "the lobby's PROFILE button: the player's own card is that page's one door",
            ["v_prone"] = "hud.gd's spare sign of PRONE (GLYPH_FALLBACK): its own sign is always there, and every match kept this one in its memory",
            ["v_sprint"] = "the same of RUN",
        };

        /// <summary>The pictures and models of the game that are not Godot's file, and why.</summary>
        static readonly Dictionary<string, string> Differ = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Resources/Art/UI/avatars/night_mask.png"] = "our own profile pictures (Tools/look/make_pictures.py): a man, his scarf and a lamp",
            ["Resources/Art/UI/avatars/howler.png"] = "the same: the moon over flood water",
            ["Resources/Art/UI/avatars/frostbite.png"] = "the same: a rain hood",
            ["Resources/Art/UI/avatars/neon_fang.png"] = "the same: a neon sign",
            ["Resources/Art/UI/avatars/feral.png"] = "the same: a welder's mask",
            ["Resources/Art/UI/avatars/claw_mark.png"] = "the same: a steel plate with three holes",
            ["Resources/Art/UI/avatars/visor.png"] = "the same: the helmet, its visor mirrors the works",
            ["Resources/Art/UI/avatars/toxic.png"] = "the same: the gas mask, smoke before a tiled wall",
            ["Resources/Art/UI/banners/banner_7.png"] = "our own name cards (the same script): a night train",
            ["Resources/Art/UI/banners/banner_8.png"] = "the same: the red moon over the works",
            ["Resources/Art/UI/banners/banner_9.png"] = "the same: a storm over the power line",
            ["Resources/Art/UI/banners/banner_12.png"] = "the same: the gold cup on teal rays",
            ["Resources/Art/Aura/aura_wolf.png"] = "our own light behind his shoulder (the same script): a breaking wave",
            ["Resources/Art/Hud/badge_elim.png"] = "our own badge of an elimination (the same script): a flash of six points on a dark plate",
            ["Resources/Art/UI/bundle_default.png"] = "ROOKIE's portrait in the shirt that hangs (tests/portrait_bundle.gd)",
            ["Resources/Art/character/character.glb"] = "without its 21 pictures: they lie beside it, packed for the phone (CharacterPictures.cs); the first shirt hangs (tools/character/tee_shape.py)",
            ["Resources/Art/character/character_shadow_Top.jpg"] = "dark cloth with its folds, seams and pocket, not black (tools/character/cloth_pictures.py)",
            ["Resources/Art/character/character_shadow_Pants.jpg"] = "the same",
            ["Resources/Art/character/character_shadow_Helmet.jpg"] = "the same",
            ["Resources/Art/character/character_shadow_Gloves.jpg"] = "the same",
            ["Resources/Art/character/character_hair.jpg"] = "the same script: dark brown, not black",
            ["Resources/Art/character/anims_extra2.glb"] = "Godot's clips and one of our own, lobby_easy (tools/character/lobby_easy.py)",
            ["Resources/Art/character/meshy/hero_75.glb"] = "the header's line about the tool that made it; the rest is Godot's",
            ["Resources/Art/character/meshy/orange.glb"] = "the same line, and the hole in his hood is closed (tools/character/meshy_mend.py)",
            ["Resources/Art/character/meshy/purple.glb"] = "the same line",
            ["Resources/Art/character/meshy/yellow.glb"] = "the same line",
            ["Resources/Art/Hud/v_wall.png"] = "the shield wall is a wall of sand bags here (Tools/look/make_look.py)",
            ["Resources/Art/Hud/v_zone.png"] = "the closing zone is a flood here: rain on waves (Tools/look/make_flood.py)",
            ["Resources/Art/Hud/stance_sprint.png"] = "our own man in his hooded raincoat, with empty hands (Tools/look/make_stances.py)",
            ["Resources/Art/Hud/stance_jump.png"] = "the same: over the arc he leaves the ground from",
            ["Resources/Art/Hud/stance_crouch.png"] = "the same: under a small arrow down",
            ["Resources/Art/Hud/stance_prone.png"] = "the same: flat over the water",
            ["Resources/Art/UI/lobby_skyline.png"] = "the lobby's own yard under a monsoon evening's sky (Tools/look/monsoon_hall.py, yard_card.py)",
            ["Resources/Art/UI/keyart_clean.jpg"] = "our four people in our own goods hall in the monsoon (Tools/ported_from/look.txt)",
            ["Resources/Art/UI/mode_lonewolf.jpg"] = "two of them aiming at each other in that hall (duel.jpg, small)",
            ["Resources/Art/UI/banners/banner_3.png"] = "in our own teal, not yellow (Tools/look/make_look.py)",
            ["Resources/Art/UI/banners/banner_5.png"] = "the same",
            ["Resources/Boot/boot_splash.png"] = "the same sign on the pages' ink, one ground from the icon to the first page (Tools/ported_from/core.txt)",
            ["Resources/Art/Hud/v_fire.png"] = "FIRE's own sign, a rifle round with two pale sparks (Tools/look/make_look.py)",
            ["Resources/Art/Textures/muzzle_flash.png"] = "four single flashes of our own (Tools/art/make_pictures.py)",
            ["Resources/Art/Textures/hazard_stripes.png"] = "river gauge boards for the stripes (Tools/art/make_pictures.py)",
            ["Resources/Art/Textures/signs.png"] = "plain enamel plates (the same script)",
            ["Resources/Art/Textures/floor_hatch.png"] = "the floor's worn frame and the hall's number (the same script)",
        };

        /// <summary>The pictures that only this game has, and what paints them.</summary>
        static readonly Dictionary<string, string> Ours = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Resources/Art/Look/practice_small.jpg"] = "practice.jpg, small: TRAINING GROUND's row on the mode page",
            ["Resources/Art/UI/bundle_w_jugnu.png"] = "the portrait of a look of our own, as the others' (tests/portrait_bundle.gd with her body)",
            ["Resources/Art/UI/bundle_w_koel.png"] = "the same",
            ["Resources/Art/UI/bundle_m_garaj.png"] = "the same",
            ["Resources/Art/UI/bundle_m_cheel.png"] = "the same",
            ["Shaders/Resources/WaterRipple.png"] = "the slope of the flood's small waves (tools/media/make_water.py)",
            ["Resources/Art/character/character_default_Top.jpg"] = "the first shirt's folds, seams and stripe (tools/character/cloth_pictures.py)",
            ["Resources/Art/character/meshy/jugnu.glb"] = "the body of a look of our own (Licences.txt)",
            ["Resources/Art/character/meshy/jugnu_albedo.jpg"] = "her colours",
            ["Resources/Art/character/meshy/jugnu_normal.png"] = "her relief",
            ["Resources/Art/character/meshy/jugnu_orm.jpg"] = "how rough and how much of metal",
            ["Resources/Art/character/meshy/koel.glb"] = "the body of a look of our own (Licences.txt)",
            ["Resources/Art/character/meshy/koel_albedo.jpg"] = "her colours",
            ["Resources/Art/character/meshy/koel_normal.png"] = "her relief",
            ["Resources/Art/character/meshy/koel_orm.jpg"] = "how rough and how much of metal",
            ["Resources/Art/character/meshy/garaj.glb"] = "the body of a look of our own (Licences.txt)",
            ["Resources/Art/character/meshy/garaj_albedo.jpg"] = "his colours",
            ["Resources/Art/character/meshy/garaj_normal.png"] = "his relief",
            ["Resources/Art/character/meshy/garaj_orm.jpg"] = "how rough and how much of metal",
            ["Resources/Art/character/meshy/cheel.glb"] = "the body of a look of our own (Licences.txt)",
            ["Resources/Art/character/meshy/cheel_albedo.jpg"] = "his colours",
            ["Resources/Art/character/meshy/cheel_normal.png"] = "his relief",
            ["Resources/Art/character/meshy/cheel_orm.jpg"] = "how rough and how much of metal",
            ["Resources/Art/Look/level_frames.png"] = "the frames that a level puts round a player's picture (Tools/art/level_frames.py)",
            ["Resources/Art/Aura/look_sheet.png"] = "the small pictures that fly round an outfit in the lobby (Tools/art/look_sheet.py)",
            ["Resources/Art/character/meshy/cheel_glow.png"] = "where the light in his clothes is (Tools/art/look_glow.py)",
            ["Resources/Art/character/meshy/garaj_glow.png"] = "the same",
            ["Resources/Art/character/meshy/koel_glow.png"] = "the same, hers",
            ["Resources/Art/character/meshy/jugnu_glow.png"] = "the same, hers",
            ["Resources/Art/Hud/emote_wave.png"] = "an emote's picture on the wheel, drawn from its own move (tools/character/emotes_look.py)",
            ["Resources/Art/Hud/emote_come.png"] = "the same",
            ["Resources/Art/Hud/emote_clap.png"] = "the same",
            ["Resources/Art/Hud/emote_laugh.png"] = "the same",
            ["Resources/Art/Hud/emote_salute.png"] = "the same",
            ["Resources/Art/Hud/emote_dhol.png"] = "the same",
            ["Resources/Art/Hud/emote_rain.png"] = "the same",
            ["Resources/Art/Hud/emote_champion.png"] = "the same",
            ["Resources/Art/Hud/emote_sixer.png"] = "the same",
            ["Resources/Art/Hud/emote_kick.png"] = "the same",
            ["Resources/Art/Hud/emote_thok.png"] = "the same",
            ["Resources/Art/Hud/emote_swag.png"] = "the same",
            ["Resources/Art/Look/sight_2x.png"] = "the ring of a 2x sight, which one looks through (Tools/look/make_sight.py)",
            ["Resources/Art/Hud/v_guns.png"] = "the lobby's way to GUNS, our own pistol's outline (tools/guns/make_icon.py)",
            ["Resources/Art/guns/pick_ar.png"] = "a gun of ours in colour, from its own model (tools/guns/paint_guns.py)",
            ["Resources/Art/guns/pick_smg.png"] = "the same",
            ["Resources/Art/guns/pick_lever.png"] = "the same",
            ["Resources/Art/guns/pick_sg.png"] = "the same",
            ["Resources/Art/guns/pick_pistol.png"] = "the same",
            ["Resources/Art/guns/pick_sniper.png"] = "the same",
            ["Resources/Art/guns/pick_ak.png"] = "the same",
            ["Resources/Art/guns/pick_groza.png"] = "the same",
            ["Resources/Art/guns/pick_bizon.png"] = "the same",
            ["Resources/Art/guns/pick_m1917.png"] = "the same",
            ["Resources/Art/guns/pick_sks.png"] = "the same",
            ["Resources/Art/guns/pick_kar98k.png"] = "the same",
            ["Resources/Art/guns/pick_sidearm.png"] = "the same",
            ["Resources/Art/Textures/sandbags.png"] = "the shield wall's sand bags (Tools/art/make_pictures.py)",
            ["Resources/Art/Textures/window_view.png"] = "the harbour outside the hall's windows (the same script)",
            ["Resources/Art/Textures/roof_sky.png"] = "the sky over the hall's glass roof (the same script)",
            ["Resources/Art/Textures/floor_way.png"] = "the ways painted on the hall's floor (the same script)",
        };

        /// <summary>The folders in which every picture and every model is this game's own, and what makes them.</summary>
        static readonly Dictionary<string, string> OursWhole = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Resources/Art/map/"] = "the halls and lands that only this game has (tools/map)",
        };

        /// <summary>The portrait of a look that only this game has: it is imported as the other outfits' portraits are.</summary>
        static bool OwnPortrait(string rel) => rel.StartsWith("bundle_", StringComparison.Ordinal) && Ours.ContainsKey("Resources/Art/UI/" + rel);

        /// <summary>What ui_art.json says of a picture of Resources/Art/UI; of our own portraits what it says of the first of the others.</summary>
        static Dictionary<string, object> InGodot(Dictionary<string, object> files, string rel) =>
            Obj(files[GODOT_FOLDER + (OwnPortrait(rel) ? "bundle_default.png" : rel)]);

        /// <summary>Where the game's pictures come from: a folder here -> Godot's.</summary>
        static readonly string[,] Folders =
        {
            { "Resources/Art/UI/", "assets/ui/" }, { "Resources/Art/Hud/", "assets/ui/icons/" }, { "Resources/Boot/", "assets/ui/" },
            { "Resources/Art/Textures/", "assets/textures/" }, { "Resources/Art/Aura/", "assets/textures/" },
            { "Resources/Art/character/", "assets/character/" }, { "Resources/Art/props/", "assets/props/" },
            { "Resources/Art/weapons/", "assets/props/" }, { "Icons/", "assets/icon/" },
        };

        static readonly string[] Pictures = { ".png", ".jpg", ".jpeg", ".webp", ".svg", ".tga", ".exr", ".hdr", ".glb" };

        const string PIN = "fb63d34";        // make_ui.gd's ART_PIN

        static Dictionary<string, object> Files() => Obj(Load("ui_art.json", PIN)["files"]);

        /// <summary>Every file of the folder (its path under it, '/'-separated), but the .meta files; ordinal order.</summary>
        static List<string> Copies()
        {
            var list = new List<string>();
            foreach (var file in Directory.GetFiles(FOLDER, "*", SearchOption.AllDirectories))
            {
                string rel = file.Replace('\\', '/').Substring(FOLDER.Length);
                if (rel.EndsWith(".meta", StringComparison.Ordinal)) continue;
                list.Add(rel);
            }
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        static string Sha256(string path) => Sha256(File.ReadAllBytes(path), 0);

        /// <summary>Of the bytes from `at` on (`count` of them; all without a count).</summary>
        static string Sha256(byte[] bytes, int at, int count = -1)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(bytes, at, count < 0 ? bytes.Length - at : count);
                var b = new StringBuilder(hash.Length * 2);
                foreach (var x in hash) b.Append(x.ToString("x2", CultureInfo.InvariantCulture));
                return b.ToString();
            }
        }

        [Test]
        public void TheImagesTheScreensDrawAreCopied()
        {
            var files = Files();
            var copies = new HashSet<string>(Copies(), StringComparer.Ordinal);
            // loading.gd: the key art behind everything, the logo over it; intro_sting.gd: the studio mark's emblem
            Assert.That(copies, Does.Contain("keyart_clean.jpg"));
            Assert.That(copies, Does.Contain("logo.png"));
            Assert.That(copies, Does.Contain("emblem.png"));
            // ui.gd icon() and glyph_button(): any icon by name, from here or, when the HUD draws it, from Art/Hud
            int icons = 0, huds = 0, undrawn = 0;
            foreach (var path in files.Keys)
            {
                if (!path.StartsWith(ICONS, StringComparison.Ordinal)) continue;
                icons++;
                string rel = path.Substring(GODOT_FOLDER.Length), name = Path.GetFileNameWithoutExtension(path);
                if (Undrawn.TryGetValue(name, out string why))
                {
                    undrawn++;
                    Assert.That(copies.Contains(rel) || File.Exists(HUD_FOLDER + name + ".png"), Is.False, name + ": " + why);
                    continue;
                }
                if (!copies.Contains(rel)) huds++;
                // hud_draw.gd tex() and ui.gd icon_texture(): every icon, the guns' too, and Godot's file wherever it lies
                Texture2D drawn = HudDraw.Tex(name);
                Assert.That(drawn, Is.Not.Null, "HudDraw.Tex(" + name + ")");
                Assert.That(UiKit.IconTexture(name), Is.SameAs(drawn), "the icon " + path);
                Assert.That(AssetDatabase.GetAssetPath(drawn), Is.EqualTo((copies.Contains(rel) ? FOLDER + "icons/" : HUD_FOLDER) + name + ".png"), "the icon " + path);
                string at = AssetDatabase.GetAssetPath(drawn);
                if (!Differ.ContainsKey(at.Substring("Assets/WolfArena/".Length)))
                    Assert.That(Sha256(at), Is.EqualTo((string)Obj(files[path])["sha256"]), name + " as the HUD draws it");
            }
            Assert.That(icons, Is.EqualTo(60), "assets/ui/icons at the pin");
            Assert.That(undrawn, Is.EqualTo(Undrawn.Count));
            // login.gd avatar_texture and banner_texture: every drawn profile picture, every name card and the
            // outfits' portraits (bundle_<id>.png, cropped)
            int art = 0;
            foreach (var path in files.Keys)
            {
                string rel = path.Substring(GODOT_FOLDER.Length);
                bool picture = rel.StartsWith("avatars/", StringComparison.Ordinal) || rel.StartsWith("banners/", StringComparison.Ordinal)
                    || (rel.StartsWith("bundle_", StringComparison.Ordinal) && rel.IndexOf('/') < 0);
                if (!picture) continue;
                art++;
                Assert.That(copies, Does.Contain(rel), "the profile step's " + path);
            }
            // (the nine outfits' portraits are main's of 63d87e2, WARDROBE's: the wardrobe lane's entries in ui_art.json)
            Assert.That(art, Is.EqualTo(8 + 12 + 9), "assets/ui/avatars, banners and the bundles' portraits at the pin");
            // settings_panel.gd's pictures are photographs of Godot's own hall and buttons: our pages draw the player's own screen
            Assert.That(copies, Has.None.StartsWith("settings/"), "no photograph on the settings pages");
            // lobby.gd: MODE_ART's LONE WOLF picture (the mode card, SELECT MODE) and the stage's SKYLINE card
            var lobby = new[] { "mode_lonewolf.jpg", "lobby_skyline.png" };
            foreach (var pic in lobby)
                Assert.That(copies, Does.Contain(pic), "the lobby's picture " + pic);
            // and the looks that only this game has: a portrait each
            int own = 0;
            foreach (string id in CharacterBundles.Ids)
            {
                string portrait = "bundle_" + id + ".png";
                Assert.That(copies, Does.Contain(portrait), id + ": its portrait");
                if (files.ContainsKey(GODOT_FOLDER + portrait)) continue;
                own++;
                Assert.That(OwnPortrait(portrait), Is.True, id + ": named in Ours");
            }
            Assert.That(own, Is.EqualTo(CharacterBundles.Ids.Length - 9), "the looks after the Godot game's nine");
            Assert.That(copies.Count, Is.EqualTo(3 + (60 - huds - undrawn) + 29 + lobby.Length + own),
                "only what the kit, LOADING, the studio mark, the login and the lobby draw (the other lanes copy theirs)");
        }

        /// <summary>One file for an icon that the screens and the HUD show: the HUD's, which both load. A second one here was never
        /// loaded and only made the app bigger.</summary>
        [Test]
        public void NoIconLiesInBothFolders()
        {
            var twice = new List<string>();
            foreach (string rel in Copies())
                if (rel.StartsWith("icons/", StringComparison.Ordinal) && File.Exists(HUD_FOLDER + rel.Substring("icons/".Length)))
                    twice.Add(rel);
            Assert.That(twice, Is.Empty, "copies of icons that " + HUD_FOLDER + " has: take them out here");
        }

        [Test]
        public void HowToPlayShowsTheGamesOwnIcons()
        {
            var files = Files();
            var groups = new List<HowToPlay.Group>(HowToPlay.GROUPS) { HowToPlay.MODES };
            int guns = 0;
            foreach (HowToPlay.Group group in groups)
                foreach (HowToPlay.Item item in group.Items)
                {
                    Texture2D icon = UiKit.IconTexture(item.Icon);
                    Assert.That(icon, Is.Not.Null, item.Title + ": " + item.Icon);
                    string path = AssetDatabase.GetAssetPath(icon);
                    if (!Differ.ContainsKey(path.Substring("Assets/WolfArena/".Length)))
                        Assert.That(Sha256(path), Is.EqualTo((string)Obj(files[ICONS + item.Icon + ".png"])["sha256"]),
                            item.Title + ": " + item.Icon + " is Godot's present picture");
                    if (item.Icon.StartsWith("weapon_", StringComparison.Ordinal)) guns++;
                }
            Assert.That(guns, Is.EqualTo(1), "THE KIT's sidearm");
        }

        [Test]
        public void EveryPictureThatBothGamesHaveIsGodotsFile()
        {
            const string ROOT = "Assets/WolfArena/";
            var golden = Load("pictures.json", PIN);
            var godot = Obj(golden["files"]);
            var parts = Obj(golden["binary_parts"]);
            var large = new HashSet<string>(StringComparer.Ordinal);
            var wrong = new List<string>();
            var differ = new HashSet<string>(StringComparer.Ordinal);
            var ours = new HashSet<string>(StringComparer.Ordinal);
            var wholes = new HashSet<string>(StringComparer.Ordinal);
            int same = 0;
            foreach (string file in Directory.GetFiles(ROOT, "*", SearchOption.AllDirectories))
            {
                string rel = file.Replace('\\', '/').Substring(ROOT.Length);
                if (Array.IndexOf(Pictures, Path.GetExtension(rel).ToLowerInvariant()) < 0) continue;
                if (Ours.ContainsKey(rel))
                {
                    ours.Add(rel);
                    continue;
                }
                string whole = null;
                foreach (string folder in OursWhole.Keys)
                    if (rel.StartsWith(folder, StringComparison.Ordinal))
                        whole = folder;
                if (whole != null)
                {
                    wholes.Add(whole);
                    continue;
                }
                string his = null;
                for (int i = 0; i < Folders.GetLength(0) && his == null; i++)
                    if (rel.StartsWith(Folders[i, 0], StringComparison.Ordinal))
                        his = Folders[i, 1] + rel.Substring(Folders[i, 0].Length);
                if (rel.StartsWith(LOOK_FOLDER, StringComparison.Ordinal) && Large.ContainsKey(rel.Substring(LOOK_FOLDER.Length)))
                    large.Add(rel.Substring(LOOK_FOLDER.Length));
                else if (his == null || !godot.ContainsKey(his))
                    wrong.Add(rel + ": the Godot game has no such picture (any more)");
                else if (Sha256(file) == (string)godot[his])
                    same++;
                else if (Differ.ContainsKey(rel))
                    differ.Add(rel);
                else
                    wrong.Add(rel + ": not the file of " + his);
            }
            Assert.That(large, Is.EquivalentTo(Large.Keys), "the game's own pictures that fill a page");
            Assert.That(wrong, Is.Empty, "pictures that are older than the game's, or its no more");
            Assert.That(differ, Is.EquivalentTo(Differ.Keys), "the ones that differ on purpose");
            Assert.That(ours, Is.EquivalentTo(Ours.Keys), "the game's own pictures");
            Assert.That(wholes, Is.EquivalentTo(OursWhole.Keys), "the folders of the game's own pictures");
            // the four bodies: another line in the header, the meshes and the pictures are Godot's to the byte (but for the one
            // point and the one triangle that close a hood's hole)
            foreach (string rel in Differ.Keys)
            {
                if (!rel.Contains("/meshy/")) continue;
                byte[] glb = File.ReadAllBytes(ROOT + rel);
                int bin = 20 + BitConverter.ToInt32(glb, 12);
                byte[] part = new ArraySegment<byte>(glb, bin + 8, BitConverter.ToInt32(glb, bin)).ToArray();
                if (rel.EndsWith("/orange.glb", StringComparison.Ordinal))
                    part = BeforeTheMend(part);
                Assert.That(Sha256(part, 0), Is.EqualTo((string)parts["assets/character/" + rel.Substring("Resources/Art/character/".Length)]), rel + ": its binary part");
            }
            TestContext.WriteLine(same + " pictures and models are Godot's files, " + differ.Count + " differ on purpose, the Godot game has " + godot.Count);
        }

        /// <summary>BLAZE RUNNER's body before the hole in his hood was closed (tools/character/meshy_mend.py): each of its five tables
        /// of points and its triangles without the last one, which that added; all the rest as it is.</summary>
        static byte[] BeforeTheMend(byte[] part)
        {
            const int POINTS = 14918, TRIANGLES = 17694;
            var was = new List<byte>();
            int at = 0;
            foreach (int row in new[] { 12, 12, 8, 4, 16 })                 // bytes of a point: place, normal, place on the map, bones, weights
            {
                was.AddRange(new ArraySegment<byte>(part, at, POINTS * row));
                at += (POINTS + 1) * row;
            }
            was.AddRange(new ArraySegment<byte>(part, at, TRIANGLES * 6));
            at += ((TRIANGLES + 1) * 6 + 3) / 4 * 4;
            was.AddRange(new ArraySegment<byte>(part, at, part.Length - at));
            return was.ToArray();
        }

        [Test]
        public void EveryCopyIsThePinsFileAndLoadsUnderItsGodotName()
        {
            var files = Files();
            var copies = Copies();
            Assert.That(copies, Is.Not.Empty);
            foreach (var rel in copies)
            {
                string godot = GODOT_FOLDER + rel;
                Assert.That(files.ContainsKey(godot), Is.EqualTo(!OwnPortrait(rel)), rel + " is a file of the game's assets/ui at the pin, or our own portrait");
                var g = InGodot(files, rel);
                if (!Differ.ContainsKey("Resources/Art/UI/" + rel) && !OwnPortrait(rel))
                    Assert.That(Sha256(FOLDER + rel), Is.EqualTo((string)g["sha256"]), rel + ": the pin's bytes");
                Assert.That((string)g["importer"], Is.EqualTo("texture"), rel);
                Assert.That((string)g["type"], Is.EqualTo("CompressedTexture2D"), rel);
                var size = List(g["size"]);
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(FOLDER + rel);
                Assert.That(tex, Is.Not.Null, rel + " is imported as a texture");
                if (rel == "logo.png" && tex.height != I(size[1]))   // a painted one of ours has a form of its own: LoadingTests.ThePicturesAreTheGamesCopies
                    Assert.That(tex.width <= 1024 && tex.height <= 512, Is.True, rel + ": a painted logo's size (" + tex.width + " x " + tex.height + ")");
                else
                    Assert.That((tex.width, tex.height), Is.EqualTo((I(size[0]), I(size[1]))), rel + ": its size");
                // UiKit.Texture's name for it ("icons/v_star.png" -> "Art/UI/icons/v_star") finds this file
                var loaded = Resources.Load<Texture2D>(UiKit.ResourcePathOf(rel));
                Assert.That(loaded, Is.Not.Null, rel + ": Resources.Load(" + UiKit.ResourcePathOf(rel) + ")");
                Assert.That(AssetDatabase.GetAssetPath(loaded), Is.EqualTo(FOLDER + rel), rel + ": the same file");
            }
        }

        [Test]
        public void EveryCopyIsImportedAsGodotImportsIt()
        {
            var files = Files();
            foreach (var rel in Copies())
            {
                var g = InGodot(files, rel);
                var import = Obj(g["import"]);
                var size = List(g["size"]);
                bool mips = (bool)import["mipmaps/generate"];
                bool lossy = I(import["compress/mode"]) == 1, packed = lossy || IsPackedHere(rel);
                Assert.That(I(import["compress/mode"]), Is.EqualTo(0).Or.EqualTo(1), rel + ": lossless or lossy, the two modes the rule knows");
                Assert.That((bool)import["process/fix_alpha_border"], Is.True, rel + ": Godot bleeds colour into the clear texels");
                Assert.That(I(import["process/size_limit"]), Is.EqualTo(0), rel + ": Godot keeps its size");
                Assert.That((bool)import["process/premult_alpha"], Is.False, rel);

                var ti = AssetImporter.GetAtPath(FOLDER + rel) as TextureImporter;
                Assert.That(ti, Is.Not.Null, rel + " has a texture importer");
                Assert.That(ti.textureType, Is.EqualTo(TextureImporterType.Default), rel);
                Assert.That(ti.textureShape, Is.EqualTo(TextureImporterShape.Texture2D), rel);
                Assert.That(ti.sRGBTexture, Is.True, rel + ": sRGB colour");
                Assert.That(ti.alphaIsTransparency, Is.True, rel + ": fix_alpha_border");
                Assert.That(ti.mipmapEnabled, Is.EqualTo(mips), rel + ": mipmaps/generate");
                Assert.That(ti.ignoreMipmapLimit, Is.True, rel + ": the LOW level's half-size textures leave the UI alone");
                Assert.That(ti.textureCompression, Is.EqualTo(lossy ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Uncompressed),
                    rel + ": compress/mode");
                Assert.That(ti.npotScale, Is.EqualTo(TextureImporterNPOTScale.None), rel + ": its own size");
                Assert.That(ti.maxTextureSize, Is.GreaterThanOrEqualTo(Math.Max(I(size[0]), I(size[1]))), rel + ": never made smaller");
                Assert.That(ti.isReadable, Is.False, rel + ": no CPU copy");
                Assert.That(ti.wrapMode, Is.EqualTo(TextureWrapMode.Clamp), rel + ": a Control never repeats it");
                Assert.That(ti.filterMode, Is.EqualTo(mips ? FilterMode.Trilinear : FilterMode.Bilinear), rel + ": filtered (between mip levels too)");
                Assert.That(ti.anisoLevel, Is.LessThanOrEqualTo(1), rel + ": no anisotropy");
                // on the phone: a lossy image ASTC 4x4 whatever the project's default (ETC2 there), a lossless one its pixels
                var android = ti.GetPlatformTextureSettings("Android");
                Assert.That(android.overridden, Is.EqualTo(packed), rel + ": Android's own setting for a packed image only");
                var phone = android.overridden ? android.format : ti.GetAutomaticFormat("Android");
                if (packed)
                {
                    Assert.That(phone, Is.EqualTo(TextureImporterFormat.ASTC_4x4), rel + ": lossy -> the phone's high-quality compression");
                    Assert.That(android.maxTextureSize, Is.GreaterThanOrEqualTo(Math.Max(I(size[0]), I(size[1]))), rel + ": never made smaller on the phone");
                }
                else
                {
                    Assert.That(phone, Is.EqualTo(TextureImporterFormat.RGBA32).Or.EqualTo(TextureImporterFormat.RGB24), rel + ": lossless -> its own pixels");
                }

                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(FOLDER + rel);
                Assert.That(tex.mipmapCount > 1, Is.EqualTo(mips), rel + ": " + tex.mipmapCount.ToString(CultureInfo.InvariantCulture) + " mip levels");
                Assert.That(tex.wrapModeU, Is.EqualTo(TextureWrapMode.Clamp), rel);
                Assert.That(tex.wrapModeV, Is.EqualTo(TextureWrapMode.Clamp), rel);
                Assert.That(tex.filterMode, Is.EqualTo(mips ? FilterMode.Trilinear : FilterMode.Bilinear), rel);
                Assert.That(tex.isReadable, Is.False, rel);
            }
        }

        /// <summary>The game's own pictures fill a page (and the one of the second hall, which lies with its hall): imported as the key art
        /// is, packed on the phone, no mipmaps, never made smaller.</summary>
        [Test]
        public void TheGamesOwnPicturesAreImportedAsTheKeyArt()
        {
            foreach (string file in Large.Keys.Select(f => LOOK_FOLDER + f).Append("Resources/Art/map/coach_shed/practice.jpg"))
            {
                string path = "Assets/WolfArena/" + file;
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                Assert.That(ti, Is.Not.Null, file);
                Assert.That((ti.sRGBTexture, ti.mipmapEnabled, ti.isReadable, ti.ignoreMipmapLimit), Is.EqualTo((true, false, false, true)), file);
                Assert.That((ti.npotScale, ti.wrapMode), Is.EqualTo((TextureImporterNPOTScale.None, TextureWrapMode.Clamp)), file);
                Assert.That(ti.textureCompression, Is.EqualTo(TextureImporterCompression.CompressedHQ), file);
                var android = ti.GetPlatformTextureSettings("Android");
                Assert.That((android.overridden, android.format), Is.EqualTo((true, TextureImporterFormat.ASTC_4x4)), file + ": packed on the phone");
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                Assert.That(Math.Max(tex.width, tex.height), Is.InRange(1024, 2048), file + ": as sharp as a page needs");
                Assert.That(new FileInfo(path).Length, Is.LessThan(600000), file + ": a small file in the app");
            }
        }

        /// <summary>Not as Godot, which keeps their pixels: pictures so big that the phone gets them packed all the same
        /// (Tools/ported_from/gap_small_looks.txt); and every outfit's portrait (bundle_*.png).</summary>
        static readonly string[] PackedHere = { "lobby_skyline.png", "logo.png" };
        const int PORTRAITS = 13;

        static bool IsPackedHere(string rel) => Array.IndexOf(PackedHere, rel) >= 0 || rel.StartsWith("bundle_", StringComparison.Ordinal);

        /// <summary>
        /// The pictures that the phone gets packed really are, by what the import made of them: with its settings alone Unity
        /// leaves a picture with mipmaps as it is, and says nothing, when a side is no power of two (UiImport packs those itself).
        /// The twelve name cards, the LONE WOLF picture and the lobby's skyline were 12.5 MB; they are 3.1. The logo and the
        /// portraits were 9.1; they are 2.3.
        /// </summary>
        [Test]
        public void ThePackedPicturesArePackedOnThePhone()
        {
            var files = Files();
            double all = 0.0, pixels = 0.0;
            int count = 0;
            foreach (var rel in Copies())
            {
                if (I(Obj(InGodot(files, rel)["import"])["compress/mode"]) != 1 && !IsPackedHere(rel)) continue;
                count++;
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(FOLDER + rel);
                double bytes = 0.0;
                int w = tex.width, h = tex.height;
                for (int i = 0; i < tex.mipmapCount; i++, w = Math.Max(1, w / 2), h = Math.Max(1, h / 2))
                {
                    bytes += (w + 3) / 4 * ((h + 3) / 4) * 16.0;
                    pixels += w * h * 4.0;
                }
                all += bytes;
                if (tex.mipmapCount > 1)
                    Assert.That((w, h), Is.EqualTo((1, 1)), rel + ": every mipmap");
                Assert.That((tex.isDataSRGB, tex.ignoreMipmapLimit), Is.EqualTo((true, true)), rel + ": colours as in the file, never a smaller mipmap of it");
                if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android) continue;    // (uwrun's is: the files as the app gets them)
                Assert.That(tex.format, Is.EqualTo(TextureFormat.ASTC_4x4), rel + ": packed");
                Assert.That(Profiler.GetRuntimeMemorySizeLong(tex), Is.EqualTo(bytes).Within(4096.0), rel + ": its size by Unity's own count");
            }
            TestContext.WriteLine(count + " packed pictures: " + (all / 1048576.0).ToString("F2", CultureInfo.InvariantCulture) + " MB, their pixels "
                + (pixels / 1048576.0).ToString("F2", CultureInfo.InvariantCulture) + " MB");
            Assert.That(count, Is.GreaterThanOrEqualTo(8 + 12 + 1 + PackedHere.Length + PORTRAITS), "the profile pictures, the name cards, LONE WOLF, the skyline, the logo and the portraits");
        }

        /// <summary>
        /// And they look the same: packed as the phone gets them, each is at least 44 dB from its file, over black and over white
        /// (38 is what an eye may begin to see; the phone's other pictures, ETC2, are at 34 to 45).
        /// </summary>
        [Test]
        public void ThePackedPicturesLookTheSame()
        {
            var worst = double.MaxValue;
            foreach (string rel in new[] { "banners/banner_7.png", "banners/banner_12.png", "mode_lonewolf.jpg", "lobby_skyline.png" })
            {
                double db = PackedDb(FOLDER + rel, TextureFormat.ASTC_4x4);
                TestContext.WriteLine(rel + ": " + db.ToString("F1", CultureInfo.InvariantCulture) + " dB");
                worst = Math.Min(worst, db);
            }
            Assert.That(worst, Is.GreaterThan(44.0));
        }

        /// <summary>The logo too, which fills half the login page. A portrait is a busy picture of cloth and skin, shown at its own size or
        /// smaller: it stays 42 dB from its file and more, still above what an eye may begin to see (38).</summary>
        [Test]
        public void TheLogoAndThePortraitsLookTheSame()
        {
            string[] portraits = Directory.GetFiles(FOLDER, "bundle_*.png");
            Assert.That(portraits.Length, Is.GreaterThanOrEqualTo(PORTRAITS));
            double worst = double.MaxValue;
            foreach (string file in portraits)
            {
                double db = PackedDb(file.Replace('\\', '/'), TextureFormat.ASTC_4x4);
                TestContext.WriteLine(Path.GetFileName(file) + ": " + db.ToString("F1", CultureInfo.InvariantCulture) + " dB");
                worst = Math.Min(worst, db);
            }
            Assert.That(worst, Is.GreaterThan(42.0));
            Assert.That(PackedDb(FOLDER + "logo.png", TextureFormat.ASTC_4x4), Is.GreaterThan(44.0), "the logo");
        }

        /// <summary>The guns' pictures of the HUD and the badge of an elimination lie packed on the phone too (HudPacked): 6.8 MB of plain
        /// pixels, 1.7 now, and each stays as close to its file as the others above.</summary>
        [Test]
        public void TheGunsPicturesArePackedAndLookTheSame()
        {
            var files = new List<string>(Directory.GetFiles(HUD_FOLDER, "weapon_*.png")) { HUD_FOLDER + "badge_elim.png" };
            Assert.That(files.Count, Is.GreaterThanOrEqualTo(14));
            foreach (string file in files)
            {
                string path = file.Replace('\\', '/');
                var android = ((TextureImporter)AssetImporter.GetAtPath(path)).GetPlatformTextureSettings("Android");
                Assert.That((android.overridden, android.format), Is.EqualTo((true, TextureImporterFormat.ASTC_4x4)), path);
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                Assert.That((tex.mipmapCount > 1, tex.filterMode, tex.ignoreMipmapLimit), Is.EqualTo((true, FilterMode.Trilinear, true)), path);
                if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android)
                    Assert.That(tex.format, Is.EqualTo(TextureFormat.ASTC_4x4), path + ": packed");
                Assert.That(PackedDb(path, TextureFormat.ASTC_4x4), Is.GreaterThan(44.0), path + ": looks the same");
            }
        }

        /// <summary>How close a picture stays to its file, packed as the import packs it: the signal to noise ratio (dB) of what
        /// is seen of it over black or over white, the worse of the two.</summary>
        static double PackedDb(string path, TextureFormat format)
        {
            var file = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            var packed = default(Texture2D);
            try
            {
                Assert.That(ImageConversion.LoadImage(file, File.ReadAllBytes(path)), Is.True, path);
                Color32[] want = file.GetPixels32();
                packed = new Texture2D(file.width, file.height, TextureFormat.RGBA32, true);
                packed.SetPixels32(want);
                packed.Apply(true);
                EditorUtility.CompressTexture(packed, format, TextureCompressionQuality.Normal);
                Assert.That(packed.format, Is.EqualTo(format), path);
                Color32[] has = packed.GetPixels32();
                double black = 0.0, white = 0.0;
                for (int i = 0; i < want.Length; i++)
                    for (int c = 0; c < 3; c++)
                    {
                        double a = Seen(want[i], c, 0.0) - Seen(has[i], c, 0.0), b = Seen(want[i], c, 255.0) - Seen(has[i], c, 255.0);
                        black += a * a;
                        white += b * b;
                    }
                return 10.0 * Math.Log10(255.0 * 255.0 * 3.0 * want.Length / Math.Max(black, white));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(file);
                if (packed != null) UnityEngine.Object.DestroyImmediate(packed);
            }
        }

        static double Seen(Color32 p, int channel, double behind) =>
            ((channel == 0 ? p.r : channel == 1 ? p.g : p.b) * p.a + behind * (255 - p.a)) / 255.0;
    }
}
