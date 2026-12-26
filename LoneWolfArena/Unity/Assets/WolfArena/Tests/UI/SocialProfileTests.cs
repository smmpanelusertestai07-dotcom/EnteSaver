using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Net.Protocol;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// PROFILE and the player card (UI/Screens/Social/SocialProfile.cs) against lobby_profile.gd on main, over a fake
    /// online service: the layer over the lobby and its tabs; this player's name card (name, level with its XP bar,
    /// PLAYER ID with COPY, the signature and its editor, PLAYING SINCE) following the profile; CAREER's
    /// numbers and BY MODE plates; HISTORY's rows and their player cards; NAME CARD's banner and picture pickers;
    /// BLOCKED (newest first, UNBLOCK asked first, following blocks made elsewhere) and its second part, MUTED (the same
    /// way; UNMUTE at once); another player's card (online or
    /// last seen, FRIEND / BLOCKED, CHAT, ADD FRIEND / REQUEST SENT / REMOVE FRIEND, BLOCK / UNBLOCK, DUEL 1 VS 1) and
    /// its CAREER block as SHOW MY CAREER leaves it (the career, or that it is hidden; nothing before card v3). This
    /// phone's own switch (Cloud.my_card without a career) is CloudCardsTests.CardV3_NetFeatureCheck's.
    /// </summary>
    public sealed class SocialProfileTests
    {
        SocialTestKit kit;
        VisualElement root;
        SocialDialogs dialogs;
        SocialLobby social;

        [SetUp]
        public void Fresh()
        {
            kit = new SocialTestKit();
            root = new VisualElement { name = "LobbyUi" };
            dialogs = new SocialDialogs(root);
            social = new SocialLobby(kit.Game, kit.Link, dialogs, kit.Env.Env);
            social.Ready();
        }

        [TearDown]
        public void Drop()
        {
            social.Exit();
            kit.Dispose();
            LobbyHooks.ResetForTests();
        }

        static string Id(string seed) => SocialTestKit.Id(seed);

        static string Code(string id) => SocialTexts.FriendCode(id);

        long Now => kit.Env.Now;

        GDict Profile => kit.Game.Profile;

        T Find<T>(string name) where T : VisualElement => root.Q<T>(name);

        /// <summary>A part of this player's name card (PROFILE's right column).</summary>
        T InCard<T>(string name) where T : VisualElement => social.Profile.Card?.Q<T>(name);

        /// <summary>A part of the open player card (null: none open).</summary>
        T InPlayer<T>(string name) where T : VisualElement => social.Profile.PlayerBox?.Q<T>(name);

        static void Tap(UiButton b, string what)
        {
            Assert.That(b, Is.Not.Null, what);
            Assert.That(b.Disabled, Is.False, what + " can be tapped");
            b.EmitPressed();
        }

        void Tap(string name) => Tap(Find<UiButton>(name), name);

        /// <summary>The open popup's button that reads `text` (null: none).</summary>
        UiButton ModalButton(string text)
        {
            UiButton found = null;
            dialogs.Modal?.Query<UiButton>().ForEach(b =>
            {
                if (found == null && b.text == text)
                    found = b;
            });
            return found;
        }

        /// <summary>A label under `within` that reads `text` (null: none).</summary>
        static Label TextIn(VisualElement within, string text)
        {
            Label found = null;
            within?.Query<Label>().ForEach(l =>
            {
                if (found == null && l.text == text)
                    found = l;
            });
            return found;
        }

        /// <summary>The names under `within` that start with `prefix`, in the order they show.</summary>
        static List<string> Named(VisualElement within, string prefix)
        {
            var names = new List<string>();
            within?.Query<VisualElement>().ForEach(e =>
            {
                if (e.name != null && e.name.StartsWith(prefix, System.StringComparison.Ordinal))
                    names.Add(e.name);
            });
            return names;
        }

        int Count(string call)
        {
            int n = 0;
            foreach (string c in kit.Link.DirectoryCalls)
            {
                if (c == call)
                    n++;
            }
            return n;
        }

        static GDict Match(string result, string mode, string enemy, string id, long score, long enemyScore, long t,
            long kills = 0, long damage = 0, long headshots = 0) =>
            new GDict
            {
                ["result"] = result, ["mode"] = mode, ["enemy"] = enemy, ["id"] = id, ["score"] = score, ["enemy_score"] = enemyScore,
                ["kills"] = kills, ["damage"] = damage, ["headshots"] = headshots, ["t"] = t,
            };

        // ---------------------------------------------------------------- the layer

        [Test]
        public void Open_ALayerOverTheLobby_ItsTabs_AndClose()
        {
            social.Friends.Open("friends");
            Assert.That(dialogs.Modal, Is.Not.Null);
            social.Profile.Open();
            Assert.That(dialogs.Modal, Is.Null, "PROFILE takes the place of an open popup");
            Assert.That(Find<VisualElement>("Profile"), Is.SameAs(social.Profile.Layer));
            Assert.That(kit.Env.Calls, Does.Contain("lobby hidden"), "the lobby's own controls hide under the page");
            Assert.That(Find<Label>("PageTitle").text, Is.EqualTo("PROFILE"));
            var tabs = new List<string>();
            foreach (string[] t in SocialTexts.PROFILE_TABS)
                tabs.Add(Find<UiButton>("ProfileTab_" + t[0]).text);
            Assert.That(tabs, Is.EqualTo(new[] { "CAREER", "HISTORY", "NAME CARD", "BLOCKED" }));
            Assert.That(social.Profile.Tab, Is.EqualTo("career"));
            Tap("ProfileTab_history");
            Assert.That(social.Profile.Tab, Is.EqualTo("history"));
            Assert.That(Find<UiPanel>("HistoryEmpty"), Is.Not.Null);
            social.Profile.Open("blocked");
            Assert.That(social.Profile.Tab, Is.EqualTo("blocked"), "open again: just the tab");
            social.Profile.ShowTab("nonsense");
            Assert.That(social.Profile.Tab, Is.EqualTo("career"), "an unknown tab is CAREER");
            kit.Env.Calls.Clear();
            Tap("ProfileClose");
            Assert.That(social.Profile.Layer, Is.Null);
            Assert.That(Find<VisualElement>("Profile"), Is.Null);
            Assert.That(kit.Env.Calls, Is.EqualTo(new[] { "lobby shown", "card" }), "the lobby and its player card come back");
        }

        // ---------------------------------------------------------------- this player's name card

        [Test]
        public void NameCard_Own_NameLevelXpIdSignatureSince_NoOutfit()
        {
            Profile["xp"] = 1234L;                          // level 3, 234 into it
            Profile["created"] = 1762300800L;               // 5 NOV 2025, 00:00 UTC
            Profile["bundle"] = "neon";
            social.Profile.Open();
            Assert.That(InCard<Label>("CardName").text, Is.EqualTo("NEO WOLF 7"));
            Assert.That(InCard<Label>("CardLevel").text, Is.EqualTo("LV 3"));
            Assert.That(InCard<Label>("CardXpText").text, Is.EqualTo("234 / 500 XP"));
            Assert.That(InCard<VisualElement>("CardXp"), Is.Not.Null, "the bar to the next level");
            Assert.That(InCard<Label>("CardId").text, Is.EqualTo("#" + Code(kit.Link.MyId)));
            Assert.That(InCard<Label>("CardSignature").text, Is.EqualTo("NO SIGNATURE YET"));
            Assert.That(InCard<Label>("CardOutfit"), Is.Null, "he stands beside it in what he wears (ProfileFigureTests)");
            Assert.That(InCard<Label>("CardSince").text, Is.EqualTo("PLAYING SINCE 5 NOV 2025"));
            Assert.That(TextIn(social.Profile.Card, "Other players see this name card, and your career unless you turn SHOW MY CAREER off."),
                Is.Not.Null, "what of it other players see: the settings' SHOW MY CAREER decides for the career");
            Assert.That(InCard<Label>("AvatarChange").text, Is.EqualTo("CHANGE"));
            Assert.That(UiLayout.GetMeta(InCard<VisualElement>("CardHead"), "banner"), Is.EqualTo("default"));
            var copy = InCard<UiButton>("CardCopy");
            Tap(copy, "COPY");
            Assert.That(kit.Env.Clip, Is.EqualTo(kit.Link.MyId), "COPY takes the whole id: a search finds a player by its start");
            Assert.That(copy.text, Is.EqualTo("COPIED"));
            Tap(InCard<UiButton>("CardEditName"), "the name's EDIT");
            Assert.That(kit.Env.Calls, Does.Contain("edit name"));
            Tap(InCard<UiButton>("CardAvatar"), "the picture");
            Assert.That(social.Profile.Tab, Is.EqualTo("namecard"), "the picture opens NAME CARD");
        }

        [Test]
        public void NameCard_FollowsTheProfile_NothingBuiltWhileItIsTheSame()
        {
            social.Profile.Open();
            Label name = InCard<Label>("CardName");
            social.Process(0.016);
            Assert.That(InCard<Label>("CardName"), Is.SameAs(name), "nothing is built again while the card is the same");
            Profile["name"] = "NEW NAME";                   // (the name editor, elsewhere)
            social.Process(0.016);
            Assert.That(InCard<Label>("CardName").text, Is.EqualTo("NEW NAME"));
            Profile["xp"] = 999L;
            social.Process(0.016);
            Assert.That(InCard<Label>("CardLevel").text, Is.EqualTo("LV 2"));
            Assert.That(InCard<Label>("CardXpText").text, Is.EqualTo("499 / 500 XP"));
            kit.Link.MyId = "";
            social.Process(0.016);
            Assert.That(InCard<Label>("CardId").text, Is.EqualTo("GETTING READY..."), "no key yet");
            Assert.That(InCard<UiButton>("CardCopy").Disabled, Is.True);
            kit.Link.MyId = Id("me");
            social.Process(0.016);
            Assert.That(InCard<Label>("CardId").text, Is.EqualTo("#" + Code(Id("me"))), "a new id shows at once");
        }

        [Test]
        public void Signature_EditedOnTheCard_CleanedCutOrRemoved()
        {
            social.Profile.Open();
            Tap(InCard<UiButton>("CardEditSignature"), "the signature's EDIT");
            var le = dialogs.Modal.Q<UiLineEdit>("SignatureEdit");
            Assert.That(le, Is.Not.Null);
            Assert.That(le.MaxLength, Is.EqualTo(GameState.SIGNATURE_MAX).And.EqualTo(30));
            Assert.That(le.PlaceholderText, Is.EqualTo("E.G. ONE MORE ROUND"));
            Assert.That(le.Text, Is.EqualTo(""));
            le.Text = "  josé rocks!! ";
            kit.Files.Files.Remove(GameState.PROFILE_PATH);
            Tap(dialogs.Modal.Q<UiButton>("SignatureOk"), "OK");
            Assert.That(Profile["signature"], Is.EqualTo("JOSE ROCKS"), "Game.clean_text: caps, accents folded, the rest dropped");
            Assert.That(dialogs.Modal, Is.Null);
            Assert.That(InCard<Label>("CardSignature").text, Is.EqualTo("“JOSE ROCKS”"));
            Assert.That(kit.Files.Files.ContainsKey(GameState.PROFILE_PATH), Is.True, "saved at once");
            Tap(InCard<UiButton>("CardEditSignature"), "EDIT again");
            le = dialogs.Modal.Q<UiLineEdit>("SignatureEdit");
            Assert.That(le.Text, Is.EqualTo("JOSE ROCKS"), "the editor starts from the signature");
            le.Text = "one more round and then one more after that";
            le.EmitTextSubmitted();                         // (the keyboard's ENTER)
            Assert.That(Profile["signature"], Is.EqualTo("ONE MORE ROUND AND THEN ONE MO"), "SIGNATURE_MAX characters at most");
            Tap(InCard<UiButton>("CardEditSignature"), "EDIT, then CANCEL");
            dialogs.Modal.Q<UiLineEdit>("SignatureEdit").Text = "XYZ";
            Tap(ModalButton("CANCEL"), "CANCEL");
            Assert.That(Profile["signature"], Is.EqualTo("ONE MORE ROUND AND THEN ONE MO"), "CANCEL keeps it");
            Tap(InCard<UiButton>("CardEditSignature"), "EDIT, emptied");
            dialogs.Modal.Q<UiLineEdit>("SignatureEdit").Text = "";
            Tap(dialogs.Modal.Q<UiButton>("SignatureOk"), "OK");
            Assert.That(Profile["signature"], Is.EqualTo(""), "empty removes it");
            Assert.That(InCard<Label>("CardSignature").text, Is.EqualTo("NO SIGNATURE YET"));
        }

        // ---------------------------------------------------------------- CAREER

        [Test]
        public void Career_TotalsAndRates_AsGodotShowsThem_ThenByMode()
        {
            Profile["matches"] = 10L;
            Profile["wins"] = 4L;
            Profile["kills"] = 25L;
            Profile["deaths"] = 10L;
            Profile["headshots"] = 10L;
            Profile["hits"] = 50L;
            Profile["shots"] = 200L;
            Profile["damage"] = 2505L;
            Profile["time_played"] = 3720L;
            Profile["rounds_won"] = 30L;
            Profile["rounds_lost"] = 20L;
            var lone = (GDict)((GDict)Profile["modes"])["lonewolf"];
            lone["matches"] = 6L;
            lone["wins"] = 3L;
            lone["kills"] = 15L;
            social.Profile.Open("career");
            var want = new Dictionary<string, string>
            {
                ["matches"] = "10", ["wins"] = "4", ["win_rate"] = "40.0%", ["time_played"] = "1H 02M", ["kills"] = "25", ["deaths"] = "10",
                ["kd"] = "2.50", ["accuracy"] = "25.0%", ["headshots"] = "10", ["headshot_rate"] = "20.0%", ["damage"] = "2,505",
                ["avg_damage"] = "251", ["rounds_won"] = "30", ["rounds_lost"] = "20",
            };
            foreach (var kv in want)
                Assert.That(Find<Label>("Career_" + kv.Key).text, Is.EqualTo(kv.Value), kv.Key);
            foreach (string k in new[] { "kd", "win_rate", "kills" })
                Assert.That(Find<Label>("Career_" + k).style.color.value, Is.EqualTo(UiKit.TEXT), k + ": every number in cream");
            Assert.That(Named(social.Profile.List, "CareerMode_"),
                Is.EqualTo(new[] { "CareerMode_training", "CareerMode_lonewolf", "CareerMode_duo", "CareerMode_squad", "CareerMode_bay" }));
            var plate = Find<UiPanel>("CareerMode_lonewolf");
            Assert.That(plate.Query<Label>().First().text, Is.EqualTo("LONE WOLF"));
            Assert.That(plate.Q<Label>("Matches").text + " " + plate.Q<Label>("Wins").text + " " + plate.Q<Label>("Kills").text, Is.EqualTo("6 3 15"));
            Assert.That(Find<UiPanel>("CareerMode_squad").Query<Label>().First().text, Is.EqualTo("LONE WOLF SQUAD"));
            Assert.That(Find<UiPanel>("CareerMode_squad").Q<Label>("Matches").text, Is.EqualTo("0"));
            Assert.That(Find<UiPanel>("CareerMode_bay").Query<Label>().First().text, Is.EqualTo("MONSOON BAY"));
        }

        /// Under the level: the next frame it brings; none after the last one, and none where the frames do not show.
        [TestCase(1, "NEXT FRAME: ROPE AT LV 2")]
        [TestCase(4, "NEXT FRAME: TIN AT LV 5")]
        [TestCase(5, "NEXT FRAME: BRASS AT LV 10")]
        [TestCase(49, "NEXT FRAME: RIVER GOLD AT LV 50")]
        [TestCase(50, null)]
        [TestCase(99, null)]
        public void Card_NamesTheNextFrame(int level, string said)
        {
            Profile["xp"] = 500L * (level - 1);
            social.Profile.Open("career");
            Assert.That(InCard<Label>("CardNextFrame"), Is.Null, "only the app has frames");
            social.Profile.Close();
            LobbyHooks.LevelFrames = true;
            social.Profile.Open("career");
            Assert.That(InCard<Label>("CardNextFrame")?.text, Is.EqualTo(said));
        }

        [Test]
        public void NameCard_TheEightFramesInOneRow_HisInColourTheOthersPale()
        {
            LobbyHooks.LevelFrames = true;
            Profile["xp"] = 500L * 11;                             // level 12
            social.Profile.Open("namecard");
            Assert.That(Named(social.Profile.List, "Frame_"), Is.EqualTo(LevelFrames.LEVELS.Select(n => "Frame_" + n)));
            foreach (int n in LevelFrames.LEVELS)
            {
                VisualElement cell = root.Q("Frame_" + n);
                Assert.That(cell.Q("FramePicture").style.opacity.value, Is.EqualTo(n <= 12 ? 1f : 0.45f), "level " + n);
                Assert.That(cell.Q<Label>("FrameLevel").text, Is.EqualTo("LV " + n));
            }
            VisualElement row = root.Q("Frames");
            float wide = row.Children().Sum(c => c.style.width.value.value + c.style.marginRight.value.value);
            Assert.That(wide, Is.InRange(500f, 590f), "one row in the narrowest list");
        }

        /// A match on the big map has no rounds: its row says the place, and who put him out.
        [Test]
        public void History_OnTheBigMap_ThePlaceInPlaceOfTheRounds()
        {
            GDict Bay(string result, long place, string enemy)
            {
                GDict m = Match(result, GameState.BAY_MODE, enemy, "", 0, 0, Now - 120, 4, 320, 1);
                m["place"] = place;
                m["men"] = 20L;
                return m;
            }
            Profile["history"] = new List<object> { Bay("lost", 4, "RHINO"), Bay("won", 1, "") };
            social.Profile.Open("history");
            string Row(int i) => string.Join(" / ", new[] { "Result", "Score", "Enemy", "When" }.Select(n => root.Q("HistoryRow_" + i).Q<Label>(n).text));
            Assert.That(Row(0), Is.EqualTo("OUT / #4 OF 20 / OUT BY  RHINO / MONSOON BAY  ·  2 MIN AGO"));
            Assert.That(Row(1), Is.EqualTo("VICTORY / #1 OF 20 / LAST ONE DRY / MONSOON BAY  ·  2 MIN AGO"));
            Assert.That(root.Q("HistoryRow_0"), Is.InstanceOf<UiPanel>(), "nobody's card to open");
        }

        [Test]
        public void Career_ANewProfile_ZerosAndDashes()
        {
            social.Profile.Open("career");
            Assert.That(Find<Label>("Career_matches").text, Is.EqualTo("0"));
            foreach (string k in new[] { "win_rate", "kd", "accuracy", "headshot_rate", "avg_damage" })
            {
                Assert.That(Find<Label>("Career_" + k).text, Is.EqualTo("-"), k + ": nothing to divide by");
                Assert.That(Find<Label>("Career_" + k).style.color.value, Is.EqualTo(UiKit.TEXT_DIM), k + " dim");
            }
            Assert.That(Find<Label>("Career_time_played").text, Is.EqualTo("0M"));
        }

        /// CAREER opens with MATCHES, WINS and K/D in large numbers across the words' width; the other eleven values are rows under
        /// them, the word on the left and the number on the right. Laid out once, as on the page's first frame, with a long career.
        [Test]
        public void Career_ThreeBigNumbersThenElevenRows([Values(1280, 1600)] int wide)
        {
            foreach (var kv in new Dictionary<string, long> { ["matches"] = 12345L, ["wins"] = 6789L, ["kills"] = 123456L, ["deaths"] = 1000L,
                ["damage"] = 12345678L, ["time_played"] = 3600L * 1234, ["shots"] = 999999L, ["hits"] = 333333L })
                Profile[kv.Key] = kv.Value;
            kit.Env.Env.ViewportWidth = () => wide;
            using var window = new GodotWindow(kit.Fonts, wide, 720);
            window.Show(root);
            social.Profile.Open("career");
            window.LayOut();
            float width = social.Profile.List.layout.width;
            var big = root.Q("CareerBig");
            Assert.That(big.Children().Select(p => p.Q<Label>().text), Is.EqualTo(new[] { "12,345", "6,789", "123.46" }));
            foreach (VisualElement plate in big.Children())
            {
                Assert.That(plate.layout.width, Is.EqualTo((width - 16f) / 3f).Within(1.5f), plate.name);
                var texts = plate.Query<Label>().ToList();
                Assert.That(texts[0].resolvedStyle.fontSize, Is.GreaterThanOrEqualTo(36f), texts[0].text);
                Assert.That(texts[1].worldBound.center.y, Is.GreaterThan(texts[0].worldBound.center.y + 20f), texts[1].text + " under it");
                Fits(texts, plate);
            }
            var rows = root.Q("Career");
            Assert.That(rows.childCount, Is.EqualTo(11));
            foreach (VisualElement row in rows.Children())
            {
                Assert.That((row.layout.width, row.layout.height), Is.EqualTo((width, 40f)), row.name);
                var texts = row.Query<Label>().ToList();
                Assert.That(texts[0].worldBound.xMin, Is.EqualTo(row.worldBound.xMin + 10f).Within(1f), texts[0].text);
                Assert.That(texts[1].worldBound.xMax, Is.EqualTo(row.worldBound.xMax - 10f).Within(1f), texts[1].text);
                Fits(texts, row);
            }
            // BY MODE: each counter under its word
            var words = root.Q("ModeHead").Query<Label>().ToList().Skip(1).ToList();
            Assert.That(words.Select(l => l.text), Is.EqualTo(new[] { "MATCHES", "WINS", "KILLS" }));
            var lone = root.Q("CareerMode_lonewolf");
            foreach (var (label, node) in words.Zip(new[] { "Matches", "Wins", "Kills" }, (a, b) => (a, b)))
                Assert.That(lone.Q(node).worldBound.center.x, Is.EqualTo(label.worldBound.center.x).Within(1f), node);
        }

        // Every word whole and inside `within`, none over another, and none under 17 units.
        static void Fits(List<Label> texts, VisualElement within)
        {
            for (int i = 0; i < texts.Count; i++)
            {
                Label l = texts[i];
                Assert.That(l.resolvedStyle.fontSize, Is.GreaterThanOrEqualTo(17f), l.text);
                Vector2 need = l.MeasureTextSize(l.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
                Assert.That(l.layout.width, Is.GreaterThanOrEqualTo(need.x - 1f), l.text + " is whole");
                Assert.That(l.worldBound.xMin >= within.worldBound.xMin - 1f && l.worldBound.xMax <= within.worldBound.xMax + 1f, Is.True, l.text + " inside " + within.name);
                for (int j = i + 1; j < texts.Count; j++)
                    Assert.That(l.worldBound.Overlaps(texts[j].worldBound), Is.False, l.text + " and " + texts[j].text);
            }
        }

        // ---------------------------------------------------------------- HISTORY

        [Test]
        public void History_Rows_ResultScoreWhoWhen_APlayersRowOpensTheirCard()
        {
            string y = Id("player-y"), z = Id("player-z");
            var left = Match("won", "lonewolf", "ZED", z, 0, 2, Now - 90000);
            left["left_by_them"] = true;
            left["local"] = true;
            var squad = Match("draw", "lonewolf", "PLAYER", "", 3, 3, Now - 30);
            squad["size"] = 4L;
            squad["with"] = "MATE";
            Profile["history"] = new List<object>
            {
                Match("won", "lonewolf", "YURI", y, 5, 3, Now - 120, 7, 1250, 2),
                Match("lost", "training", "BOT", "", 2, 5, Now - 7200, 3, 400, 0),
                left,
                squad,
            };
            social.Profile.Open("history");
            Assert.That(TextIn(social.Profile.List, "LAST MATCHES"), Is.Not.Null);
            Assert.That(TextIn(social.Profile.List, "NEWEST FIRST  ·  THE LAST 20"), Is.Not.Null);
            var won = Find<UiButton>("HistoryRow_0");
            Assert.That(won, Is.Not.Null, "a match against another player is a button (their card)");
            Assert.That(won.Q<Label>("Result").text, Is.EqualTo("VICTORY"));
            Assert.That(won.Q<Label>("Result").style.color.value, Is.EqualTo(UiKit.GOLD));
            Assert.That(won.Q<Label>("Score").text, Is.EqualTo("5 - 3"));
            Assert.That(won.Q<Label>("Enemy").text, Is.EqualTo("VS  YURI"));
            Assert.That(won.Q<Label>("When").text, Is.EqualTo("LONE WOLF  ·  2 MIN AGO"));
            Assert.That(won.Q<Label>("Kills").text + " " + won.Q<Label>("Damage").text + " " + won.Q<Label>("Headshots").text, Is.EqualTo("7 1,250 2"));
            var bot = root.Q<VisualElement>("HistoryRow_1");
            Assert.That(bot, Is.InstanceOf<UiPanel>(), "against the bot: a plain plate");
            Assert.That(bot.Q<Label>("Result").text, Is.EqualTo("DEFEAT"));
            Assert.That(bot.Q<Label>("When").text, Is.EqualTo("TRAINING GROUND  ·  2 H AGO"));
            var gone = Find<UiButton>("HistoryRow_2");
            Assert.That(gone.Q<Label>("OpponentLeft").text, Is.EqualTo("OPPONENT LEFT"), "no rounds that would read as a loss");
            Assert.That(gone.Q<Label>("Score"), Is.Null);
            Assert.That(gone.Q<Label>("When").text, Is.EqualTo("LONE WOLF · LOCAL  ·  1 DAY AGO"));
            var team = root.Q<VisualElement>("HistoryRow_3");
            Assert.That(team.Q<Label>("Result").text, Is.EqualTo("DRAW"));
            Assert.That(team.Q<Label>("Enemy").text, Is.EqualTo("SQUAD · WITH MATE"));
            Tap(won, "YURI's row");
            Assert.That(social.Profile.PlayerBox, Is.Not.Null);
            Assert.That(social.Profile.PlayerId, Is.EqualTo(y));
            Assert.That(InPlayer<Label>("CardName").text, Is.EqualTo("YURI"), "the name HISTORY knows them by");
        }

        [Test]
        public void History_None_ThePlate()
        {
            social.Profile.Open("history");
            var plate = Find<UiPanel>("HistoryEmpty");
            Assert.That(plate, Is.Not.Null);
            Assert.That(TextIn(plate, "NO MATCHES YET"), Is.Not.Null);
            Assert.That(Named(social.Profile.List, "HistoryRow_"), Is.Empty);
        }

        // ---------------------------------------------------------------- NAME CARD

        [Test]
        public void NameCardTab_BannersAndPictures_PickedAndSavedAtOnce()
        {
            social.Profile.Open("namecard");
            Assert.That(Find<VisualElement>("Banners").childCount, Is.EqualTo(GameState.BANNERS.Count).And.EqualTo(12));
            Assert.That(Find<UiButton>("Banner_default").Q<Label>("BannerName").text, Is.EqualTo("EMBER RIDGE"));
            Assert.That(Find<UiButton>("Banner_night_alpha").Q<Label>("BannerName").text, Is.EqualTo("NIGHT ALPHA"));
            Assert.That(Find<VisualElement>("Avatars").childCount, Is.EqualTo(kit.Game.AvatarIds().Count));
            Assert.That(Find<UiButton>("Avatar_emblem").Q<Label>("AvatarName").text, Is.EqualTo("EMBLEM"));
            Assert.That(Find<UiButton>("Avatar_emblem").Q<Label>("AvatarName").style.color.value, Is.EqualTo(UiKit.TEXT), "the picked one");
            Assert.That(Find<UiButton>("Avatar_howler").Q<Label>("AvatarName").style.color.value, Is.EqualTo(UiKit.TEXT_DIM));
            kit.Env.Calls.Clear();
            kit.Files.Files.Remove(GameState.PROFILE_PATH);
            Tap("Banner_hive");
            Assert.That(Profile["banner"], Is.EqualTo("hive"));
            Assert.That(kit.Files.Files.ContainsKey(GameState.PROFILE_PATH), Is.True, "saved at once");
            Assert.That(kit.Env.Calls, Does.Contain("card"), "the lobby's player card follows");
            Assert.That(UiLayout.GetMeta(InCard<VisualElement>("CardHead"), "banner"), Is.EqualTo("hive"), "the name card follows");
            Tap("Avatar_howler");
            Assert.That(Profile["avatar"], Is.EqualTo("howler"));
            Assert.That(Find<UiButton>("Avatar_howler").Q<Label>("AvatarName").style.color.value, Is.EqualTo(UiKit.TEXT));
            Assert.That(Find<UiButton>("Avatar_emblem").Q<Label>("AvatarName").style.color.value, Is.EqualTo(UiKit.TEXT_DIM));
            Assert.That(UiLayout.GetMeta(InCard<VisualElement>("CardAvatar"), "avatar"), Is.EqualTo("howler"));
        }

        // ---------------------------------------------------------------- BLOCKED

        [Test]
        public void Blocked_NewestFirst_UnblockAskedFirst_FollowsBlocksMadeElsewhere()
        {
            string a = Id("anna"), b = Id("bob"), c = Id("carl");
            kit.Game.Block(a, "ANNA");
            kit.Game.Block(b, "BOB");
            social.Profile.Open("blocked");
            Assert.That(TextIn(social.Profile.List, "BLOCKED PLAYERS"), Is.Not.Null);
            Assert.That(TextIn(social.Profile.List, "2 OF 200"), Is.Not.Null);
            Assert.That(TextIn(social.Profile.List, SocialTexts.BLOCKED_NOTE), Is.Not.Null);
            Assert.That(Named(social.Profile.List, "BlockedRow_"), Is.EqualTo(new[] { "BlockedRow_" + Code(b), "BlockedRow_" + Code(a) }),
                "the latest block first");
            Assert.That(Find<UiButton>("Player_" + Code(a)).text, Is.EqualTo("ANNA  #" + Code(a)), "the name kept with the block");
            Tap("Unblock_" + Code(a));
            Assert.That(dialogs.Modal.Q<Label>("ConfirmText").text, Is.EqualTo(SocialTexts.UnblockQuestion("ANNA  #" + Code(a))));
            Tap(dialogs.Modal.Q<UiButton>("ConfirmCancel"), "CANCEL");
            Assert.That(kit.Game.IsBlocked(a), Is.True, "CANCEL keeps the block");
            Tap("Unblock_" + Code(a));
            Tap(dialogs.Modal.Q<UiButton>("ConfirmOk"), "UNBLOCK");
            Assert.That(kit.Game.IsBlocked(a), Is.False);
            Assert.That(Named(social.Profile.List, "BlockedRow_"), Is.EqualTo(new[] { "BlockedRow_" + Code(b) }));
            kit.Game.Block(c, "CARL");                      // (a player card, elsewhere)
            social.Process(0.6);
            Assert.That(Named(social.Profile.List, "BlockedRow_"), Is.EqualTo(new[] { "BlockedRow_" + Code(c), "BlockedRow_" + Code(b) }),
                "BLOCKED follows a block made elsewhere");
            Tap("Player_" + Code(c));
            Assert.That(social.Profile.PlayerId, Is.EqualTo(c), "a tap on a blocked player opens their card");
        }

        [Test]
        public void Blocked_None_ThePlate()
        {
            social.Profile.Open("blocked");
            Assert.That(TextIn(social.Profile.List, "0 OF 200"), Is.Not.Null);
            var plate = Find<UiPanel>("BlockedEmpty");
            Assert.That(TextIn(plate, SocialTexts.NO_BLOCKED), Is.Not.Null);
            Assert.That(TextIn(plate, SocialTexts.NO_BLOCKED_TEXT), Is.Not.Null);
        }

        [Test]
        public void Muted_TheSecondPartOfBlocked_NewestFirst_UnmuteAtOnce_FollowsMutesMadeElsewhere()
        {
            NetVoice.ResetForTests();
            string a = Id("anna"), b = Id("bob"), c = Id("carl");
            kit.Game.Block(a, "ANNA");
            social.Profile.Open("blocked");
            Assert.That(TextIn(social.Profile.List, "MUTED PLAYERS"), Is.Not.Null);
            Assert.That(TextIn(social.Profile.List, SocialTexts.MUTED_NOTE), Is.Not.Null);
            var plate = Find<UiPanel>("MutedEmpty");
            Assert.That(TextIn(plate, SocialTexts.NO_MUTED), Is.Not.Null, "nobody yet: how to");
            Assert.That(TextIn(plate, SocialTexts.NO_MUTED_TEXT), Is.Not.Null);
            kit.Game.Mute(b, "BOB");
            kit.Game.Mute(c, "CARL");                       // (a MUTE button, elsewhere)
            social.Process(0.6);
            Assert.That(TextIn(social.Profile.List, "2 OF 200"), Is.Not.Null);
            Assert.That(Find<UiPanel>("MutedEmpty"), Is.Null);
            Assert.That(Named(social.Profile.List, "MutedRow_"), Is.EqualTo(new[] { "MutedRow_" + Code(c), "MutedRow_" + Code(b) }), "the latest first");
            Assert.That(Named(social.Profile.List, "BlockedRow_"), Is.EqualTo(new[] { "BlockedRow_" + Code(a) }), "the blocked ones are not among them");
            Assert.That(Find<UiButton>("Player_" + Code(b)).text, Is.EqualTo("BOB  #" + Code(b)), "the name kept with the mute");
            Assert.That(Find<UiButton>("Unmute_" + Code(b)).text, Is.EqualTo("UNMUTE"));
            Tap("Unmute_" + Code(b));
            Assert.That(NetVoice.IsMuted(b, kit.Game), Is.False, "at once: nothing to ask");
            Assert.That(NetVoice.IsMuted(c, kit.Game), Is.True);
            Assert.That(Named(social.Profile.List, "MutedRow_"), Is.EqualTo(new[] { "MutedRow_" + Code(c) }));
            Tap("Player_" + Code(c));
            Assert.That(social.Profile.PlayerId, Is.EqualTo(c), "a tap on a muted player opens their card");
        }

        [Test]
        public void TheCardsAreListenedTo_WhileBlockedOrACardFromProfileShows()
        {
            string y = Id("player-y");
            kit.Link.Card(y, "YURI", Now - 300);
            social.Profile.Open("career");
            social.Process(0.016);
            Assert.That(Count("start profile"), Is.EqualTo(0), "CAREER needs no player cards");
            social.Profile.ShowTab("blocked");
            social.Process(0.016);
            Assert.That(Count("start profile"), Is.EqualTo(1));
            social.Profile.ShowTab("history");
            social.Process(0.016);
            Assert.That(Count("stop profile"), Is.EqualTo(1));
            social.Profile.OpenPlayer(y);
            social.Process(0.016);
            Assert.That(Count("start profile"), Is.EqualTo(2), "a card opened from PROFILE follows the player's card");
            dialogs.Back();
            social.Process(0.016);
            Assert.That(Count("stop profile"), Is.EqualTo(2));
            Tap("ProfileClose");
            social.Process(0.016);
            Assert.That(Count("start profile") + Count("stop profile"), Is.EqualTo(4), "nothing more once it is off");
        }

        /// A card opened over the lobby (the social panel, no PROFILE there) or from a room asks for the player's card as well.
        [TestCase("")]
        [TestCase("room")]
        public void ACardOpenedWithoutProfileIsListenedToAsWell(string from)
        {
            string y = Id("player-y");
            social.Profile.OpenPlayer(y, from);
            Assert.That(social.Profile.Layer, Is.Null);
            social.Process(0.016);
            Assert.That(Count("start profile"), Is.EqualTo(1));
            kit.Link.Card(y, "YURI", Now - 300, 7);
            social.Process(0.6);
            Assert.That(InPlayer<Label>("CardLevel").text, Is.EqualTo("LV 7"), "it came: the open card shows it");
            dialogs.CloseModal();
            social.Process(0.016);
            Assert.That(Count("stop profile"), Is.EqualTo(1));
        }

        /// BLOCKED on the FRIENDS page while PROFILE is open beneath it: the page makes room for PROFILE's BLOCKED tab.
        [Test]
        public void BlockedOnFriendsOverAnOpenProfileShowsIt()
        {
            social.Profile.Open("history");
            social.Friends.Open("online");
            Assert.That(dialogs.Modal, Is.Not.Null);
            Tap("FriendsBlocked");
            Assert.That(dialogs.Modal, Is.Null, "the FRIENDS page is gone");
            Assert.That(social.Profile.Tab, Is.EqualTo("blocked"));
        }

        // ---------------------------------------------------------------- another player's card

        [Test]
        public void PlayerCard_AFriendOnline_Chat_Duel()
        {
            string f = Id("friend-f");
            kit.Link.Online(f, "FINN");
            kit.Link.Card(f, "FINN", Now - 50, 7);
            kit.Game.AddFriend(f, "FINN");
            social.Profile.OpenPlayer(f, "friends");
            Assert.That(dialogs.Modal, Is.Not.Null);
            Assert.That(TextIn(dialogs.Modal, "PLAYER CARD"), Is.Not.Null, "the popup's title");
            Assert.That(InPlayer<Label>("CardName").text, Is.EqualTo("FINN"));
            Assert.That(InPlayer<Label>("CardLevel").text, Is.EqualTo("LV 7"));
            Assert.That(UiLayout.GetMeta(InPlayer<VisualElement>("CardHead"), "banner"), Is.EqualTo("hive"), "their banner");
            Assert.That(UiLayout.GetMeta(InPlayer<VisualElement>("CardAvatar"), "avatar"), Is.EqualTo("howler"), "their picture");
            Assert.That(InPlayer<Label>("PlayerStatus").text, Is.EqualTo("ONLINE NOW"));
            Assert.That(InPlayer<Label>("PlayerStatus").style.color.value, Is.EqualTo(SocialTexts.ONLINE_GREEN));
            Assert.That(InPlayer<UiPanel>("Chip_FRIEND"), Is.Not.Null);
            Assert.That(InPlayer<UiPanel>("Chip_BLOCKED"), Is.Null);
            Assert.That(InPlayer<Label>("PlayerId").text, Is.EqualTo("#" + Code(f)));
            Assert.That(InPlayer<VisualElement>("PlayerOutfit").tooltip, Is.EqualTo("ROOKIE"));
            Assert.That(InPlayer<Label>("PlayerSignature").text, Is.EqualTo("“SEE YOU”"));
            Assert.That(InPlayer<UiButton>("PlayerFriend").text, Is.EqualTo("REMOVE FRIEND"));
            Tap(InPlayer<UiButton>("PlayerCopy"), "COPY");
            Assert.That(kit.Env.Clip, Is.EqualTo(f), "their whole id");
            Assert.That(InPlayer<UiButton>("FriendChat").text, Is.EqualTo("CHAT"));
            Tap(InPlayer<UiButton>("FriendChat"), "CHAT");
            Assert.That(kit.Env.Calls, Does.Contain("chat FINN card:friends"), "the chat goes back to this card");
            kit.Link.UnreadBy[f] = 3;
            social.Profile.OpenPlayer(f, "friends");
            Assert.That(InPlayer<UiButton>("FriendChat").text, Is.EqualTo("CHAT 3"), "the unread count");
            var duel = InPlayer<UiButton>("PlayerDuel");
            Assert.That(duel.text, Is.EqualTo("DUEL 1 VS 1"));
            Tap(duel, "DUEL 1 VS 1");
            Assert.That(kit.Link.Invites, Is.EqualTo(new[] { f }));
            Assert.That(social.Friends.List, Is.Not.Null, "back to the FRIENDS window, which shows the challenge waiting");
            Assert.That(social.Friends.StatusLine.text, Is.EqualTo("WAITING FOR FINN TO ACCEPT..."));
            social.Profile.OpenPlayer(f, "friends");
            Assert.That(InPlayer<UiButton>("PlayerDuel").text, Is.EqualTo("CANCEL CHALLENGE"));
        }

        [Test]
        public void PlayerCard_RemoveFriend_AskedFirst_BackToTheCard()
        {
            string f = Id("friend-f");
            kit.Link.Card(f, "FINN", Now - 50);
            kit.Game.AddFriend(f, "FINN");
            social.Profile.OpenPlayer(f, "friends");
            Tap(InPlayer<UiButton>("PlayerFriend"), "REMOVE FRIEND");
            Assert.That(dialogs.Modal.Q<Label>("ConfirmText").text, Is.EqualTo(SocialTexts.RemoveQuestion("FINN")));
            Tap(dialogs.Modal.Q<UiButton>("ConfirmCancel"), "CANCEL");
            Assert.That(kit.Game.IsFriend(f), Is.True);
            Assert.That(social.Profile.PlayerBox, Is.Not.Null, "CANCEL: back to the card");
            Tap(InPlayer<UiButton>("PlayerFriend"), "REMOVE FRIEND");
            Tap(dialogs.Modal.Q<UiButton>("ConfirmOk"), "REMOVE");
            Assert.That(kit.Game.IsFriend(f), Is.False);
            Assert.That(InPlayer<UiPanel>("Chip_FRIEND"), Is.Null);
            Assert.That(InPlayer<UiButton>("PlayerFriend").text, Is.EqualTo("ADD FRIEND"));
            Assert.That(InPlayer<UiButton>("FriendChat"), Is.Null, "CHAT is for friends");
        }

        /// <summary>SEND COINS on a friend's card (not in Godot): there only while the server has gifts on; the server's amounts, the tapped
        /// one asked once more, the same gift again after no answer, and back on the card.</summary>
        [Test]
        public void PlayerCard_SendCoins_OnlyWhileTheServerHasGiftsOn_AskedFirst_OneGift()
        {
            string f = Id("friend-f");
            kit.Link.Card(f, "FINN", Now - 50);
            kit.Game.AddFriend(f, "FINN");
            social.Profile.OpenPlayer(f, "friends");
            Assert.That(InPlayer<UiButton>("PlayerGift"), Is.Null, "no server: no gifts");
            string urlWas = System.Environment.GetEnvironmentVariable("LW_SERVER_URL");
            System.Environment.SetEnvironmentVariable("LW_SERVER_URL", "http://127.0.0.1:47851");
            try
            {
                var http = new PathHttp();
                var api = new Server.ServerApi(http, kit.Clock, kit.Files, null, kit.Log) { Cloud = new MoneyPhone() };
                Services.Register(api);
                void Gifts(bool on, bool money = true) => api.SetCfg(Server.ServerApi.CleanCfg(new GDict
                {
                    ["features"] = new GDict { ["gift"] = on, ["buy"] = money, ["paid"] = money }, ["gift_amounts"] = new List<object> { 1L, 5L, 10L },
                }));
                social.Profile.OpenPlayer(f, "friends");
                Assert.That(InPlayer<UiButton>("PlayerGift"), Is.Null, "the server has not said anything yet");
                Gifts(false);
                social.Profile.OpenPlayer(f, "friends");
                Assert.That(InPlayer<UiButton>("PlayerGift"), Is.Null, "switched off");
                Gifts(true, false);
                social.Profile.OpenPlayer(f, "friends");
                Assert.That(InPlayer<UiButton>("PlayerGift"), Is.Null, "the money is off");
                Gifts(true);
                void Send5()
                {
                    http.Answer("/v1/gift/limits", 200, new GDict { ["ok"] = true, ["sendable"] = 7L, ["left"] = 50L, ["why"] = "", ["until"] = 0L });
                    Tap(InPlayer<UiButton>("PlayerGift"), "SEND COINS");
                    Assert.That(dialogs.Modal.Q<Label>("GiftTo").text, Is.EqualTo("TO FINN"));
                    Assert.That(dialogs.Modal.Q<Label>("GiftNote").text, Is.EqualTo("YOU CAN SEND 7 COINS NOW. ONLY COINS YOU ADDED CAN BE SENT."));
                    Assert.That(dialogs.Modal.Q<UiButton>("Gift_1").text, Is.EqualTo("1 COIN"));
                    Assert.That(dialogs.Modal.Q<UiButton>("Gift_10").Disabled, Is.True, "more than can go now");
                    Tap(dialogs.Modal.Q<UiButton>("Gift_5"), "5 COINS");
                    Assert.That(dialogs.Modal.Q<Label>("ConfirmText").text, Is.EqualTo("SEND 5 COINS TO FINN? SENT COINS DO NOT COME BACK."));
                    Tap(dialogs.Modal.Q<UiButton>("ConfirmOk"), "SEND");
                }
                social.Profile.OpenPlayer(f, "friends");
                Send5();
                Assert.That(http.Times("/v1/gift"), Is.EqualTo(1), "(no answer to it)");
                Assert.That(dialogs.Modal.Q<Label>("GiftNote").text, Is.EqualTo(Server.CoinsTexts.GIFT_AGAIN));
                Tap(dialogs.Modal.Q<UiButton>("GiftOk"), "OK");
                Assert.That(InPlayer<UiButton>("PlayerGift"), Is.Not.Null, "back on the card");
                http.Answer("/v1/gift", 200, new GDict { ["ok"] = true, ["coins"] = 2L, ["win_coins"] = 0L, ["gift"] = new GDict { ["to"] = f, ["name"] = "FINN", ["amount"] = 5L } });
                Send5();
                Assert.That(dialogs.Modal.Q<Label>("GiftNote").text, Is.EqualTo("5 COINS SENT TO FINN."));
                Assert.That(api.Coins, Is.EqualTo(2), "the wallet as the answer says it");
                Assert.That(http.Times("/v1/gift"), Is.EqualTo(2));
                Assert.That(http.Body("/v1/gift", 1), Is.EqualTo(http.Body("/v1/gift", 0)), "the same gift, with its own ID: the server makes it once");
                kit.Game.Block(f, "FINN");
                social.Profile.OpenPlayer(f, "friends");
                Assert.That(InPlayer<UiButton>("PlayerGift"), Is.Null, "none to a blocked player");
            }
            finally
            {
                System.Environment.SetEnvironmentVariable("LW_SERVER_URL", urlWas);
            }
        }

        [Test]
        public void PlayerCard_AStrangerOffline_AddFriend_RequestSent_OrWhyNot()
        {
            string y = Id("player-y"), z = Id("player-z");
            kit.Link.Card(y, "YURI", Now - 300);
            social.Profile.OpenPlayer(y, "online");
            Assert.That(InPlayer<Label>("PlayerStatus").text, Is.EqualTo("LAST SEEN 5 MIN AGO"));
            Assert.That(InPlayer<Label>("PlayerStatus").style.color.value, Is.EqualTo(UiKit.TEXT));
            Assert.That(InPlayer<UiButton>("PlayerDuel"), Is.Null, "no duel with a player who is offline");
            Assert.That(InPlayer<UiButton>("FriendChat"), Is.Null);
            Tap(InPlayer<UiButton>("PlayerFriend"), "ADD FRIEND");
            Assert.That(kit.Link.Requested, Is.EqualTo(new[] { y }));
            Assert.That(InPlayer<UiButton>("PlayerFriend").text, Is.EqualTo("REQUEST SENT"));
            Assert.That(InPlayer<UiButton>("PlayerFriend").Disabled, Is.True);
            Assert.That(InPlayer<Label>("PlayerNote"), Is.Null);
            kit.Link.Card(z, "ZED", Now - 300);
            kit.Link.Status = "offline";
            social.Profile.OpenPlayer(z, "online");
            Tap(InPlayer<UiButton>("PlayerFriend"), "ADD FRIEND offline");
            Assert.That(InPlayer<Label>("PlayerNote").text, Is.EqualTo(SocialProfile.ADD_FAILED));
            Assert.That(InPlayer<UiButton>("PlayerFriend").text, Is.EqualTo("ADD FRIEND"));
        }

        [Test]
        public void PlayerCard_NothingSeen_PlayerOffline_OrTheNameHistoryKnows()
        {
            string u = Id("unknown-u");
            social.Profile.OpenPlayer(u);
            Assert.That(InPlayer<Label>("CardName").text, Is.EqualTo("PLAYER"));
            Assert.That(InPlayer<Label>("CardLevel"), Is.Null, "no level without a card (0: unknown)");
            Assert.That(InPlayer<Label>("PlayerStatus").text, Is.EqualTo("OFFLINE"));
            Assert.That(InPlayer<Label>("PlayerSignature").text, Is.EqualTo("NO NAME CARD SEEN YET"));
            Assert.That(InPlayer<VisualElement>("PlayerOutfit"), Is.Null, "the outfit only when this phone has seen it");
            Assert.That(InPlayer<VisualElement>("PlayerCareer"), Is.Null);
            Profile["history"] = new List<object> { Match("won", "lonewolf", "UMA", u, 5, 1, Now - 60) };
            social.Profile.OpenPlayer(u);
            Assert.That(InPlayer<Label>("CardName").text, Is.EqualTo("UMA"));
            social.Profile.OpenPlayer("not an id");
            Assert.That(social.Profile.PlayerId, Is.EqualTo(u), "only a player id opens a card");
        }

        [Test]
        public void PlayerCard_Career_AsTheirShowMyCareerLeavesIt()
        {
            string a = Id("anna"), b = Id("bob"), c = Id("carl");
            kit.Link.Card(a, "ANNA", Now, 12, new GDict { ["matches"] = 40L, ["wins"] = 25L, ["kills"] = 120L, ["kd"] = 315L, ["hs"] = 27L });
            kit.Link.Card(b, "BOB", Now, 5, new GDict());
            kit.Link.Card(c, "CARL", Now, 5, new GDict { ["matches"] = 1L }, 2);
            social.Profile.OpenPlayer(a);
            var values = new List<string>();
            for (int i = 0; i < 6; i++)
                values.Add(InPlayer<Label>("PlayerCareer_" + i).text);
            Assert.That(values, Is.EqualTo(new[] { "40", "25", "120", "3.15", "27%", "12" }));
            Assert.That(InPlayer<Label>("PlayerCareer_3").style.color.value, Is.EqualTo(UiKit.TEXT), "every number in cream");
            Assert.That(TextIn(social.Profile.PlayerBox, "HEADSHOTS"), Is.Not.Null, "(the share of them, 27%; six columns have no room for more words that can be read)");
            Assert.That(InPlayer<Label>("CareerHidden"), Is.Null);
            social.Profile.OpenPlayer(b);
            Assert.That(InPlayer<Label>("CareerHidden").text, Is.EqualTo("This player does not show the career."), "SHOW MY CAREER off");
            Assert.That(InPlayer<Label>("PlayerCareer_0"), Is.Null);
            social.Profile.OpenPlayer(c);
            Assert.That(InPlayer<VisualElement>("PlayerCareer"), Is.Null, "a card from before v3: no CAREER block");
        }

        [Test]
        public void PlayerCard_BlockFromAList_BackToItWithTheReason()
        {
            string x = Id("blocked-x");
            kit.Link.Online(x, "XENA");
            social.Friends.Open("online");
            social.Profile.OpenPlayer(x, "online");
            string question = SocialTexts.BlockQuestion("XENA", kit.Game, kit.Link);
            Tap(InPlayer<UiButton>("PlayerBlock"), "BLOCK");
            Assert.That(dialogs.Modal.Q<Label>("ConfirmText").text, Is.EqualTo(question));
            Tap(dialogs.Modal.Q<UiButton>("ConfirmCancel"), "CANCEL");
            Assert.That(kit.Game.IsBlocked(x), Is.False);
            Assert.That(social.Profile.PlayerId, Is.EqualTo(x), "CANCEL: back to the card");
            Tap(InPlayer<UiButton>("PlayerBlock"), "BLOCK");
            Tap(dialogs.Modal.Q<UiButton>("ConfirmOk"), "BLOCK");
            Assert.That(kit.Link.Dropped, Is.EqualTo(new[] { x }), "the online part first: a challenge, a room seat, a request end");
            Assert.That(kit.Game.IsBlocked(x), Is.True);
            var entry = (GDict)((List<object>)Profile["blocked"])[0];
            Assert.That(entry["name"], Is.EqualTo("XENA"), "with the name this phone knows them by");
            Assert.That(social.Friends.List, Is.Not.Null, "back to the list");
            Assert.That(social.Friends.StatusLine.text, Is.EqualTo("XENA BLOCKED"), "they are gone from it: it says why");
            Assert.That(Find<UiButton>("Player_" + Code(x)), Is.Null);
        }

        [Test]
        public void PlayerCard_BlockFromProfile_TheCardShowsUnblock()
        {
            string z = Id("player-z");
            kit.Link.Card(z, "ZED", Now - 300);
            social.Profile.Open("history");
            social.Profile.OpenPlayer(z);
            Tap(InPlayer<UiButton>("PlayerBlock"), "BLOCK");
            Tap(dialogs.Modal.Q<UiButton>("ConfirmOk"), "BLOCK");
            Assert.That(kit.Game.IsBlocked(z), Is.True);
            Assert.That(social.Profile.PlayerId, Is.EqualTo(z), "from PROFILE: the card again");
            Assert.That(InPlayer<UiPanel>("Chip_BLOCKED"), Is.Not.Null);
            Assert.That(((StyleBoxFlat)InPlayer<UiPanel>("Chip_BLOCKED").Panel).BgColor, Is.EqualTo(UiKit.DANGER_FILL), "light words on the deep red");
            Assert.That(InPlayer<Label>("PlayerNote").text, Is.EqualTo(SocialProfile.BLOCKED_LINE));
            Assert.That(InPlayer<UiButton>("PlayerBlock").text, Is.EqualTo("UNBLOCK"));
            Assert.That(InPlayer<UiButton>("PlayerFriend"), Is.Null, "a blocked player: UNBLOCK only");
            Assert.That(InPlayer<UiButton>("PlayerDuel"), Is.Null);
            Tap(InPlayer<UiButton>("PlayerBlock"), "UNBLOCK");
            Assert.That(dialogs.Modal.Q<Label>("ConfirmText").text, Is.EqualTo(SocialTexts.UnblockQuestion("ZED")));
            Tap(dialogs.Modal.Q<UiButton>("ConfirmOk"), "UNBLOCK");
            Assert.That(kit.Game.IsBlocked(z), Is.False);
            Assert.That(InPlayer<UiButton>("PlayerFriend").text, Is.EqualTo("ADD FRIEND"));
            Assert.That(InPlayer<Label>("PlayerNote"), Is.Null);
        }

        [Test]
        public void PlayerCard_FollowsThePlayer_AndGoesBackToTheListItCameFrom()
        {
            string y = Id("player-y");
            kit.Link.Card(y, "YURI", Now - 300);
            social.Profile.OpenPlayer(y, "online");
            Assert.That(InPlayer<UiButton>("PlayerDuel"), Is.Null);
            kit.Link.Online(y, "YURI");
            social.Process(0.6);
            Assert.That(InPlayer<Label>("PlayerStatus").text, Is.EqualTo("ONLINE NOW"), "the open card follows them coming online");
            Assert.That(InPlayer<UiButton>("PlayerDuel"), Is.Not.Null);
            dialogs.Back();                                 // (the X, Android's back)
            Assert.That(social.Profile.PlayerBox, Is.Null);
            Assert.That(social.Friends.List, Is.Not.Null, "back to the FRIENDS window's tab it came from");
            Assert.That(Find<UiButton>("Tab_online"), Is.Not.Null);
            social.Profile.OpenPlayer(y);
            dialogs.Back();
            Assert.That(dialogs.Modal, Is.Null, "from PROFILE or a notice: it just closes");
        }
    }
}
