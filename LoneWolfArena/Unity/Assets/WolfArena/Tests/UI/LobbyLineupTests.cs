// sp-lineup lane, tests only (EditMode, WolfArena.UI.Tests): the group's line-up on the lobby (Lobby.Lineup.cs,
// LobbyPlate.cs) over a fake stage and the social screens' fake group link, as lobby.gd show_group_members,
// _sync_lineup, _place_plates, _refresh_hero_plate and lobby_plate.gd have it: a member joining stands on his spot with
// his plate (name, level, crown or tick, ring colour), a member leaving or dropped from the group (gone offline) steps
// out while the others keep their spots, an outfit change is worn in place, one to four players (a fifth gets no spot),
// WARDROBE holds the row off, the leave glyph asks EXIT GROUP / DISBAND GROUP, a tap on a line-up plate opens the TEAM
// panel (Unity only), a member's plate shows his voice (sp-voice's speaking indicator), the plates stay clear of each
// other, the mode card and the voice pill, the drag zone narrows in the row, and a frame of it allocates nothing.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game.World;
using WolfArena.Net.Protocol;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public sealed class LobbyLineupTests
    {
        const double FRAME = 1.0 / 60.0;
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);

        /// <summary>The 3D stage as the line-up drives it: what it is asked, recorded ("show &lt;slot&gt;:&lt;bundle&gt;...",
        /// "sync on|off[ force]" on a change or a forced one, "frame"), and where each character's feet are on the screen
        /// ("" the hero; a character not listed cannot be placed).</summary>
        sealed class FakeStage : ILineupStage
        {
            public readonly List<string> Calls = new List<string>();
            public readonly List<(string id, int slot, string bundle)> Standing = new List<(string id, int slot, string bundle)>();
            public readonly Dictionary<string, Vector2> Feet = new Dictionary<string, Vector2>(StringComparer.Ordinal);
            public bool On;
            public bool GroupShown;
            public int Steps;

            public void ShowMembers(IReadOnlyList<(string id, int slot, string bundle)> others)
            {
                Standing.Clear();
                var sb = new StringBuilder("show");
                foreach (var o in others)
                {
                    Standing.Add(o);
                    sb.Append(' ').Append(o.slot.ToString(CultureInfo.InvariantCulture)).Append(':').Append(o.bundle);
                }
                Calls.Add(sb.ToString());
            }

            public int MemberCount => Standing.Count;

            public void SyncLineup(bool on, bool force)
            {
                if (on != On || force)
                    Calls.Add("sync " + (on ? "on" : "off") + (force ? " force" : ""));
                On = on;
            }

            public void StepLineup(double delta, bool groupShown)
            {
                GroupShown = groupShown;
                Steps++;
            }

            public void FrameMainView() => Calls.Add("frame");

            public bool PlatePoints(string id, float r, IPanel panel, out Vector2 lifted, out Vector2 feet, out Vector2 rim)
            {
                if (!Feet.TryGetValue(id ?? "", out feet))
                {
                    lifted = rim = Vector2.zero;
                    return false;
                }
                lifted = feet - new Vector2(0f, 20f);
                rim = feet + new Vector2(0f, 40f * r);
                return true;
            }
        }

        /// <summary>The voice as the plates read it (NetVoice.speaking, is_muted): no levels, who speaks only.</summary>
        sealed class FakeVoice : IVoiceLink
        {
            public readonly HashSet<string> Muted = new HashSet<string>(StringComparer.Ordinal);
            public readonly HashSet<string> Talking = new HashSet<string>(StringComparer.Ordinal);

            public int MicMode() => NetVoice.ALL;
            public int SpeakerMode() => NetVoice.ALL;
            public bool PushToTalk() => false;
            public void SetMicMode(int m) { }
            public void SetSpeakerMode(int m) { }
            public void SetPushToTalk(bool on) { }
            public bool AskMic() => true;
            public bool PttHeld { get; set; }
            public string Channel() => "group";
            public bool IsMuted(string id) => Muted.Contains(id);

            public void SetMuted(string id, bool on)
            {
                if (on)
                    Muted.Add(id);
                else
                    Muted.Remove(id);
                Changed?.Invoke();
            }

            public bool Speaking(string id) => Talking.Contains(id);
            public event Action Changed;
            public event Action MicRefused;
            public void Refuse() => MicRefused?.Invoke();
        }

        sealed class NullCanvas : ICanvas2D
        {
            public Vector2 Size { get; set; } = new Vector2(232f, 36f);
            /// <summary>The words drawn on it, one after the other (null: not kept).</summary>
            public string Words;
            public void DrawRect(Rect rect, Color color, bool filled = true, float width = -1f, bool antialiased = false) { }
            public void DrawCircle(Vector2 center, float radius, Color color, bool filled = true, float width = -1f, bool antialiased = false) { }
            public void DrawArc(Vector2 center, float radius, float startAngle, float endAngle, int pointCount, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawLine(Vector2 from, Vector2 to, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawPolyline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawMultiline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawColoredPolygon(IReadOnlyList<Vector2> points, Color color) { }
            public void DrawPolygon(IReadOnlyList<Vector2> points, IReadOnlyList<Color> colors) { }
            public void DrawString(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, Color color)
            {
                if (Words != null)
                    Words += text + "|";
            }

            public void DrawStringOutline(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, int outlineSize, Color color) { }
            public float StringWidth(string fontKind, string text, int fontSize) => 0f;
            public float FontAscent(string fontKind, int fontSize) => 0f;
            public float FontDescent(string fontKind, int fontSize) => 0f;
            public void DrawTextureRect(Texture texture, Rect rect, Color modulate) { }
            public void DrawTextureRectRegion(Texture texture, Rect rect, Rect srcRect, Color modulate) { }
            public void DrawSetTransform(Vector2 position, float rotation, Vector2 scale) { }
            public void DrawSetTransform(Vector2 position, float rotation = 0f) { }
            public void DrawSetTransformMatrix(Transform2D transform) { }
            public void ResetTransform() { }
        }

        SocialTestKit kit;
        FakeStage stage;
        FakeVoice voice;
        Lobby view;
        SocialLobby social;
        GameObject host;

        string Me => kit.Link.MyId;
        static string Id(string seed) => SocialTestKit.Id(seed);
        static Color Col(GColor c) => new Color(c.r, c.g, c.b, c.a);

        [SetUp]
        public void Fresh()
        {
            kit = new SocialTestKit();
            LobbyHooks.ResetForTests();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            GameMarks.ResetForTests();
            Loading.TopicForTest = "rounds";
            foreach (var pair in GameState.FIXED_SETTINGS)
                kit.Game.Settings[pair.Key] = pair.Value;
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            Services.Register<AutoGraphics>(new AutoGraphics(kit.Game, null, () => 1) { Autotest = "unit" });
            voice = new FakeVoice();
            VoiceButtons.Voice = voice;
            CalmMotion.Forced = false;
            stage = new FakeStage();
        }

        [TearDown]
        public void Drop()
        {
            SocialOnLobby.Leave(social);
            social = null;
            view?.RemoveFromHierarchy();
            view = null;
            if (host != null)
                UnityEngine.Object.DestroyImmediate(host);
            host = null;
            VoiceButtons.Voice = null;
            CalmMotion.Forced = null;
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            LobbyHooks.ResetForTests();
            GameMarks.ResetForTests();
            Loading.TopicForTest = "";
            kit.Dispose();
        }

        /// <summary>The lobby over the fake stage with the social screens (their link is the group's), on the app's panel
        /// at 1280 x 720 when `onPanel` (the plates are placed only there), after its first frame.</summary>
        void Make(bool onPanel = false)
        {
            view = new Lobby { Lineup = stage };
            view.Ready(VIEW);
            kit.Env.Env.PillPlace = null;           // (the lobby's own: LobbyEnv fills each hook left null)
            kit.Env.Env.WardrobeOpen = null;
            kit.Env.Env.ShowLobby = null;
            social = SocialOnLobby.Build(view, kit.Game, kit.Link, kit.Env.Env);
            if (onPanel)
            {
                host = new GameObject("LobbyLineupHost");
                UiRoot.Create(host.transform, kit.Fonts).rootVisualElement.Add(view);
                view.style.width = VIEW.x;
                view.style.height = VIEW.y;
                view.style.right = StyleKeyword.Auto;
                view.style.bottom = StyleKeyword.Auto;
                ScreenTree.LayOut(view);
            }
            view.Process(FRAME);
        }

        /// <summary>The group as Cloud has it now (the first one leads; none or one: no group) and its group_changed.</summary>
        void Group(params (string id, string name)[] members)
        {
            kit.Link.SetGroup("g1", members);
            kit.Link.FireGroup();
        }

        void Frames(int n)
        {
            for (int i = 0; i < n; i++)
                view.Process(FRAME);
        }

        // ---------------------------------------------------------------- the group

        [Test]
        public void TheHerosPlateIsBuiltHiddenAndTheFirstFrameShowsTheGroupFromBefore()
        {
            Make();
            LobbyPlate hero = view.HeroPlate;
            Assert.That(hero, Is.Not.Null);
            Assert.That(hero.name, Is.EqualTo("HeroPlate"));
            Assert.That(hero.parent, Is.SameAs(view.MainUi), "_build_ui: in the main UI, over the bars");
            Assert.That(hero.Hero, Is.True);
            Assert.That(UiLayout.IsVisible(hero), Is.False, "the hero's own shows in the line-up only (since 1.14)");
            Assert.That(stage.Calls, Is.EqualTo(new[] { "show", "sync off force", "frame" }),
                "lobby_friends.gd: on_group_changed once at the start (no group: nobody beside the hero)");
            Assert.That(view.LineupOn, Is.False);
            Assert.That(view.MemberPlates, Is.Empty);
            Assert.That(hero.PlayerName, Is.EqualTo("NEO WOLF 7"), "_refresh_hero_plate: the profile's name");
            Assert.That(hero.Level, Is.EqualTo(kit.Game.Level()));
            Assert.That(hero.Leader, Is.False, "no group: no flag");
            Assert.That(hero.CanLeave, Is.False, "no group: no leave glyph");
            Assert.That(hero.Ring, Is.EqualTo(Col(LineupRules.HERO_RING)));
            Assert.That(hero.PlatformR, Is.EqualTo(LineupRules.PLATFORM_R));
            Assert.That(view.PillPlace(), Is.Null, "off a panel (nothing laid out) the voice pill keeps its place under the hero");
            Assert.That(kit.Env.Env.PillPlace(), Is.Null, "the social screens read the lobby's pill_place");
            Assert.That(stage.GroupShown, Is.True, "group_view shown with WARDROBE closed");
        }

        [Test]
        public void AMemberWhoJoinsStandsOnTheFirstSpotWithHisPlate()
        {
            Make();
            string ann = Id("ann");
            kit.Link.Card(ann, "ANN", 1L, 7L);
            stage.Calls.Clear();
            Group((Me, "NEO WOLF 7"), (ann, "ANN"));
            Assert.That(stage.Calls, Is.EqualTo(new[] { "show 0:default", "sync on force", "frame" }),
                "show_group_members: his model on the first spot in his outfit, the row up, the camera on the row");
            Assert.That(view.LineupOn, Is.True);
            Assert.That(view.MemberPlates.Keys, Is.EquivalentTo(new[] { ann }));
            LobbyPlate p = view.MemberPlates[ann];
            Assert.That(p.name, Is.EqualTo("MemberPlate_1"));
            Assert.That(p.MemberId, Is.EqualTo(ann));
            Assert.That(p.Hero, Is.False);
            Assert.That(p.PlayerName, Is.EqualTo("ANN"));
            Assert.That(p.Level, Is.EqualTo(7), "his level from his player card");
            Assert.That(p.Leader, Is.False, "a member: the tick");
            Assert.That(p.CanLeave, Is.False, "only the player's own plate has the leave glyph");
            Assert.That(p.Ring, Is.EqualTo(Col(LineupRules.MEMBER_COLORS[0])), "the first spot's ring colour");
            Assert.That(p.PlatformR, Is.EqualTo(LineupRules.PLATFORM_R_MEMBER));
            Assert.That(p.parent, Is.SameAs(view.MainUi));
            Assert.That(view.MainUi.IndexOf(p), Is.LessThan(view.MainUi.IndexOf(view.HeroPlate)), "under the hero's own plate");
            Assert.That(view.HeroPlate.Leader, Is.True, "this player leads: the crown");
            Assert.That(view.HeroPlate.CanLeave, Is.True, "in a group: the leave glyph");
            stage.Calls.Clear();
            Frames(3);
            Assert.That(stage.Calls, Is.Empty, "nothing more until the group changes");
            Assert.That(stage.GroupShown, Is.True);
            Assert.That(stage.On, Is.True);
        }

        /// <summary>Not in the Godot game (Tools/ported_from/gap_away.txt): a member in another app has AWAY where his mic is, and his
        /// plate is as wide as that needs; back in the game he has his mic again.</summary>
        [Test]
        public void AMemberInAnotherAppHasAwayOnHisPlate()
        {
            Make();
            string ann = Id("ann"), bob = Id("bob");
            Group((Me, "NEO WOLF 7"), (ann, "ANN OF THE N"), (bob, "BOB"));
            LobbyPlate anns = view.MemberPlates[ann];
            anns.Lineup = true;                 // (the lobby sets it every frame it places the plates)
            float w = anns.Size.x;
            Assert.That((anns.Away, Drawn(anns)), Is.EqualTo((false, "ANN OF THE N|")));

            ((GDict)kit.Link.MemberList[1])["away"] = true;
            kit.Link.FireGroup();
            Assert.That((anns.Away, Drawn(anns)), Is.EqualTo((true, "ANN OF THE N|AWAY|")));
            Assert.That(anns.Size.x, Is.InRange(w + 10f, LineupRules.ROW.x), "wider by what the word needs more than the mic");
            Assert.That((view.MemberPlates[bob].Away, view.HeroPlate.Away), Is.EqualTo((false, false)), "nobody else's");

            ((GDict)kit.Link.MemberList[1]).Erase("away");
            kit.Link.FireGroup();
            Assert.That((anns.Away, Drawn(anns), anns.Size.x), Is.EqualTo((false, "ANN OF THE N|", w)), "he is back");
        }

        /// <summary>The words on a plate as it is drawn now.</summary>
        static string Drawn(LobbyPlate p)
        {
            var on = new NullCanvas { Size = p.Size, Words = "" };
            p.Paint(on);
            return on.Words;
        }

        [Test]
        public void AMemberWhoLeavesOrIsDroppedOfflineStepsOutAndTheOthersKeepTheirSpots()
        {
            Make();
            string ann = Id("ann"), bob = Id("bob"), cat = Id("cat"), dan = Id("dan");
            stage.Calls.Clear();
            Group((Me, "NEO WOLF 7"), (ann, "ANN"), (bob, "BOB"), (cat, "CAT"));
            Assert.That(stage.Calls[0], Is.EqualTo("show 0:default 1:default 2:default"), "three members on the three spots");
            Assert.That(new[] { ann, bob, cat }.Select(id => view.MemberPlates[id].name),
                Is.EqualTo(new[] { "MemberPlate_1", "MemberPlate_2", "MemberPlate_3" }));
            LobbyPlate bobs = view.MemberPlates[bob];
            LobbyPlate cats = view.MemberPlates[cat];
            // BOB went offline: the leader's phone drops him after his silence (Cloud._group_drop) and the roster changes
            stage.Calls.Clear();
            Group((Me, "NEO WOLF 7"), (ann, "ANN"), (cat, "CAT"));
            Assert.That(stage.Calls, Is.EqualTo(new[] { "show 0:default 2:default", "sync on force", "frame" }),
                "his model scales out; CAT stays on his spot");
            Assert.That(view.MemberPlates.ContainsKey(bob), Is.False);
            Assert.That(bobs.parent, Is.Null, "his plate goes with him");
            Assert.That(view.MemberPlates[cat], Is.SameAs(cats), "CAT keeps his plate");
            Assert.That(cats.name, Is.EqualTo("MemberPlate_3"));
            Assert.That(view.LineupOn, Is.True);
            // DAN joins: the free spot
            Group((Me, "NEO WOLF 7"), (ann, "ANN"), (cat, "CAT"), (dan, "DAN"));
            Assert.That(stage.Standing, Does.Contain((dan, 1, "default")), "the first free spot");
            Assert.That(view.MemberPlates[dan].name, Is.EqualTo("MemberPlate_2"));
            Assert.That(view.MemberPlates[dan].Ring, Is.EqualTo(Col(LineupRules.MEMBER_COLORS[1])));
            // everyone leaves (the group ends)
            stage.Calls.Clear();
            Group();
            Assert.That(stage.Calls, Is.EqualTo(new[] { "show", "sync off force", "frame" }), "the row down, the camera back on the hero");
            Assert.That(view.MemberPlates, Is.Empty);
            Assert.That(view.MainUi.Children().OfType<LobbyPlate>().Count(), Is.EqualTo(1), "the hero's own plate only");
            Assert.That(view.LineupOn, Is.False);
            Assert.That(view.HeroPlate.CanLeave, Is.False);
            Assert.That(view.HeroPlate.Leader, Is.False);
        }

        [Test]
        public void AMembersOutfitChangeIsWornInPlace()
        {
            Make();
            string ann = Id("ann"), bob = Id("bob");
            Group((ann, "ANN"), (Me, "NEO WOLF 7"), (bob, "BOB"));
            Assert.That(view.MemberPlates[ann].Leader, Is.True, "ANN leads: the crown on her plate");
            Assert.That(view.MemberPlates[bob].Leader, Is.False);
            Assert.That(view.HeroPlate.Leader, Is.False, "a member: no flag");
            Assert.That(view.HeroPlate.CanLeave, Is.True, "a member leaves with the glyph too (EXIT GROUP)");
            LobbyPlate anns = view.MemberPlates[ann];
            stage.Calls.Clear();
            ((GDict)kit.Link.MemberList[0])["bundle"] = "neon";
            kit.Link.FireGroup();
            Assert.That(stage.Calls[0], Is.EqualTo("show 0:neon 1:default"), "the stage dresses her in place, on her spot");
            Assert.That(view.MemberPlates[ann], Is.SameAs(anns), "the same plate");
            Assert.That(view.MemberPlates.Count, Is.EqualTo(2));
        }

        [Test]
        public void OneToFourPlayersStandInTheRowAndAFifthGetsNoSpot()
        {
            Make();
            var all = new (string id, string name)[] { (Me, "NEO WOLF 7"), (Id("ann"), "ANN"), (Id("bob"), "BOB"), (Id("cat"), "CAT"), (Id("dan"), "DAN") };
            foreach (int n in new[] { 1, 2, 3, 4, 5, 4, 3, 2, 1 })
            {
                Group(all.Take(n).ToArray());
                Frames(1);
                int members = Math.Min(n - 1, LineupRules.SPOTS);
                Assert.That(stage.MemberCount, Is.EqualTo(members), n + " players: members standing");
                Assert.That(view.MemberPlates.Count, Is.EqualTo(members), n + " players: their plates");
                Assert.That(view.LineupOn, Is.EqualTo(n > 1), n + " players: the row");
                Assert.That(stage.On, Is.EqualTo(n > 1), n + " players: the stage's row");
                Assert.That(view.HeroPlate.CanLeave, Is.EqualTo(n > 1), n + " players: the leave glyph");
                Assert.That(stage.Standing.Select(s => s.slot).Distinct().Count(), Is.EqualTo(members), "each on a spot of his own");
            }
        }

        [Test]
        public void TheWardrobeHoldsTheRowOffAndItStandsAgainWhenItCloses()
        {
            Make();
            string ann = Id("ann"), bob = Id("bob");
            Group((Me, "NEO WOLF 7"), (ann, "ANN"));
            Frames(1);
            stage.Calls.Clear();
            Wardrobe.Of(view).Open();
            Frames(1);
            Assert.That(stage.GroupShown, Is.False, "group_view hidden while WARDROBE is open");
            Assert.That(view.LineupOn, Is.False);
            Assert.That(stage.Calls, Is.EqualTo(new[] { "sync off" }), "the hero alone on the hexagonal podium");
            Assert.That(view.PlatesCovered(), Is.True, "the plates step aside");
            Assert.That(kit.Env.Env.WardrobeOpen(), Is.True, "the voice pill hides in WARDROBE too (lobby.wardrobe != null)");
            Assert.That(view.InDragZoneNow(new Vector2(0.3f * VIEW.x, 0.5f * VIEW.y), VIEW), Is.True, "(its own zone: HeroDrag)");
            // a member joins meanwhile: he is dressed on his spot, the row waits and the camera stays on the wardrobe's view
            stage.Calls.Clear();
            Group((Me, "NEO WOLF 7"), (ann, "ANN"), (bob, "BOB"));
            Assert.That(stage.Calls, Is.EqualTo(new[] { "show 0:default 1:default", "sync off force" }), "no re-frame in WARDROBE");
            stage.Calls.Clear();
            Wardrobe.Find(view).Close();
            Frames(1);
            Assert.That(stage.Calls, Is.EqualTo(new[] { "sync on" }), "_sync_lineup: the row stands again");
            Assert.That(stage.GroupShown, Is.True);
            Assert.That(view.LineupOn, Is.True);
            Assert.That(view.PlatesCovered(), Is.False);
            Assert.That(kit.Env.Env.WardrobeOpen(), Is.False);
        }

        // ---------------------------------------------------------------- the plates' taps

        [Test]
        public void ATapOnALineupPlateOpensTheTeamPanel()
        {
            Make();
            string ann = Id("ann");
            Group((Me, "NEO WOLF 7"), (ann, "ANN"));
            LobbyPlate p = view.MemberPlates[ann];
            Assert.That(p.pickingMode, Is.EqualTo(PickingMode.Ignore), "alone a member's plate takes no tap");
            Assert.That(p.Tap(new Vector2(40f, 16f)), Is.False);
            Assert.That(view.Dialogs.Modal, Is.Null);
            p.Lineup = true;                    // (the lobby sets it every frame it places the plates)
            Assert.That(p.pickingMode, Is.EqualTo(PickingMode.Position), "in the line-up it takes a tap");
            Assert.That(p.Tap(new Vector2(40f, 16f)), Is.True);
            Assert.That(view.Dialogs.Modal, Is.Not.Null);
            Assert.That(view.Dialogs.Modal.Q<VisualElement>("TeamLayer"), Is.Not.Null, "the TEAM panel (lobby.team.open_panel)");
            Assert.That(kit.Audio.Played, Does.Contain(("ui_click", -4.0)));
            view.Dialogs.CloseModal();
            // the player's own plate, away from its leave glyph
            LobbyPlate hero = view.HeroPlate;
            hero.Lineup = true;
            Assert.That(hero.Tap(new Vector2(20f, hero.Size.y * 0.5f)), Is.True);
            Assert.That(view.Dialogs.Modal?.Q<VisualElement>("TeamLayer"), Is.Not.Null, "its tap opens TEAM too");
            view.Dialogs.CloseModal();
        }

        [Test]
        public void TheLeaveGlyphAsksToDisbandOrToExit()
        {
            Make();
            string ann = Id("ann");
            Group((Me, "NEO WOLF 7"), (ann, "ANN"));
            LobbyPlate hero = view.HeroPlate;
            hero.Lineup = true;
            kit.Audio.Played.Clear();
            Assert.That(hero.Tap(hero.LeaveRect().center), Is.True);
            Assert.That(view.Dialogs.Modal?.Q<Label>("Title")?.text, Is.EqualTo("DISBAND GROUP"), "the leader: everyone leaves");
            Assert.That(kit.Audio.Played, Does.Contain(("ui_click", -4.0)), "the plate's click");
            view.Dialogs.CloseModal();
            Assert.That(kit.Link.Leaves, Is.EqualTo(0), "asked first, never left at once");
            Group((ann, "ANN"), (Me, "NEO WOLF 7"));
            Rect r = hero.LeaveRect();
            Assert.That(hero.Tap(new Vector2(r.xMax + LineupRules.LEAVE_GROW - 1f, r.center.y)), Is.True, "the glyph grown 6 px");
            Assert.That(view.Dialogs.Modal?.Q<Label>("Title")?.text, Is.EqualTo("EXIT GROUP"), "a member leaves alone");
            view.Dialogs.CloseModal();
            kit.Link.Room = true;
            view.RefreshHeroPlate();
            Assert.That(hero.CanLeave, Is.False, "a CUSTOM ROOM is left on its own page: no leave glyph");
            kit.Link.Room = false;
        }

        // ---------------------------------------------------------------- the voice

        [Test]
        public void AMembersPlateShowsHisVoice()
        {
            Make();
            string ann = Id("ann");
            Group((Me, "NEO WOLF 7"), (ann, "ANN"));
            stage.Feet[ann] = new Vector2(800f, 560f);
            LobbyPlate p = view.MemberPlates[ann];
            p.Lineup = true;
            Assert.That(p.Place(stage, null, ann, VIEW, false, Vector2.zero, FRAME), Is.True);
            Assert.That(UiLayout.IsVisible(p), Is.True);
            Assert.That(p.Speaking || p.Muted || p.Pulse.Active, Is.False, "quiet");
            voice.Talking.Add(ann);
            for (int i = 0; i < 6; i++)
                p.Place(stage, null, ann, VIEW, false, Vector2.zero, FRAME);
            Assert.That(p.Speaking, Is.True, "NetVoice.speaking: the mic lit");
            Assert.That(p.Pulse.Active, Is.True, "sp-voice's speaking indicator moves on his mic");
            voice.Talking.Remove(ann);
            for (int i = 0; i < 60; i++)
                p.Place(stage, null, ann, VIEW, false, Vector2.zero, FRAME);
            Assert.That(p.Speaking, Is.False);
            Assert.That(p.Pulse.Active, Is.False, "it settles after the voice stops");
            voice.SetMuted(ann, true);
            voice.Talking.Add(ann);
            for (int i = 0; i < 6; i++)
                p.Place(stage, null, ann, VIEW, false, Vector2.zero, FRAME);
            Assert.That(p.Muted, Is.True, "muted here: the crossed mic");
            Assert.That(p.Pulse.Active, Is.False, "a muted player never buzzes");
            Assert.That(p.Place(stage, null, ann, VIEW, true, Vector2.zero, FRAME), Is.False, "covered: hidden");
            Assert.That(UiLayout.IsVisible(p), Is.False);
        }

        // ---------------------------------------------------------------- on the screen

        [Test]
        public void ThePlatesStandUnderTheRowClearOfEachOtherTheModeCardAndThePill()
        {
            UiKit.MarginsForTest = new Vector2(40f, 0f);        // a camera cutout on the left
            Make(onPanel: true);
            string ann = Id("ann"), bob = Id("bob"), cat = Id("cat");
            stage.Feet[""] = new Vector2(540f, 560f);
            stage.Feet[ann] = new Vector2(760f, 556f);
            stage.Feet[bob] = new Vector2(900f, 552f);
            stage.Feet[cat] = new Vector2(1040f, 548f);
            Group((Me, "NEO WOLF 7"), (ann, "ANN"), (bob, "BOB"), (cat, "CAT"));
            Frames(1);
            ScreenTree.LayOut(view);
            Frames(1);
            Rect ui = view.MainUi.worldBound;
            Assert.That(ui.x, Is.EqualTo(40f).Within(0.01f), "the main UI clear of the cutout");
            var plates = new List<LobbyPlate> { view.HeroPlate };
            plates.AddRange(view.MemberPlates.Values);
            foreach (LobbyPlate p in plates)
            {
                string who = p.name;
                Assert.That(UiLayout.IsVisible(p), Is.True, who + " shown");
                Assert.That(p.Lineup, Is.True, who + ": the line-up's look");
                Assert.That(p.style.left.value.value, Is.EqualTo(p.At.x - ui.x).Within(0.01f), who + ": placed on the panel less the cutout");
                Assert.That(p.style.top.value.value, Is.EqualTo(p.At.y - ui.y).Within(0.01f), who);
                Assert.That(p.At.x, Is.GreaterThanOrEqualTo(8f), who + " on the screen");
                Assert.That(p.At.x + p.Size.x, Is.LessThanOrEqualTo(VIEW.x - 8f), who + " on the screen");
                Assert.That(p.At.y, Is.GreaterThanOrEqualTo(0f), who + " on the screen");
            }
            LobbyPlate hero = view.HeroPlate;
            Assert.That(hero.At.x + hero.Size.x * 0.5f, Is.EqualTo(540f - (VoiceButtons.PILL.x + LineupRules.PILL_GAP) * 0.5f).Within(0.51f),
                "the hero's plate half the pill and its gap left of his feet");
            for (int i = 0; i < plates.Count; i++)
                for (int j = i + 1; j < plates.Count; j++)
                    Assert.That(LineupRules.Intersects(R(plates[i]), R(plates[j])), Is.False, plates[i].name + " clear of " + plates[j].name);
            Rect card = view.FootBar.worldBound;
            GRect2 cardTaken = new GRect2(card.x, card.y, card.width, card.height).Grow(4f);
            foreach (LobbyPlate p in plates)
                Assert.That(LineupRules.Intersects(cardTaken, R(p)), Is.False, p.name + " clear of the foot's bar");
            Assert.That(view.MemberPlates[cat].At.y + view.MemberPlates[cat].Size.y, Is.LessThanOrEqualTo(card.y - 8f + 0.01f),
                "CAT over the foot's bar, moved up just clear of it");
            Vector2? pill = view.PillPlace();
            Assert.That(pill.HasValue, Is.True, "pill_place: beside the hero's plate in the row");
            Assert.That(pill.Value.x, Is.EqualTo(hero.At.x + hero.Size.x + LineupRules.PILL_GAP).Within(0.51f));
            Assert.That(pill.Value.y, Is.EqualTo(hero.At.y + (hero.Size.y - VoiceButtons.PILL.y) * 0.5f).Within(0.51f));
            Assert.That(kit.Env.Env.PillPlace(), Is.EqualTo(pill), "the voice pill reads it");
            VoiceButtons vb = social.Voice;
            if (vb != null && vb.panel != null && UiLayout.IsVisible(vb))
            {
                GRect2 taken = LineupRules.PillTaken(R(hero), new GVec2(VoiceButtons.PILL.x, VoiceButtons.PILL.y),
                    new GVec2(VoiceButtons.TALK.x, VoiceButtons.TALK.y), vb.Talk != null && UiLayout.IsVisible(vb.Talk));
                foreach (LobbyPlate p in view.MemberPlates.Values)
                    Assert.That(LineupRules.Intersects(taken, R(p)), Is.False, p.name + " clear of the voice pill and TALK");
            }
            // a popup over the lobby: the plates step aside, and come back when it closes
            view.Dialogs.Notice("NOTICE", "A popup over the lobby.");
            Frames(1);
            Assert.That(plates.Any(p => UiLayout.IsVisible(p)), Is.False, "covered: every plate hidden");
            view.Dialogs.CloseModal();
            Frames(1);
            Assert.That(plates.All(p => UiLayout.IsVisible(p)), Is.True, "shown again");
            // a member whose character cannot be placed (off the screen, behind the camera): his plate hides alone
            stage.Feet.Remove(bob);
            Frames(1);
            Assert.That(UiLayout.IsVisible(view.MemberPlates[bob]), Is.False);
            Assert.That(UiLayout.IsVisible(view.MemberPlates[ann]), Is.True);
        }

        static GRect2 R(LobbyPlate p) => new GRect2(p.At.x, p.At.y, p.Size.x, p.Size.y);

        [Test]
        public void TheDragZoneNarrowsToTheHeroInTheRow()
        {
            Make();
            var left = new Vector2(0.3f * VIEW.x, 0.5f * VIEW.y);
            var mid = new Vector2(0.45f * VIEW.x, 0.5f * VIEW.y);
            Assert.That(view.InDragZoneNow(left, VIEW), Is.True, "alone: round the hero in the middle");
            Assert.That(HeroDrag.InZone(view, left, VIEW), Is.True);
            Group((Me, "NEO WOLF 7"), (Id("ann"), "ANN"));
            Frames(1);
            Assert.That(view.InDragZoneNow(left, VIEW), Is.False, "in the row: not over the member beside him");
            Assert.That(HeroDrag.InZone(view, left, VIEW), Is.False);
            Assert.That(view.InDragZoneNow(mid, VIEW), Is.True, "round the hero, left of the middle in the row");
            Assert.That(HeroDrag.InZone(view, mid, VIEW), Is.True);
        }

        // ---------------------------------------------------------------- no allocation

        [Test]
        public void AFrameOfTheRowAndItsPlatesAllocatesNothing()
        {
            Make(onPanel: true);
            string ann = Id("ann"), bob = Id("bob"), cat = Id("cat");
            stage.Feet[""] = new Vector2(540f, 560f);
            stage.Feet[ann] = new Vector2(760f, 556f);
            stage.Feet[bob] = new Vector2(900f, 552f);
            stage.Feet[cat] = new Vector2(1040f, 548f);
            Group((Me, "NEO WOLF 7"), (ann, "ANN"), (bob, "BOB"), (cat, "CAT"));
            voice.Talking.Add(ann);
            Frames(1);
            ScreenTree.LayOut(view);
            for (int i = 0; i < 30; i++)
                view.ProcessLineup(FRAME);      // (the hero's plate refreshed, ANN's indicator up)
            LobbyPlate anns = view.MemberPlates[ann];
            Assert.That(anns.Pulse.Active, Is.True, "ANN talks");
            QuietFrame.AllocatesNothing(() => view.ProcessLineup(FRAME), "a frame of the line-up with a member talking");
            var nc = new NullCanvas();
            QuietFrame.AllocatesNothing(() => anns.Paint(nc), "ANN's plate drawn while she talks");
            QuietFrame.AllocatesNothing(() => view.HeroPlate.Paint(nc), "the hero's plate drawn");
            QuietFrame.AllocatesNothing(() => view.MemberPlates[bob].Paint(nc), "a quiet member's plate drawn");
        }
    }
}
