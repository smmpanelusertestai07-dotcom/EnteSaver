// Wardrobe lane: WARDROBE (scripts/lobby_wardrobe.gd on main, 63d87e2) as a player uses it on the lobby. WARDROBE
// opens it as a layer of the lobby's own (LobbyHooks.OpenWardrobe; lobby.ui, under the popups) with the camera on its
// way to the wardrobe's view and the lobby's own controls hidden; a card puts its outfit on the hero and its name on the
// tag; EQUIP saves the shown item and turns into a grey EQUIPPED; the poses play on the hero; leaving (the X, BACK,
// Android back, close_layers) puts back what was not equipped and the camera on the main view; a popup the lobby opens
// comes over it, and Android back closes that popup first. The drag that turns the hero (lobby.gd _input and
// _in_drag_zone: HeroDrag) is fed with a pointer's positions. The items' drawing is checked call for call on a
// recording canvas. The hero and the camera are a recording stage here (the App's LobbyWardrobeStage is
// WardrobeSceneTests', PlayMode).
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game.World;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public partial class WardrobeTests
    {
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);

        UiFonts fonts;
        FakeAudio audio;
        FakeLog log;
        FakeClock clock;
        FakeFiles files;
        FakeSceneFlow flow;
        GameState game;
        RecordingStage stage;

        /// <summary>The lobby's stage as WARDROBE uses it (IWardrobeStage): what it was asked, in order. Worn null: no
        /// hero on the stage.</summary>
        sealed class RecordingStage : IWardrobeStage
        {
            public readonly List<string> Calls = new List<string>();
            /// <summary>What he did by himself (Stand, LookAtHimself: WardrobeTests.Show.cs).</summary>
            public readonly List<string> Acts = new List<string>();
            public double Stepped;
            /// <summary>How often EQUIP told him that it took what he shows.</summary>
            public int Confirmed;
            public void Confirm() => Confirmed++;
            /// <summary>Nothing is written down of it (for a frame that allocates nothing).</summary>
            public bool Quiet;

            void Did(string what, double blend)
            {
                if (!Quiet)
                    Acts.Add(what + "@" + blend.ToString(CultureInfo.InvariantCulture));
            }
            public string Worn { get; set; } = "default";

            public void ShowInMatch(bool on) => Calls.Add(on ? "inmatch:on" : "inmatch:off");
            public void MoveCloser(bool closer) => Calls.Add(closer ? "camera:closer" : "camera:whole");
            public void MoveToShoes() => Calls.Add("camera:shoes");
            public void Stand(double blend) => Did("stand", blend);
            public void Act(string clip, double blend) => Did(clip, blend);
            public void LookAtHimself(double blend) => Did("look", blend);
            public void Step(double delta) => Stepped += delta;

            public void Wear(string bundleId)
            {
                Calls.Add("wear:" + bundleId);
                if (Worn != null)
                    Worn = bundleId;
            }

            public void SetPoseChoice(string clip) => Calls.Add("pose:" + clip);
            public void PlayLobby(bool cheer) => Calls.Add("lobby:" + (cheer ? "cheer" : "quiet"));
            public void PlayVictory(string clip) => Calls.Add("victory:" + clip);

            /// <summary>The emotes he was asked for (Emotes.None: to end one; WardrobeTests.Emotes.cs).</summary>
            public readonly List<int> Emotes = new List<int>();

            public bool PlayEmote(int emote)
            {
                Emotes.Add(emote);
                return true;
            }

            public bool PlayClip(string clip, double blend)
            {
                Calls.Add("clip:" + clip + "@" + blend.ToString(CultureInfo.InvariantCulture));
                return true;
            }

            public void MoveCamera(bool wardrobe) => Calls.Add("camera:" + (wardrobe ? "wardrobe" : "main"));
        }

        [SetUp]
        public void RegisterTheServices()
        {
            // (LobbyTests' services: a new install's settings and a player who has a name)
            Services.Reset();
            LobbyHooks.ResetForTests();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            CarryOver.ResetForTests();
            fonts = new UiFonts();
            audio = new FakeAudio();
            log = new FakeLog();
            clock = new FakeClock { Ms = 1000 };
            files = new FakeFiles();
            flow = new FakeSceneFlow();
            game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS) game.Settings[pair.Key] = pair.Value;
            foreach (var pair in GameState.FIXED_SETTINGS) game.Settings[pair.Key] = pair.Value;
            var profile = GameState.DefaultProfile();
            profile["name"] = "NEO WOLF 7";
            profile["name_set"] = true;
            game.Profile = profile;
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(audio);
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<ISceneFlow>(flow);
            Services.Register<AutoGraphics>(new AutoGraphics(game, null, () => 1) { Autotest = "unit" });
            GameMarks.ResetForTests();
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            Loading.TopicForTest = "rounds";
            // the hook as App/WardrobeHooks.cs sets it, on a recording stage (the scene's is the App's)
            stage = new RecordingStage();
            LobbyHooks.OpenWardrobe = lobby =>
            {
                var w = Wardrobe.Of(lobby);
                w.Stage = stage;
                w.Open();
            };
        }

        [TearDown]
        public void DropTheServices()
        {
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            Loading.TopicForTest = "";
            LobbyHooks.ResetForTests();
            GameMarks.ResetForTests();
            CarryOver.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        static Lobby Make()
        {
            var view = new Lobby();
            view.Ready(VIEW);
            return view;
        }

        /// <summary>The lobby, and WARDROBE opened from its bottom bar.</summary>
        static (Lobby view, Wardrobe w) Open()
        {
            var view = Make();
            view.BottomBar.Q<UiButton>("BundlesButton").EmitPressed();
            var w = Wardrobe.Find(view);
            Assert.That(w, Is.Not.Null, "lobby.wardrobe_ui");
            Assert.That(w.IsOpen, Is.True);
            return (view, w);
        }

        static UiButton Item(Wardrobe w, string name)
        {
            foreach (var b in w.Items)
                if (string.Equals(b.name, name, StringComparison.Ordinal))
                    return b;
            Assert.Fail("no item " + name);
            return null;
        }

        static List<string> Names(Wardrobe w)
        {
            var names = new List<string>();
            foreach (var b in w.Items)
                names.Add(b.name);
            return names;
        }

        static string Caption(UiButton b) => ((Label)UiKit.Child(b, "Caption")).text;

        static void AssertShown(Wardrobe w, string title, string line, bool equipped, string why)
        {
            Assert.That(w.InfoName.text, Is.EqualTo(title), why + ": the info strip's name");
            Assert.That(w.InfoDesc.text, Is.EqualTo(line), why + ": its line");
            Assert.That(Said(w, title), Is.EqualTo(1 + (w.Kind == "outfit" ? 1 : 0)), why + ": its name in the strip and on its card, nowhere else");
            Assert.That(Said(w, "EQUIPPED"), Is.EqualTo(equipped ? 1 : 0), why + ": EQUIPPED once, on the button");
            var equip = w.EquipButton;
            Assert.That(Caption(equip), Is.EqualTo(equipped ? "EQUIPPED" : "EQUIP"), why + ": EQUIP");
            Assert.That(equip.Disabled, Is.EqualTo(equipped), why + ": a grey EQUIPPED does nothing");
            Assert.That(equip.HeroStyle, Is.EqualTo(equipped ? "worn" : "primary"), why);
            Assert.That(UiLayout.IsVisible(equip.Q("WornTick")), Is.EqualTo(equipped), why + ": the tick before EQUIPPED");
            Assert.That(((Label)UiKit.Child(equip, "Caption")).style.color.value, Is.EqualTo(equipped ? UiKit.TEXT_DIM : UiKit.INK), why);
        }

        // how many labels of the page say `words`
        static int Said(Wardrobe w, string words)
        {
            int n = 0;
            w.Layer.Query<Label>().ForEach(l => n += string.Equals(l.text, words, StringComparison.Ordinal) ? 1 : 0);
            return n;
        }

        bool Saved(string key, string value)
        {
            var text = files.ReadText(GameState.PROFILE_PATH);
            return text != null && GodotJson.ParseString(text) is GDict d && Equals(d.Get(key), value);
        }

        // ------------------------------------------------------------------ open

        [Test]
        public void WardrobeOpensAsALayerOfTheLobbysOwnWithWhatIsEquippedShown()
        {
            var (view, w) = Open();
            Assert.That(Wardrobe.Of(view), Is.SameAs(w), "one per lobby");
            var layer = w.Layer;
            Assert.That(layer.name, Is.EqualTo("Wardrobe"));
            Assert.That(layer.parent, Is.SameAs(view), "a layer of the lobby's own (lobby.ui), not a popup");
            Assert.That(view.Dialogs.Modal, Is.Null, "no popup");
            Assert.That(Wardrobe.IsOpenOn(view), Is.True, "lobby.wardrobe != null");
            Assert.That(view.Bare(), Is.False, "lobby_bare: lobby.wardrobe == null");
            Assert.That(view.ModalOpen(), Is.False, "_modal_open does not count the wardrobe (its own drag zone)");
            Assert.That(UiLayout.IsVisible(view.MainUi), Is.False, "the lobby's own controls hidden");
            Assert.That(stage.Calls, Is.EqualTo(new[] { "camera:wardrobe" }), "the camera on its way to the wardrobe's view, the hero as he was");
            Assert.That(layer.Q<Label>("PageTitle").text, Is.EqualTo("WARDROBE"));
            Assert.That(layer.Q<UiButton>("WardrobeClose"), Is.Not.Null, "the page frame's X");
            bool note = false;
            layer.Query<Label>().ForEach(l => note |= string.Equals(l.text, "EVERYTHING IS FREE AND UNLOCKED", StringComparison.Ordinal));
            Assert.That(note, Is.True, "the note top left");
            Assert.That(layer.Q<UiButton>("BackButton"), Is.Null, "one main button: the X and Android's back leave");
            Assert.That(layer.Q<UiButton>("EquipButton"), Is.SameAs(w.EquipButton));
            Assert.That(layer.Q("WardrobeTag"), Is.Null, "nothing lies over his shoes");
            // the categories down the left, OUTFIT open
            var tabs = layer.Q("WardTabs");
            Assert.That(tabs.childCount, Is.EqualTo(4), "what he wears, and his emotes (this game's own list: WardrobeEmotes.cs)");
            Assert.That(((UiButton)tabs[3]).name, Is.EqualTo("WardTab_emotes"));
            Assert.That(((UiButton)tabs[3]).text, Is.EqualTo("EMOTES"));
            for (int i = 0; i < 3; i++)
            {
                var tab = (UiButton)tabs[i];
                Assert.That(tab.name, Is.EqualTo("WardTab_" + WardrobeRules.KINDS[i].kind));
                Assert.That(tab.text, Is.EqualTo(WardrobeRules.KINDS[i].caption));
                Assert.That(UiLayout.GetMeta(tab, "on"), Is.EqualTo(i == 0), tab.name);
            }
            Assert.That(w.Kind, Is.EqualTo("outfit"));
            // every outfit, the game's own people first, the equipped one shown
            var cards = new List<string>();
            foreach (var c in WardrobeRules.CARDS)
                cards.Add("Bundle_" + c.id);
            Assert.That(cards.Count, Is.EqualTo(CharacterBundles.Ids.Length));
            Assert.That(Names(w), Is.EqualTo(cards));
            foreach (var b in w.Items)
            {
                Assert.That(b.ButtonPressed, Is.EqualTo(b.name == "Bundle_default"), b.name + ": the shown one is pressed");
                Assert.That(b.CustomMinimumSize, Is.EqualTo(WardrobeRules.CARD_SIZE));
                Assert.That(b.ToggleMode, Is.True);
                Assert.That(view.CanvasOf(b), Is.Not.Null, b.name + ": drawn (Lobby.DrawnButton)");
                Assert.That(view.CanvasOf(b).name, Is.EqualTo(b.name + "Draw"));
            }
            Assert.That(Item(w, "Bundle_phantom").Q<Label>().text, Is.EqualTo("VOID PHANTOM"), "its name on the strip");
            Assert.That(w.PreviewBundle, Is.EqualTo("default"));
            AssertShown(w, "ROOKIE", "The classic starter look.", true, "the equipped outfit");
            Assert.That(w.DragAllowed(), Is.True, "a drag right of the items turns the hero");
            w.Open();
            Assert.That(w.Layer, Is.SameAs(layer), "open once");
            Assert.That(stage.Calls.Count, Is.EqualTo(1));
        }

        // ------------------------------------------------------------------ outfits

        /// The strip under the items is the kit's card over the page's ink: its name and its line read on it.
        [Test]
        public void TheInfoStripsWordsReadOnIt()
        {
            var (_, w) = Open();
            foreach (Color under in new[] { UiKit.PAGE_TOP, UiKit.PAGE_BOTTOM, YARD_LIGHT })
            {
                Color head = PaletteTests.Over(WardrobeRules.INFO_HEAD, under), body = PaletteTests.Over(WardrobeRules.INFO_BODY, under);
                Assert.That(PaletteTests.Contrast(w.InfoName.style.color.value, head), Is.GreaterThanOrEqualTo(4.5), "the name");
                Assert.That(PaletteTests.Contrast(w.InfoDesc.style.color.value, body), Is.GreaterThanOrEqualTo(4.5), "the line");
            }
        }

        // the lightest the lobby's yard gets under WARDROBE's own veil
        static readonly Color YARD_LIGHT = new Color(0.35f, 0.36f, 0.36f);

        [Test]
        public void ACardPutsTheOutfitOnTheHeroAndEquipSavesIt()
        {
            var (view, w) = Open();
            stage.Calls.Clear();
            audio.Played.Clear();
            var blaze = Item(w, "Bundle_blaze");
            blaze.EmitPressed();
            Assert.That(stage.Calls, Is.EqualTo(new[] { "wear:blaze" }), "lobby.wear(id): on the hero at once");
            Assert.That(audio.Played, Does.Contain(("ui_select", -6.0)));
            Assert.That(w.PreviewBundle, Is.EqualTo("blaze"));
            Assert.That(blaze.ButtonPressed, Is.True);
            Assert.That(Item(w, "Bundle_default").ButtonPressed, Is.False, "one shown at a time (the button group)");
            AssertShown(w, "BLAZE RUNNER", "White hood, orange fire. Always first in.", false, "a card not equipped");
            Assert.That(game.Profile["bundle"], Is.EqualTo("default"), "nothing saved before EQUIP");
            blaze.EmitPressed();
            Assert.That(blaze.ButtonPressed, Is.True, "a shown card stays pressed");
            files.Remove(GameState.PROFILE_PATH);
            stage.Calls.Clear();
            w.EquipButton.EmitPressed();
            Assert.That(game.Profile["bundle"], Is.EqualTo("blaze"), "Game.profile.bundle");
            Assert.That(Saved("bundle", "blaze"), Is.True, "Game.save_profile()");
            AssertShown(w, "BLAZE RUNNER", "White hood, orange fire. Always first in.", true, "EQUIP");
            Assert.That(stage.Calls, Is.Empty, "it stays on");
            // (not in Godot) it is seen to be done: the tick grows to its size, and the stage is told once
            Assert.That(stage.Confirmed, Is.EqualTo(1));
            Assert.That(w.TickScale, Is.EqualTo(Wardrobe.TICK_FROM).Within(1e-4f));
            for (int i = 0; i < 6; i++)
                w.Step(0.02);
            Assert.That(w.TickScale, Is.InRange(0.9f, 1.15f));
            for (int i = 0; i < 6; i++)
                w.Step(0.02);
            Assert.That(w.TickScale, Is.EqualTo(1f));
            w.Equip();
            Assert.That(stage.Confirmed == 1 && w.TickScale == 1f, Is.True, "EQUIP of what he wears already says nothing");
            // leaving keeps it on: the lobby's own pose again, the camera back
            w.Layer.Q<UiButton>("WardrobeClose").EmitPressed();
            Assert.That(stage.Calls, Is.EqualTo(new[] { "pose:lobby_easy", "lobby:cheer", "camera:main" }));
            Assert.That(w.IsOpen, Is.False);
            Assert.That(Wardrobe.IsOpenOn(view), Is.False);
            Assert.That(view.Q("Wardrobe"), Is.Null, "the layer gone");
            Assert.That(view.Bare(), Is.True);
            Assert.That(UiLayout.IsVisible(view.MainUi), Is.True, "the lobby's controls back");
            Assert.That(w.PreviewBundle, Is.EqualTo("blaze"));
            // open again: the equipped outfit shown
            view.OpenWardrobe();
            Assert.That(w.IsOpen, Is.True);
            Assert.That(Item(w, "Bundle_blaze").ButtonPressed, Is.True);
            Assert.That(Item(w, "Bundle_default").ButtonPressed, Is.False);
            AssertShown(w, "BLAZE RUNNER", "White hood, orange fire. Always first in.", true, "open again");
        }

        [Test]
        public void LeavingWithoutEquipPutsTheSavedOutfitBack()
        {
            game.Profile["lobby_pose"] = "lobby_hip";
            var (view, w) = Open();
            Item(w, "Bundle_neon").EmitPressed();
            Assert.That(stage.Worn, Is.EqualTo("neon"));
            files.Remove(GameState.PROFILE_PATH);
            stage.Calls.Clear();
            w.Layer.Q<UiButton>("WardrobeClose").EmitPressed();
            Assert.That(stage.Calls, Is.EqualTo(new[] { "wear:default", "pose:lobby_hip", "lobby:cheer", "camera:main" }),
                "the saved outfit back, the lobby's own pose (lobby_pose_clip of the saved one), the lobby's loop, the main view");
            Assert.That(w.IsOpen, Is.False);
            Assert.That(w.PreviewBundle, Is.EqualTo("default"));
            Assert.That(game.Profile["bundle"], Is.EqualTo("default"));
            Assert.That(files.Exists(GameState.PROFILE_PATH), Is.False, "nothing saved");
            Assert.That(UiLayout.IsVisible(view.MainUi), Is.True);
            // Android's back the same
            view.OpenWardrobe();
            Item(w, "Bundle_strike").EmitPressed();
            stage.Calls.Clear();
            view.GoBack();
            Assert.That(stage.Calls, Is.EqualTo(new[] { "wear:default", "pose:lobby_hip", "lobby:cheer", "camera:main" }));
            Assert.That(view.Q("Wardrobe"), Is.Null);
        }

        /// A look only a newer game has is saved: its owner opened an older copy of the game. The card of the look shown for it is
        /// marked, and only another card's EQUIP changes the save.
        [Test]
        public void ANewerGamesLookIsWornAsTheLookShownForItAndStaysSaved()
        {
            foreach (string saved in new[] { "w_later", "m_later" })
            {
                LookInfo shown = Looks.Of(saved);
                game.Profile["bundle"] = saved;
                stage.Worn = shown.Id;                       // (the model wears what it knows: CharacterModel.Bundle)
                var (view, w) = Open();
                foreach (var b in w.Items)
                    Assert.That(b.ButtonPressed, Is.EqualTo(b.name == "Bundle_" + shown.Id), saved + ": " + b.name);
                AssertShown(w, shown.Name, shown.Line, true, saved);
                w.Equip();
                Assert.That(game.Profile["bundle"], Is.EqualTo(saved), "nothing to equip: the save stays");
                stage.Calls.Clear();
                w.Leave();
                Assert.That(stage.Calls, Has.No.Member("wear:" + shown.Id), "he wears it already");
                Assert.That(game.Profile["bundle"], Is.EqualTo(saved));
                view.OpenWardrobe();
                Item(w, "Bundle_neon").EmitPressed();
                AssertShown(w, "NEON STRIKER", "Street style with a cyan edge.", false, "another card");
                w.EquipButton.EmitPressed();
                Assert.That(game.Profile["bundle"], Is.EqualTo("neon"), "chosen by the player");
                w.Leave();
            }
        }

        // ------------------------------------------------------------------ poses

        [Test]
        public void TheLobbyPosesPlayOnTheHeroAndEquipMakesOneHisOwn()
        {
            var (view, w) = Open();
            var outfit = w.Items[0];
            w.Layer.Q<UiButton>("WardTab_lobby").EmitPressed();
            Assert.That(w.Kind, Is.EqualTo("lobby"));
            var tabs = w.Layer.Q("WardTabs");
            for (int i = 0; i < 3; i++)
                Assert.That(UiLayout.GetMeta(tabs[i], "on"), Is.EqualTo(i == 1), tabs[i].name + ": the open category marked");
            Assert.That(Names(w), Is.EqualTo(new[] { "Pose_stance", "Pose_random", "Pose_lobby_hip", "Pose_lobby_shift", "Pose_lobby_look", "Pose_lobby_stance" }));
            Assert.That(view.CanvasOf(outfit), Is.Null, "the cards' drawing let go with them");
            foreach (var b in w.Items)
            {
                Assert.That(b.CustomMinimumSize, Is.EqualTo(WardrobeRules.POSE_SIZE));
                Assert.That(b.ButtonPressed, Is.EqualTo(b.name == "Pose_stance"), b.name);
            }
            AssertShown(w, "AT EASE", "The weight on one leg, arms loose.", true, "the game's own pose equipped");
            Assert.That(stage.Calls, Is.EqualTo(new[] { "camera:wardrobe" }), "a category alone plays nothing");
            stage.Calls.Clear();
            Item(w, "Pose_lobby_hip").EmitPressed();
            Assert.That(stage.Calls, Is.EqualTo(new[] { "pose:lobby_hip", "lobby:cheer", "clip:lobby_hip@0.3" }),
                "as the lobby would play it, the gesture at once");
            Assert.That(w.Previewed("lobby"), Is.EqualTo("lobby_hip"));
            AssertShown(w, "HAND ON HIP", "A hand on the hip.", false, "a gesture");
            stage.Calls.Clear();
            Item(w, "Pose_random").EmitPressed();
            Assert.That(stage.Calls, Is.EqualTo(new[] { "pose:", "lobby:cheer" }), "RANDOM: a gesture now and then (pose_choice \"\")");
            AssertShown(w, "RANDOM", "A new gesture now and then.", false, "RANDOM");
            stage.Calls.Clear();
            files.Remove(GameState.PROFILE_PATH);
            w.EquipButton.EmitPressed();
            Assert.That(game.Profile["lobby_pose"], Is.EqualTo("random"));
            Assert.That(Saved("lobby_pose", "random"), Is.True);
            Assert.That(stage.Calls, Is.EqualTo(new[] { "pose:" }), "the hero's pose_choice from now on");
            AssertShown(w, "RANDOM", "A new gesture now and then.", true, "EQUIP");
            Item(w, "Pose_stance").EmitPressed();
            stage.Calls.Clear();
            view.GoBack();
            Assert.That(stage.Calls, Is.EqualTo(new[] { "pose:", "lobby:cheer", "camera:main" }), "the equipped RANDOM back");
            Assert.That(w.Kind, Is.EqualTo("outfit"), "OUTFIT open next time");
            view.OpenWardrobe();
            Assert.That(w.Kind, Is.EqualTo("outfit"));
            w.Layer.Q<UiButton>("WardTab_lobby").EmitPressed();
            Assert.That(Item(w, "Pose_random").ButtonPressed, Is.True, "the equipped pose shown");
        }

        [Test]
        public void TheVictoryPosesPlayTheResultsPose()
        {
            var (view, w) = Open();
            w.Layer.Q<UiButton>("WardTab_victory").EmitPressed();
            Assert.That(Names(w), Is.EqualTo(new[] { "Pose_random", "Pose_victory", "Pose_victory_pose" }));
            AssertShown(w, "THE GAME'S CHOICE", "The results pick the pose.", true, "the game's choice equipped");
            stage.Calls.Clear();
            Item(w, "Pose_random").EmitPressed();
            Assert.That(stage.Calls, Is.EqualTo(new[] { "victory:victory_pose" }), "\"\": the results' cheer");
            stage.Calls.Clear();
            Item(w, "Pose_victory").EmitPressed();
            Assert.That(stage.Calls, Is.EqualTo(new[] { "victory:victory" }));
            AssertShown(w, "CHEER", "Both arms up after a win.", false, "CHEER");
            stage.Calls.Clear();
            w.EquipButton.EmitPressed();
            Assert.That(game.Profile["victory_pose"], Is.EqualTo("victory"));
            Assert.That(Saved("victory_pose", "victory"), Is.True);
            Assert.That(stage.Calls, Is.Empty, "the lobby's pose stays");
            AssertShown(w, "CHEER", "Both arms up after a win.", true, "EQUIP");
            w.Layer.Q<UiButton>("WardTab_outfit").EmitPressed();
            Assert.That(w.Items.Count, Is.EqualTo(CharacterBundles.Ids.Length));
            AssertShown(w, "ROOKIE", "The classic starter look.", true, "back on OUTFIT");
        }

        // ------------------------------------------------------------------ the ways out, the popups over it

        [Test]
        public void AndroidBackAndCloseLayersCloseIt()
        {
            var (view, w) = Open();
            Item(w, "Bundle_neon").EmitPressed();
            stage.Calls.Clear();
            view.GoBack();
            Assert.That(w.IsOpen, Is.False, "Android back: _close_wardrobe");
            Assert.That(stage.Calls, Is.EqualTo(new[] { "wear:default", "pose:lobby_easy", "lobby:cheer", "camera:main" }));
            Assert.That(view.Q("Wardrobe"), Is.Null);
            Assert.That(UiLayout.IsVisible(view.MainUi), Is.True);
            // close_layers (a match was found)
            view.OpenWardrobe();
            Item(w, "Bundle_royal").EmitPressed();
            stage.Calls.Clear();
            view.CloseLayers();
            Assert.That(w.IsOpen, Is.False, "close_layers");
            Assert.That(stage.Calls, Is.EqualTo(new[] { "wear:default", "pose:lobby_easy", "lobby:cheer", "camera:main" }));
            Assert.That(view.Q("Wardrobe"), Is.Null);
            Assert.That(UiLayout.IsVisible(view.MainUi), Is.True);
            // with nothing open, back asks before quitting again
            view.GoBack();
            Assert.That(view.Dialogs.Modal, Is.Not.Null, "confirm_quit");
            Assert.That(stage.Calls.Count, Is.EqualTo(4), "WARDROBE closed once");
        }

        [Test]
        public void APopupComesOverItAndAndroidBackClosesThePopupFirst()
        {
            var (view, w) = Open();
            Item(w, "Bundle_neon").EmitPressed();
            var layer = w.Layer;
            stage.Calls.Clear();
            // a popup the lobby opens while WARDROBE is up (a duel challenge, a group invite, the quit question)
            view.Dialogs.Confirm("QUIT?", "Leave the game?", "QUIT", () => { });
            Assert.That(view.Dialogs.Modal, Is.Not.Null, "the popup");
            Assert.That(w.IsOpen, Is.True, "WARDROBE stays under it");
            Assert.That(w.Layer, Is.SameAs(layer));
            Assert.That(layer.parent, Is.SameAs(view), "on the lobby still");
            Assert.That(view.IndexOf(view.Dialogs.Modal), Is.GreaterThan(view.IndexOf(layer)), "the popup over WARDROBE");
            Assert.That(stage.Calls, Is.Empty, "the preview stays on the hero, the camera on the wardrobe");
            Assert.That(w.PreviewBundle, Is.EqualTo("neon"));
            Assert.That(UiLayout.IsVisible(view.MainUi), Is.False, "the lobby's controls stay hidden");
            Assert.That(view.ModalOpen(), Is.True);
            Assert.That(w.DragAllowed(), Is.False, "no drag under the popup");
            view.Process(0.1);
            Assert.That(w.IsOpen, Is.True, "the lobby's frame leaves it be");
            // Android back: the popup (its own way back), then WARDROBE
            view.GoBack();
            Assert.That(view.Dialogs.Modal, Is.Null, "the popup closed");
            Assert.That(w.IsOpen, Is.True, "WARDROBE still open");
            Assert.That(stage.Calls, Is.Empty);
            Assert.That(w.DragAllowed(), Is.True);
            view.GoBack();
            Assert.That(w.IsOpen, Is.False, "then WARDROBE");
            Assert.That(stage.Calls, Is.EqualTo(new[] { "wear:default", "pose:lobby_easy", "lobby:cheer", "camera:main" }));
            Assert.That(UiLayout.IsVisible(view.MainUi), Is.True);
            Assert.That(view.Bare(), Is.True);
            // close_layers with a popup over WARDROBE: both go
            view.OpenWardrobe();
            Item(w, "Bundle_royal").EmitPressed();
            view.Dialogs.Confirm("QUIT?", "Leave the game?", "QUIT", () => { });
            stage.Calls.Clear();
            view.CloseLayers();
            Assert.That(view.Dialogs.Modal, Is.Null);
            Assert.That(w.IsOpen, Is.False);
            Assert.That(stage.Calls, Is.EqualTo(new[] { "wear:default", "pose:lobby_easy", "lobby:cheer", "camera:main" }));
            // WARDROBE closing under a popup leaves the popup
            view.OpenWardrobe();
            view.Dialogs.Confirm("QUIT?", "Leave the game?", "QUIT", () => { });
            var popup = view.Dialogs.Modal;
            w.Leave();
            Assert.That(w.IsOpen, Is.False);
            Assert.That(view.Dialogs.Modal, Is.SameAs(popup), "the popup stays");
            view.Dialogs.CloseModal();
            // opening WARDROBE closes the open popup first (lobby.dialogs.close_modal())
            view.Dialogs.Confirm("QUIT?", "Leave the game?", "QUIT", () => { });
            view.OpenWardrobe();
            Assert.That(view.Dialogs.Modal, Is.Null, "dialogs.close_modal()");
            Assert.That(w.IsOpen, Is.True);
        }

        [Test]
        public void ADragTurnsTheHeroOnlyWithNothingOverWardrobe()
        {
            var (view, w) = Open();
            Assert.That(w.DragAllowed(), Is.True);
            view.SettingsButton.EmitPressed();
            Assert.That(view.FindSettings(), Is.Not.Null);
            Assert.That(w.IsOpen, Is.True, "SETTINGS over it");
            Assert.That(w.DragAllowed(), Is.False, "SETTINGS over WARDROBE");
            view.FindSettings().RemoveFromHierarchy();
            Assert.That(w.DragAllowed(), Is.True);
            w.Close();
            Assert.That(w.DragAllowed(), Is.False, "closed");
        }

        // ------------------------------------------------------------------ the drag (lobby.gd _input, _in_drag_zone)

        // A point on the VIEW screen as Unity's input gives it (y up from the bottom), at fractions of the width and of
        // the height from the top (Godot's).
        static Vector2 At(float fx, float fy) => new Vector2(fx * VIEW.x, VIEW.y - fy * VIEW.y);

        [Test]
        public void TheDragsZoneIsRoundTheHeroOrRightOfWardrobesItems()
        {
            var view = Make();
            var drag = new HeroDrag();
            Assert.That(drag.Pointer, Is.EqualTo(HeroDrag.NONE));
            // the lobby's: round the hero (x 0.28 to 0.66 of the width, y 0.1 to 0.86 from the top)
            Assert.That(drag.Down(view, 3, At(0.4f, 0.5f), VIEW), Is.True, "beside the hero");
            Assert.That(drag.Pointer, Is.EqualTo(3), "_drag_index");
            drag.Up(3);
            Assert.That(drag.Pointer, Is.EqualTo(HeroDrag.NONE));
            Assert.That(drag.Down(view, 3, At(0.64f, 0.8f), VIEW), Is.True, "low, right of him");
            drag.Up(3);
            Assert.That(drag.Down(view, 3, At(0.4f, 0.88f), VIEW), Is.False,
                "the bottom bar (0.12 of the height from the bottom: Input's y goes up, Godot's down)");
            Assert.That(drag.Down(view, 3, At(0.9f, 0.3f), VIEW), Is.False, "the mode card's side");
            Assert.That(drag.Down(view, 3, At(0.4f, 0.05f), VIEW), Is.False, "the top bar");
            Assert.That(drag.Pointer, Is.EqualTo(HeroDrag.NONE));
            Assert.That(HeroDrag.InZone(view, new Vector2(0.4f * VIEW.x, 0.5f * VIEW.y), VIEW), Is.True, "Lobby.InDragZone");
            // WARDROBE's while it is open: right of the items (x over 0.62, y 0.1 to 0.86 from the top)
            view.BottomBar.Q<UiButton>("BundlesButton").EmitPressed();
            Assert.That(Wardrobe.IsOpenOn(view), Is.True);
            Assert.That(drag.Down(view, 3, At(0.4f, 0.5f), VIEW), Is.False, "the items");
            Assert.That(drag.Down(view, 3, At(0.9f, 0.9f), VIEW), Is.False, "EQUIP");
            Assert.That(drag.Down(view, 3, At(0.78f, 0.82f), VIEW), Is.True, "at his shoes");
            drag.Up(3);
            Assert.That(drag.Down(view, 3, At(0.9f, 0.3f), VIEW), Is.True, "right of the items");
            drag.Up(3);
            Assert.That(drag.Down(view, 3, At(0.64f, 0.3f), VIEW), Is.True);
            drag.Up(3);
            Assert.That(HeroDrag.InZone(view, new Vector2(0.9f * VIEW.x, 0.3f * VIEW.y), VIEW), Is.True, "WardrobeRules.InDragZone");
            // closed: the lobby's again
            Wardrobe.Find(view).Close();
            Assert.That(drag.Down(view, 3, At(0.9f, 0.3f), VIEW), Is.False);
            Assert.That(drag.Down(view, 3, At(0.4f, 0.5f), VIEW), Is.True);
            Assert.That(drag.Down(null, 4, At(0.4f, 0.5f), VIEW), Is.False, "no lobby");
        }

        [Test]
        public void OnePointerTurnsTheHeroUntilItLiftsAndOnlyWithNothingOverTheLobby()
        {
            var view = Make();
            var drag = new HeroDrag();
            var p = At(0.4f, 0.5f);
            Assert.That(drag.Down(view, 2, p, VIEW), Is.True);
            Assert.That(drag.Move(2, p + new Vector2(30f, 5f)), Is.EqualTo(30f), "d.relative.x");
            Assert.That(drag.Move(2, p + new Vector2(10f, 0f)), Is.EqualTo(-20f), "from where it was last");
            Assert.That(drag.Down(view, 4, At(0.45f, 0.5f), VIEW), Is.False, "one at a time");
            Assert.That(drag.Move(4, At(0.6f, 0.5f)), Is.EqualTo(0f), "another finger turns nothing");
            drag.Up(4);
            Assert.That(drag.Pointer, Is.EqualTo(2), "another finger lifting ends nothing");
            Assert.That(drag.Move(2, At(0.95f, 0.95f)), Is.EqualTo(0.95f * VIEW.x - (p.x + 10f)).Within(1e-3f),
                "out of the zone it turns him still");
            // what opens over the lobby later does not stop it (lobby.gd _input: only its index)
            view.Dialogs.Confirm("QUIT?", "Leave the game?", "QUIT", () => { });
            Assert.That(drag.Move(2, At(0.95f, 0.95f) + new Vector2(-8f, 0f)), Is.EqualTo(-8f));
            drag.Up(2);
            Assert.That(drag.Pointer, Is.EqualTo(HeroDrag.NONE), "lifted");
            Assert.That(drag.Move(2, p), Is.EqualTo(0f));
            // none starts under a popup, the TEAM box or SETTINGS (_modal_open)
            Assert.That(drag.Down(view, 2, p, VIEW), Is.False, "a popup over the lobby");
            view.Dialogs.CloseModal();
            view.SettingsButton.EmitPressed();
            Assert.That(drag.Down(view, 2, p, VIEW), Is.False, "SETTINGS");
            view.FindSettings().RemoveFromHierarchy();
            // the mouse in the editor
            Assert.That(drag.Down(view, HeroDrag.MOUSE, p, VIEW), Is.True);
            Assert.That(drag.Move(HeroDrag.MOUSE, p + new Vector2(64f, 0f)), Is.EqualTo(64f));
            Assert.That(LobbyRules.TurnYaw(0f, VIEW.x, VIEW.x), Is.EqualTo((float)(6.0 - 2.0 * Math.PI)).Within(1e-5f),
                "a full turn in about one screen width of drag");
            drag.Up(HeroDrag.MOUSE);
            // with WARDROBE open, a popup over it: none starts either
            view.OpenWardrobe();
            view.Dialogs.Confirm("QUIT?", "Leave the game?", "QUIT", () => { });
            Assert.That(drag.Down(view, 2, At(0.9f, 0.3f), VIEW), Is.False, "a popup over WARDROBE");
            view.GoBack();
            Assert.That(drag.Down(view, 2, At(0.9f, 0.3f), VIEW), Is.True, "the popup gone");
        }

        static Touch Finger(int id, TouchPhase phase, Vector2 at) => new Touch { fingerId = id, phase = phase, position = at };

        /// <summary>A touch that is gone without a lift (the app in the background, the screen off, a call) is up, as in the match's
        /// controls (TouchRouter): the next finger turns the hero, and a finger with the same number from its own place (it
        /// turned him by the whole way from the old one).</summary>
        [Test]
        public void AFingerThatIsGoneWithoutALiftTurnsTheHeroNoMore()
        {
            var view = Make();
            var drag = new HeroDrag();
            Vector2 p = At(0.35f, 0.5f), q = At(0.6f, 0.4f);
            float Frame(params Touch[] now) => drag.Touches(view, now, now.Length, VIEW);
            Assert.That(Frame(Finger(0, TouchPhase.Began, p)), Is.EqualTo(0f));
            Assert.That(Frame(Finger(0, TouchPhase.Moved, p + new Vector2(40f, 0f))), Is.EqualTo(40f));
            Assert.That(Frame(Finger(0, TouchPhase.Stationary, p + new Vector2(40f, 0f))), Is.EqualTo(0f));
            Assert.That(drag.Pointer, Is.EqualTo(0), "it rests on the screen");
            // the app went away under the finger: no word of its lift
            Assert.That(Frame(), Is.EqualTo(0f));
            Assert.That(drag.Pointer, Is.EqualTo(HeroDrag.NONE), "gone: up");
            Frame(Finger(1, TouchPhase.Began, q));
            Assert.That(drag.Pointer, Is.EqualTo(1), "another finger turns him");
            Assert.That(Frame(Finger(1, TouchPhase.Moved, q - new Vector2(15f, 0f))), Is.EqualTo(-15f));
            // gone, and in the same frame another one is there
            Frame(Finger(2, TouchPhase.Began, p));
            Assert.That(drag.Pointer, Is.EqualTo(2), "the one that is there");
            // its number again at once: a new finger, from its own place
            Assert.That(Frame(Finger(2, TouchPhase.Began, q)), Is.EqualTo(0f));
            Assert.That(Frame(Finger(2, TouchPhase.Moved, q + new Vector2(5f, 0f))), Is.EqualTo(5f), "from where it went down");
            // and one that goes down again outside the zone has him no more
            Frame(Finger(2, TouchPhase.Began, At(0.95f, 0.5f)));
            Assert.That(drag.Pointer, Is.EqualTo(HeroDrag.NONE));
            // a touch among others is not gone, and the mouse (the editor's) is no touch
            Frame(Finger(3, TouchPhase.Began, p));
            Frame(Finger(4, TouchPhase.Began, q), Finger(3, TouchPhase.Stationary, p));
            Assert.That(drag.Pointer, Is.EqualTo(3));
            Frame(Finger(3, TouchPhase.Ended, p));
            Assert.That(drag.Down(view, HeroDrag.MOUSE, p, VIEW), Is.True);
            Frame();
            Assert.That(drag.Pointer, Is.EqualTo(HeroDrag.MOUSE));
        }

        [Test]
        public void WithNoHeroOrNoStageNothingBreaks()
        {
            // no model on the stage (lobby.model == null): the poses play nothing and leaving puts nothing back
            stage.Worn = null;
            var (view, w) = Open();
            Item(w, "Bundle_neon").EmitPressed();
            Assert.That(stage.Calls, Is.EqualTo(new[] { "camera:wardrobe", "wear:neon" }), "lobby.wear: its own check");
            w.Layer.Q<UiButton>("WardTab_lobby").EmitPressed();
            Item(w, "Pose_lobby_look").EmitPressed();
            w.Layer.Q<UiButton>("WardTab_victory").EmitPressed();
            Item(w, "Pose_victory").EmitPressed();
            stage.Calls.Clear();
            view.GoBack();
            Assert.That(stage.Calls, Is.EqualTo(new[] { "camera:main" }));
            // no stage at all (a lobby with no scene: WardrobeHooks.Open finds no LobbyEntry)
            LobbyHooks.OpenWardrobe = lobby => Wardrobe.Of(lobby).Open();
            w.Stage = null;
            view.OpenWardrobe();
            Assert.That(w.IsOpen, Is.True);
            Item(w, "Bundle_wolf").EmitPressed();
            w.EquipButton.EmitPressed();
            Assert.That(game.Profile["bundle"], Is.EqualTo("wolf"));
            w.Layer.Q<UiButton>("WardTab_lobby").EmitPressed();
            Item(w, "Pose_lobby_shift").EmitPressed();
            w.EquipButton.EmitPressed();
            Assert.That(game.Profile["lobby_pose"], Is.EqualTo("lobby_shift"));
            w.Process();
            view.GoBack();
            Assert.That(w.IsOpen, Is.False);
            Assert.That(stage.Calls, Is.EqualTo(new[] { "camera:main" }), "the stage it no longer has is left alone");
            Assert.That(Wardrobe.Find(Make()), Is.Null, "a lobby whose WARDROBE never opened");
            Assert.That(Wardrobe.Find(null), Is.Null);
            // no profile (no GameState): nothing equipped
            Services.Reset();
            Assert.That(Wardrobe.Equipped("outfit"), Is.EqualTo(""));
            Assert.That(Wardrobe.Equipped("lobby"), Is.EqualTo(""));
        }

        // ------------------------------------------------------------------ the drawing

        static Texture2D Tex(string name) => new Texture2D(4, 4) { name = name };

        static void AssertOps(RecordingCanvas ci, params string[] ops)
        {
            var got = new List<string>();
            foreach (var c in ci.Calls)
                got.Add(c.Op);
            Assert.That(got, Is.EqualTo(ops));
        }

        [Test]
        public void TheThirdCardIsWholeBesideTheListsBar()
        {
            // Godot's column grows by the list's bar (ScrollContainer's minimum: the content and the shown bar), so no card is cut
            var host = new GameObject("WardrobeHost");
            try
            {
                var (view, w) = Open();
                UiRoot.Create(host.transform, fonts).rootVisualElement.Add(view);
                view.style.width = VIEW.x;
                view.style.height = VIEW.y;
                view.style.right = StyleKeyword.Auto;
                view.style.bottom = StyleKeyword.Auto;
                ScreenTree.LayOut(view);
                VisualElement third = w.Items[2];
                UiScroll list = third.GetFirstAncestorOfType<UiScroll>();
                Assert.That(list, Is.Not.Null);
                list.UpdateScrollbars();
                ScreenTree.LayOut(view);
                VisualElement window = third.hierarchy.parent.hierarchy.parent;     // (the grid's: what the list shows)
                Assert.That(window.worldBound.width, Is.LessThan(list.worldBound.width), "the outfits need the bar");
                Assert.That(third.worldBound.width, Is.EqualTo(WardrobeRules.CARD_SIZE.x).Within(0.01f));
                Assert.That(third.worldBound.xMax, Is.LessThanOrEqualTo(window.worldBound.xMax + 0.01f), "the third card is not cut");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        /// The look a player wears stands in sight as WARDROBE opens, wherever it is in the list; one in the first rows leaves the
        /// list at its top. From then on the list is the player's: nothing pulls it back under his finger.
        [TestCase(1280, 720)]
        [TestCase(1600, 720)]
        public void TheWornLooksCardIsInSightAsTheListOpens(int wide, int high)
        {
            foreach (LookInfo look in Looks.All)
            {
                game.Profile["bundle"] = look.Id;
                using var window = new GodotWindow(fonts, wide, high);
                var view = new Lobby();
                view.Ready(new Vector2(wide, high));
                window.Show(view);
                view.OpenWardrobe();
                Wardrobe w = Wardrobe.Find(view);
                UiButton card = Item(w, "Bundle_" + look.Id);
                UiScroll list = card.GetFirstAncestorOfType<UiScroll>();
                Settle(view, list);
                Assert.That(card.ButtonPressed, Is.True, look.Id);
                AssertInSight(card, list, look.Id + " as it opens");
                if (card.layout.yMax <= list.layout.height)
                    Assert.That(list.ScrollVertical, Is.EqualTo(0f), look.Id + ": the list starts at its top");

                // the other categories and back: in sight again
                view.Q<UiButton>("WardTab_lobby").EmitPressed();
                Settle(view, list);
                AssertInSight(Item(w, "Pose_stance"), list, "the pose worn");
                view.Q<UiButton>("WardTab_outfit").EmitPressed();
                card = Item(w, "Bundle_" + look.Id);
                Settle(view, list);
                AssertInSight(card, list, look.Id + " back on OUTFIT");

                // the player's own place: the list's top and its end stay where he puts them, laid out again or not
                foreach (float place in new[] { 0f, 1e6f })
                {
                    list.ScrollVertical = place;
                    float at = list.ScrollVertical;
                    card.parent.style.paddingBottom = place == 0f ? 1f : 2f;
                    Settle(view, list);
                    Assert.That(list.ScrollVertical, Is.EqualTo(at).Within(0.01f), look.Id + ": the player's place");
                }
                w.Leave();
            }
        }

        // a few frames of the page (its panels sort their children and the list its bar in each)
        static void Settle(VisualElement view, UiScroll list)
        {
            for (int i = 0; i < 3; i++)
            {
                ScreenTree.LayOut(view);
                view.Query<UiPanel>().ForEach(p => p.Sort());
                list.UpdateScrollbars();
            }
            ScreenTree.LayOut(view);
        }

        static void AssertInSight(VisualElement card, UiScroll list, string why)
        {
            Rect on = card.worldBound, sight = list.worldBound;
            Assert.That(on.height, Is.GreaterThan(50f), why + ": laid out");
            Assert.That(on.yMin, Is.GreaterThanOrEqualTo(sight.yMin - 0.01f), why + ": its top");
            Assert.That(on.yMax, Is.LessThanOrEqualTo(sight.yMax + 0.01f), why + ": its bottom");
        }

        /// A card shows the clothes: the upper half of the outfit's picture over the whole card, one glow of its colour behind it, the
        /// name strip and the colour's bar on its foot.
        [Test]
        public void ACardShowsTheClothesOverTheWholeCard()
        {
            var portrait = Tex("portrait");
            var glow = Tex("glow");
            try
            {
                Color rc = WardrobeRules.OutfitColor("blaze");
                var s = WardrobeRules.CARD_SIZE;
                var ci = new RecordingCanvas { Size = s };
                Wardrobe.DrawCard(ci, rc, portrait, glow, true, true, false);
                AssertOps(ci, "draw_rect", "draw_texture_rect", "draw_texture_rect_region", "draw_rect", "draw_rect", "draw_rect", "draw_colored_polygon",
                    "draw_polyline");
                var c = ci.Calls;
                Assert.That(c[0]["rect"], Is.EqualTo(new Rect(Vector2.zero, s)));
                Assert.That(c[0]["color"], Is.EqualTo(WardrobeRules.ITEM_BG));
                Assert.That(c[1]["texture"], Is.SameAs(glow));
                Assert.That(c[1]["rect"], Is.EqualTo(new Rect(Vector2.zero, s)), "one glow, inside the card");
                Assert.That(c[2]["texture"], Is.SameAs(portrait));
                Assert.That(c[2]["rect"], Is.EqualTo(new Rect(Vector2.zero, s)), "the picture over the whole card");
                Assert.That(c[3]["rect"], Is.EqualTo(new Rect(0f, 120f, 168f, 36f)), "the name strip on its foot");
                Assert.That(c[4]["rect"], Is.EqualTo(new Rect(0f, 151f, 168f, 5f)));
                Assert.That(c[4]["color"], Is.EqualTo(rc), "the outfit's colour bar");
                Assert.That(c[5]["rect"], Is.EqualTo(new Rect(1.5f, 1.5f, 165f, 153f)));
                Assert.That((c[5]["color"], c[5]["filled"], c[5]["width"]), Is.EqualTo(((object)UiKit.ACCENT, (object)false, (object)3f)), "equipped: teal");
                Assert.That(c[6]["points"], Is.EqualTo(new[] { new Vector2(168f, 117f), new Vector2(168f, 151f), new Vector2(134f, 151f) }),
                    "the tick on the bar's corner, 34");
                // shown, hovered, neither (never over an equipped card)
                ci.Clear();
                Wardrobe.DrawCard(ci, rc, portrait, glow, false, true, true);
                Assert.That(ci.Calls.Count, Is.EqualTo(6));
                Assert.That(ci.Calls[5]["color"], Is.EqualTo(new Color(1f, 1f, 1f, 0.95f)), "shown: white");
                ci.Clear();
                Wardrobe.DrawCard(ci, rc, portrait, glow, false, false, true);
                Assert.That((ci.Calls[5]["color"], ci.Calls[5]["width"]), Is.EqualTo(((object)new Color(1f, 1f, 1f, 0.5f), (object)2f)), "hovered");
                ci.Clear();
                Wardrobe.DrawCard(ci, rc, portrait, glow, false, false, false);
                Assert.That((ci.Calls[5]["color"], ci.Calls[5]["width"]), Is.EqualTo(((object)new Color(1f, 1f, 1f, 0.1f), (object)1f)), "a faint edge");
                ci.Clear();
                Wardrobe.DrawCard(ci, rc, null, glow, false, false, false);
                AssertOps(ci, "draw_rect", "draw_texture_rect", "draw_rect", "draw_rect", "draw_rect");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(portrait);
                UnityEngine.Object.DestroyImmediate(glow);
            }
        }

        [Test]
        public void APoseTileIsDrawnAsLobbyWardrobesPoseTile()
        {
            var s = WardrobeRules.POSE_SIZE;
            var ci = new RecordingCanvas { Size = s };
            Wardrobe.DrawTile(ci, "STAND TALL", "Tall and calm, eyes front.", true, false);
            AssertOps(ci, "draw_colored_polygon", "draw_string", "draw_string", "draw_rect", "draw_colored_polygon", "draw_polyline");
            var c = ci.Calls;
            Assert.That(c[0]["color"], Is.EqualTo(WardrobeRules.ITEM_BG));
            Assert.That(c[0]["points"], Is.EqualTo(UiKit.ChamferPoints(new Rect(Vector2.zero, s), 10f, new[] { "br" })), "its bottom-right corner cut");
            Assert.That((c[1]["text"], c[1]["font_size"], c[1]["pos"], c[1]["modulate"]),
                Is.EqualTo(((object)"STAND TALL", (object)22, (object)new Vector2(16f, 30f), (object)UiKit.TEXT)));
            Assert.That((c[2]["text"], c[2]["font_size"], c[2]["pos"], c[2]["modulate"]),
                Is.EqualTo(((object)"Tall and calm, eyes front.", (object)14, (object)new Vector2(16f, 62f), (object)UiKit.TEXT_DIM)));
            Assert.That(c[3]["rect"], Is.EqualTo(new Rect(1.5f, 1.5f, 255f, 93f)));
            Assert.That((c[3]["color"], c[3]["filled"], c[3]["width"]), Is.EqualTo(((object)UiKit.ACCENT, (object)false, (object)3f)), "equipped: yellow");
            Assert.That(c[4]["points"], Is.EqualTo(new[] { new Vector2(258f, 66f), new Vector2(258f, 96f), new Vector2(228f, 96f) }), "the tick, 30");
            ci.Clear();
            Wardrobe.DrawTile(ci, "CHEER", "Both arms up after a win.", false, true);
            Assert.That(ci.Calls.Count, Is.EqualTo(4));
            Assert.That(ci.Calls[3]["color"], Is.EqualTo(new Color(1f, 1f, 1f, 0.95f)), "shown: white");
            ci.Clear();
            Wardrobe.DrawTile(ci, "LOBBY_DANCE", "", false, false);
            AssertOps(ci, "draw_colored_polygon", "draw_string", "draw_rect");
            Assert.That(ci.Calls[2]["rect"], Is.EqualTo(new Rect(0.5f, 0.5f, 257f, 95f)));
            Assert.That((ci.Calls[2]["color"], ci.Calls[2]["width"]), Is.EqualTo(((object)new Color(1f, 1f, 1f, 0.1f), (object)1f)), "a faint edge");
        }
    }
}
