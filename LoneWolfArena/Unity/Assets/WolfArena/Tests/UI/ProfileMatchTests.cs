// PROFILE's HISTORY with the chosen match beside the list (UI/Screens/Social/SocialProfile.Match.cs): which match shows, what of it, the
// rows that choose it, and the way to the other player's card.
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public sealed class ProfileMatchTests
    {
        SocialTestKit kit;
        VisualElement root;
        SocialLobby social;

        [SetUp]
        public void Fresh()
        {
            kit = new SocialTestKit();
            root = new VisualElement { name = "LobbyUi" };
            social = new SocialLobby(kit.Game, kit.Link, new SocialDialogs(root), kit.Env.Env);
            social.Ready();
        }

        [TearDown]
        public void Drop()
        {
            social.Exit();
            kit.Dispose();
        }

        GDict Profile => kit.Game.Profile;

        T Find<T>(string name) where T : VisualElement => root.Q<T>(name);

        string Said(string name) => social.Profile.ChosenMatch.Q<Label>(name)?.text;

        bool Shows(VisualElement e) => e.style.display.value != DisplayStyle.None;

        GDict Match(string result, string mode, string enemy, string id, long score, long enemyScore, long ago, long kills, long damage, long headshots) =>
            new GDict
            {
                ["result"] = result, ["mode"] = mode, ["enemy"] = enemy, ["id"] = id, ["score"] = score, ["enemy_score"] = enemyScore,
                ["kills"] = kills, ["damage"] = damage, ["headshots"] = headshots, ["t"] = kit.Env.Now - ago,
            };

        List<object> Three()
        {
            var squad = Match("draw", "lonewolf", "BOTS", "", 3, 3, 7200, 6, 900, 1);
            squad["size"] = 4L;
            squad["bots"] = 6L;
            squad["with"] = "MATE";
            return new List<object>
            {
                Match("won", "lonewolf", "YURI", SocialTestKit.Id("yuri"), 5, 4, 120, 7, 1250, 2),
                Match("lost", "training", "BOT", "", 2, 5, 3600, 3, 400, 0),
                squad,
            };
        }

        [Test]
        public void TheNewestIsChosen_ARowShowsItsMatch_TheListStays()
        {
            Profile["history"] = Three();
            social.Profile.Open();
            Assert.That((Shows(social.Profile.Card), Shows(social.Profile.ChosenMatch)), Is.EqualTo((true, false)), "CAREER: the name card");
            social.Profile.ShowTab("history");
            Assert.That((Shows(social.Profile.Card), Shows(social.Profile.ChosenMatch)), Is.EqualTo((false, true)));
            Assert.That(social.Profile.ChosenRow, Is.Zero);
            Assert.That(new[] { Said("MatchResult"), Said("MatchScore"), Said("MatchWhen"), Said("MatchWho") },
                Is.EqualTo(new[] { "VICTORY", "5 - 4", "LONE WOLF  ·  2 MIN AGO", "VS  YURI" }));
            Assert.That(new[] { Said("MatchKills"), Said("MatchDamage"), Said("MatchHeadshots") }, Is.EqualTo(new[] { "7", "1,250", "2" }));
            Assert.That(Said("MatchBots"), Is.Null);

            var third = Find<UiButton>("HistoryRow_2");
            third.EmitPressed();
            Assert.That(social.Profile.ChosenRow, Is.EqualTo(2));
            Assert.That(Find<UiButton>("HistoryRow_2"), Is.SameAs(third), "the list is not built again");
            Assert.That(new[] { Said("MatchResult"), Said("MatchScore"), Said("MatchWho"), Said("MatchBots") },
                Is.EqualTo(new[] { "DRAW", "3 - 3", "SQUAD · WITH MATE", "6 OF 8 FIGHTERS WERE BOTS" }));
            Assert.That(root.Q<UiButton>("MatchPlayer"), Is.Null, "nobody's card to open");
            Color marked = ((StyleBoxFlat)third.GetThemeStylebox("normal")).BgColor;
            Assert.That(((StyleBoxFlat)Find<UiButton>("HistoryRow_0").GetThemeStylebox("normal")).BgColor, Is.Not.EqualTo(marked), "one row is marked");

            social.Profile.ShowTab("namecard");
            Assert.That((Shows(social.Profile.Card), Shows(social.Profile.ChosenMatch)), Is.EqualTo((true, false)));
        }

        [Test]
        public void TheOtherPlayersCardOpensFromTheirMatch()
        {
            Profile["history"] = Three();
            social.Profile.Open("history");
            root.Q<UiButton>("MatchPlayer").EmitPressed();
            Assert.That(social.Profile.PlayerId, Is.EqualTo(SocialTestKit.Id("yuri")));
            Assert.That(social.Profile.PlayerBox.Q<Label>("CardName").text, Is.EqualTo("YURI"), "the name HISTORY knows them by");
        }

        [Test]
        public void WithoutAMatchTheNameCardStays()
        {
            social.Profile.Open("history");
            Assert.That((Shows(social.Profile.Card), Shows(social.Profile.ChosenMatch), social.Profile.ChosenRow), Is.EqualTo((true, false, -1)));
        }

        [Test]
        public void OneShortLineSaysHowItWent()
        {
            GDict Of(string result, long score, long enemyScore) => Match(result, "lonewolf", "ZED", "", score, enemyScore, 60, 0, 0, 0);
            var gone = Of("won", 0, 2);
            gone["left_by_them"] = true;
            Assert.That(SocialTexts.MatchLine(gone), Is.EqualTo("They left. The win is yours."));
            Assert.That(SocialTexts.MatchLine(Of("won", 5, 0)), Is.EqualTo("Not one round given away."));
            Assert.That(SocialTexts.MatchLine(Of("won", 5, 4)), Is.EqualTo("Won by a single round."));
            Assert.That(SocialTexts.MatchLine(Of("won", 5, 2)), Is.EqualTo(""));
            Assert.That(SocialTexts.MatchLine(Of("lost", 4, 5)), Is.EqualTo("One round short."));
            Assert.That(SocialTexts.MatchLine(Of("lost", 0, 5)), Is.EqualTo(""));
            Assert.That(SocialTexts.MatchLine(Of("draw", 3, 3)), Is.EqualTo("Nobody gave way."));
            Assert.That(SocialTexts.MatchLine(Of("left", 2, 1)), Is.EqualTo("You left before the end."));
            Assert.That(SocialTexts.MatchLine(Of("ended", 2, 1)), Is.EqualTo("The host left. It counts for nobody."));
            Assert.That(SocialTexts.MatchLine(new GDict()), Is.EqualTo(""));
        }

        [Test]
        public void ItStandsBesideTheListAndItsWordsFit([Values(1280, 1600)] int w)
        {
            kit.Env.Env.ViewportWidth = () => w;
            var history = Three();
            ((GDict)history[0])["enemy"] = "WWWWWWWWWWWWWWWW";
            ((GDict)history[0])["damage"] = 123456L;
            Profile["history"] = history;
            using var window = new GodotWindow(kit.Fonts, w);
            window.Show(root);
            social.Profile.Open("history");
            for (int i = 0; i < 3; i++)
            {
                Find<UiButton>("HistoryRow_" + i.ToString(CultureInfo.InvariantCulture)).EmitPressed();
                window.LayOut();
                Rect at = social.Profile.ChosenMatch.worldBound, row = Find<UiButton>("HistoryRow_0").worldBound;
                Assert.That(at.xMin, Is.GreaterThan(row.xMax + 8f));
                Assert.That(at.xMax, Is.LessThan(w - 8f));
                Assert.That(at.yMax, Is.LessThan(712f));
                Assert.That(at.yMin, Is.EqualTo(SocialTexts.TOP).Within(1f), "level with the list");
                social.Profile.ChosenMatch.Query<Label>().ForEach(l =>
                {
                    Vector2 needs = l.MeasureTextSize(l.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
                    Assert.That(l.worldBound.xMax, Is.LessThan(at.xMax - 8f), l.text);
                    if (l.name != "MatchWho" && l.name != "MatchWhen" && l.name != "MatchLine")
                        Assert.That(l.worldBound.width + 1f, Is.GreaterThan(needs.x), l.text + " is whole");
                });
            }
        }
    }
}
