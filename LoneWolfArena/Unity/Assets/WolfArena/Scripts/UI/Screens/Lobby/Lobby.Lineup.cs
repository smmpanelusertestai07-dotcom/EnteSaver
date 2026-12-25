// sp-lineup lane: lobby.gd's group line-up, its 2D half. show_group_members (who stands where: LineupRules.Others and
// MemberSlots; the stage's models through ILineupStage.ShowMembers; each member's LobbyPlate, MemberPlate_<n>),
// _sync_lineup's decision (the row stands with members and no WARDROBE), _place_plates (each plate under its
// character, the lowest first, moved up clear of the mode card, the voice pill and the plates placed before it),
// pill_place (the voice pill beside the hero's plate in the row; alone over the chat strip, Lobby.Chat.cs),
// _refresh_hero_plate (HeroPlate), _in_drag_zone's band in the row and lobby_plate.gd covered. The group is the social
// screens' (SocialHooks.Current.Link: Cloud.group_members, in_group, is_group_leader, in_room) and the line-up follows
// its Cloud.group_changed from the first frame on (lobby_friends.gd connects cloud.group_changed to on_group_changed and
// calls it once for a group from before this lobby). The 3D half is App's LobbyStage (LobbyStage.Lineup.cs).
// Every frame (ProcessLineup) nothing is allocated; a group change builds what changed.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>The lobby's 3D stage as the group's line-up drives it (App's LobbyStage; tests give a fake).</summary>
    public interface ILineupStage
    {
        /// <summary>show_group_members' models: (id, slot, bundle) of each other member standing now (a member gone
        /// scales out, a new one scales in on his spot, an outfit changed is worn in place).</summary>
        void ShowMembers(IReadOnlyList<(string id, int slot, string bundle)> others);

        /// <summary>The members standing (_member_models.size(); not the ones scaling out).</summary>
        int MemberCount { get; }

        /// <summary>_sync_lineup's stage for `on` (acts on a change, or `force`: the spots may have changed).</summary>
        void SyncLineup(bool on, bool force);

        /// <summary>One frame of the row: group_view shown (`groupShown`: no WARDROBE) and the scale tweens.</summary>
        void StepLineup(double delta, bool groupShown);

        /// <summary>on_group_changed's frame: the camera to _main_view (the row's with members, the hero's alone) when its
        /// place changed.</summary>
        void FrameMainView();

        /// <summary>Where a plate's character is on `panel` (`id` null: the hero): `lifted` its feet + LIFT, `feet` and
        /// `rim` (its platform's front rim, `r` ahead); false when it cannot be placed (no camera, hidden, behind it).</summary>
        bool PlatePoints(string id, float r, IPanel panel, out Vector2 lifted, out Vector2 feet, out Vector2 rim);
    }

    /// <summary>Not in Godot: a stage with two empty places behind a hero who stands alone (App's LobbyStage.Places.cs); the lobby
    /// lays a button over each.</summary>
    public interface IPlacesStage
    {
        /// <summary>Where place `i` (0 left, 1 right) is on `panel`; false while it does not stand.</summary>
        bool PlaceBox(int i, IPanel panel, out Rect box);
    }

    public sealed partial class Lobby
    {
        /// <summary>The 3D stage the line-up drives (App's LobbyEntry sets it before Ready; null: the 2D lobby alone, no
        /// line-up: lobby.gd's group_view == null).</summary>
        public ILineupStage Lineup { get; set; }

        /// <summary>_hero_plate: this player's own plate ("HeroPlate"), shown in the line-up only (since 1.14).</summary>
        public LobbyPlate HeroPlate { get; private set; }

        /// <summary>_member_plates: the members' plates by id (MemberPlate_&lt;slot + 1&gt;).</summary>
        public IReadOnlyDictionary<string, LobbyPlate> MemberPlates => memberPlates;

        /// <summary>_lineup_on: the row stands now (members and no WARDROBE).</summary>
        public bool LineupOn => lineupOn;

        /// <summary>The chat strip the voice pill stands over when alone (lobby.gd ChatStrip, Lobby.Chat.cs; null before the
        /// lobby is built: the pill keeps its place under the hero).</summary>
        public VisualElement ChatStrip { get; private set; }

        /// <summary>pill_place(): the voice pill's top-left on the lobby's panel: in the line-up beside the hero's plate
        /// (worked out with the plates each frame), alone over the chat strip; null (Godot's Vector2.INF) while it keeps
        /// its own place under the hero's feet. (SocialEnv.PillPlace.)</summary>
        public Vector2? PillPlace() => pillAt;

        /// <summary>The voice pill has a place of its own here (the lobby has a chat strip) and it is not known yet: nothing was
        /// laid out so far. (SocialEnv.PillWaits.)</summary>
        public bool PillWaits() => pillAt == null && ChatStrip != null && ChatStrip.panel != null && VisibleInTree(ChatStrip);

        readonly Dictionary<string, LobbyPlate> memberPlates = new Dictionary<string, LobbyPlate>(StringComparer.Ordinal);
        Dictionary<string, int> memberSlot = new Dictionary<string, int>(StringComparer.Ordinal);     // _member_slot
        readonly List<(string id, int slot, string bundle)> standing = new List<(string id, int slot, string bundle)>(LineupRules.SPOTS);
        readonly List<string> platesGone = new List<string>(LineupRules.SPOTS);
        readonly LobbyPlate[] platesShown = new LobbyPlate[LineupRules.SPOTS + 1];     // _place_plates' `shown`
        readonly GRect2[] platesTaken = new GRect2[LineupRules.SPOTS + 5];             // ... its `taken`
        bool lineupOn;
        Vector2? pillAt;
        double plateT;              // _refresh_hero_plate's 0.25 s (with START's gate in Godot's _process)
        bool groupDue = true;       // the group to be shown at the next frame (the first: a group from before this lobby)
        ISocialLink groupLink;      // the social screens' link whose group_changed the line-up follows
        Action groupChanged;        // OnLineupGroupChanged, made once

        /// <summary>_build_ui's HeroPlate (after the bars: over them, under the social screens and the popups); the
        /// members' plates go under it as they come (show_group_members).</summary>
        void BuildPlates(VisualElement root)
        {
            HeroPlate = LobbyPlate.Make(true);
            HeroPlate.name = "HeroPlate";
            root.Add(HeroPlate);
            groupChanged ??= OnLineupGroupChanged;
            RegisterCallback<DetachFromPanelEvent>(OnLineupDetached);
        }

        // ---------------------------------------------------------------- the group (show_group_members)

        /// <summary>The social screens' link the line-up follows (SocialHooks.Current's), taken again when it changes; the
        /// group is shown at once from a new one (lobby_friends.gd: on_group_changed.call_deferred()).</summary>
        void FollowGroupLink()
        {
            ISocialLink link = SocialHooks.Current?.Link;
            if (ReferenceEquals(link, groupLink))
                return;
            DropGroupLink();
            groupLink = link;
            if (link != null)
                link.GroupChanged += groupChanged;
            groupDue = true;
        }

        void DropGroupLink()
        {
            if (groupLink != null && groupChanged != null)
                groupLink.GroupChanged -= groupChanged;
            groupLink = null;
        }

        // (the lobby leaves its panel: the Cloud outlives it, its group_changed lets go of this lobby)
        void OnLineupDetached(DetachFromPanelEvent e) => DropGroupLink();

        // Cloud.group_changed -> on_group_changed's show_group_members(list)
        void OnLineupGroupChanged() => ShowGroupMembers();

        /// <summary>show_group_members(LobbyTeam.members()): the group as the social screens' link has it now (none
        /// without the social screens: the row empties).</summary>
        public void ShowGroupMembers() => ShowGroupMembers(groupLink?.GroupMembers());

        /// <summary>
        /// show_group_members(list): "The other members in the line-up (group_members, without this player): added with a
        /// short scale-in on their spot's platform, dropped with a scale-out, their outfit changed in place; the name plate
        /// (crown for the leader, a tick for the others [...]; the mic: speaking, muted here) [...] follow. [...] The row
        /// stands from the first member on (_sync_lineup: the round platforms, the camera's frame)." `list`: Cloud's
        /// group_members ({"id", "name", "bundle", "leader", "me", ...}, leader first); at most 3 others stand, each keeping
        /// his spot while he stays (LineupRules.MemberSlots). Then _sync_lineup(true), _sync_member_lights (the stage's
        /// ShowMembers), _refresh_hero_plate, with WARDROBE closed the camera to the main view of the row or the hero, and
        /// _refresh_chat_strip (the strip's width in the row).
        /// </summary>
        public void ShowGroupMembers(IReadOnlyList<object> list)
        {
            if (Lineup == null || MainUi == null)
                return;                     // (group_view == null)
            var info = new Dictionary<string, GDict>(StringComparer.Ordinal);
            List<string> others = LineupRules.Others(list ?? Array.Empty<object>(), info);
            memberSlot = LineupRules.MemberSlots(memberSlot, others);
            standing.Clear();
            foreach (string id in others)
                standing.Add((id, memberSlot[id], GV.Str(info[id].Get("bundle", "default"))));
            Lineup.ShowMembers(standing);
            // _drop_member's plate: gone with its member
            platesGone.Clear();
            foreach (var kv in memberPlates)
                if (!info.ContainsKey(kv.Key))
                    platesGone.Add(kv.Key);
            foreach (string id in platesGone)
            {
                memberPlates[id].RemoveFromHierarchy();
                memberPlates.Remove(id);
            }
            GameState game = Game;
            foreach (var (id, slot, _) in standing)
            {
                GDict m = info[id];
                if (!memberPlates.TryGetValue(id, out LobbyPlate plate))
                {
                    // _add_member's plate, under the hero's own (_main_ui.move_child(p2, _hero_plate.get_index()))
                    plate = LobbyPlate.Make(false);
                    plate.Rung += RingFor;
                    int at = HeroPlate != null && HeroPlate.parent == MainUi ? MainUi.IndexOf(HeroPlate) : MainUi.childCount;
                    MainUi.Insert(at, plate);
                    memberPlates[id] = plate;
                }
                plate.name = "MemberPlate_" + (slot + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                plate.MemberId = id;
                plate.Ring = LineupColor(LineupRules.MEMBER_COLORS[slot]);
                plate.PlatformR = LineupRules.PLATFORM_R_MEMBER;
                plate.Away = GV.Truthy(m.Get("away", false));         // (in another app now: gap_away.txt)
                plate.ShowMember(GV.Str(m.Get("name", "PLAYER")), groupLink != null ? SocialTeam.MemberLevel(m, game, groupLink) : 0,
                    GV.Truthy(m.Get("leader", false)), false);
            }
            MarkReady(list);
            SyncLineup(true);
            RefreshHeroPlate();
            // the camera frames the row while members stand in it (back on the hero alone when alone again)
            if (!Wardrobe.IsOpenOn(this))
                Lineup.FrameMainView();
            RefreshChatStrip();             // (its width: the hero's plate and voice pill stay free)
        }

        /// <summary>
        /// _sync_lineup: the row stands with members and WARDROBE closed ("the wardrobe's view is the hero's alone, on the
        /// hexagonal podium"); the stage follows it (only on a change, or `force`).
        /// </summary>
        void SyncLineup(bool force)
        {
            bool was = lineupOn;
            lineupOn = Lineup != null && Lineup.MemberCount > 0 && !Wardrobe.IsOpenOn(this);
            Lineup?.SyncLineup(lineupOn, force);
            if (lineupOn != was)
                PlaceTopTabs();             // (the search tab stands beside the man)
        }

        /// <summary>
        /// _refresh_hero_plate: "This player's own plate: the name, the level, the flag when leading a group, the leave glyph
        /// in a group (polled with START's gate and on every group change). A CUSTOM ROOM is a group too, but it is left on
        /// its own page (LEAVE / CLOSE ROOM): no leave glyph there." Redrawn only when something changed.
        /// </summary>
        public void RefreshHeroPlate()
        {
            if (HeroPlate == null)
                return;
            HeroPlate.Ring = LineupColor(LineupRules.HERO_RING);
            HeroPlate.PlatformR = LineupRules.PLATFORM_R;
            GameState game = Game;
            ISocialLink link = groupLink;
            bool grouped = link != null && link.InGroup();
            HeroPlate.ShowMember(game != null ? GV.Str(game.Profile.Get("name", "")) : "", game != null ? game.Level() : 0,
                grouped && link.IsGroupLeader(), grouped && !link.InRoom());
        }

        // ---------------------------------------------------------------- every frame

        /// <summary>
        /// _process's line-up part, one frame of `delta` s: the group followed (a new link, a change due), group_view
        /// shown unless WARDROBE is open and the row's tweens (the stage), _sync_lineup, _place_plates; the hero's plate
        /// 4 times a second (_refresh_hero_plate, with START's gate). Allocates nothing unless the group changed. (Process
        /// calls it; public for the tests' frame.)
        /// </summary>
        public void ProcessLineup(double delta)
        {
            FollowGroupLink();
            if (groupDue)
            {
                groupDue = false;
                ShowGroupMembers();
            }
            Lineup?.StepLineup(delta, !Wardrobe.IsOpenOn(this));
            SyncLineup(false);
            PlacePlates(delta);
            LayThePlaces();
            LayTheEmotes(delta);
            plateT -= delta;
            if (plateT <= 0.0)
            {
                plateT = GATE_S;
                RefreshHeroPlate();
            }
        }

        /// <summary>The buttons over the stage's empty places ("EmptyPlace_0" left, "EmptyPlace_1" right), under everything else of
        /// the lobby; null without such a stage.</summary>
        public UiButton[] EmptyPlaces { get; private set; }

        readonly Rect[] placesAt = new Rect[2];

        /// <summary>Not in Godot: each empty place's button where the place is on the screen now; a tap does what ADD does, and as
        /// ADD it is away while the TEAM box is open. Allocates nothing but the buttons, once.</summary>
        void LayThePlaces()
        {
            if (!(Lineup is IPlacesStage stage) || MainUi == null || panel == null)
                return;
            if (EmptyPlaces == null)
            {
                EmptyPlaces = new UiButton[placesAt.Length];
                for (int i = 0; i < EmptyPlaces.Length; i++)
                {
                    EmptyPlaces[i] = DrawnButton("EmptyPlace_" + i, DrawEmptyPlace);
                    EmptyPlaces[i].Pressed += OnAdd;
                    MainUi.Insert(i, EmptyPlaces[i]);
                }
            }
            Rect ui = MainUi.worldBound;
            for (int i = 0; i < EmptyPlaces.Length; i++)
            {
                UiButton b = EmptyPlaces[i];
                bool on = stage.PlaceBox(i, panel, out Rect box) && !float.IsNaN(ui.x) && AddButton != null && UiLayout.IsVisible(AddButton);
                if (UiLayout.IsVisible(b) != on)
                    UiLayout.SetVisible(b, on);
                if (!on)
                    continue;
                box.position -= ui.position;
                if (Mathf.Abs(box.x - placesAt[i].x) + Mathf.Abs(box.y - placesAt[i].y) + Mathf.Abs(box.width - placesAt[i].width) < 0.5f)
                    continue;
                placesAt[i] = box;
                b.style.position = Position.Absolute;
                b.style.left = box.x;
                b.style.top = box.y;
                b.style.width = box.width;
                b.style.height = box.height;
            }
        }

        // the place itself is the stage's: under a finger it lights up
        static void DrawEmptyPlace(ICanvas2D ci, UiButton b)
        {
            if (b.IsPressed())
                ci.DrawCircle(new Vector2(ci.Size.x * 0.5f, ci.Size.y * 0.3f), ci.Size.x * 0.24f, new Color(UiKit.ACCENT.r, UiKit.ACCENT.g, UiKit.ACCENT.b, 0.3f));
        }

        /// <summary>
        /// _place_plates: "The name plates' places this frame: each under its character's feet (LobbyPlate.place; in the
        /// line-up on its platform's front rim), then, nearest the camera first (lowest on screen), a plate that would
        /// overlap one already placed or the foot's joined bar (FootBar) moves up just clear of it. In the line-up the voice pill stands
        /// beside the hero's plate (pill_place), not under it, with TALK beside it under PUSH TO TALK: a member's plate
        /// keeps clear of the two as well." Alone the pill (where it stands) is kept clear of too, and pill_place is the
        /// spot over the chat strip. `delta`: the frame (a member's speaking indicator).
        /// </summary>
        void PlacePlates(double delta)
        {
            IPanel p = panel;
            if (p == null || MainUi == null || HeroPlate == null)
                return;
            Vector2 vs = layout.size;
            if (float.IsNaN(vs.x) || float.IsNaN(vs.y) || vs.x <= 0f || vs.y <= 0f)
                vs = Viewport;                  // (not laid out yet: the canvas the lobby was built for)
            bool covered = PlatesCovered();
            Rect ub = MainUi.worldBound;
            Vector2 origin = float.IsNaN(ub.x) || float.IsNaN(ub.y) ? Vector2.zero : ub.position;
            int n = 0;
            HeroPlate.Lineup = lineupOn;
            if (HeroPlate.Place(Lineup, p, null, vs, covered, origin, delta))
                platesShown[n++] = HeroPlate;
            foreach (var kv in memberPlates)
            {
                LobbyPlate plate = kv.Value;
                plate.Lineup = lineupOn;
                if (plate.Place(Lineup, p, kv.Key, vs, covered, origin, delta) && n < platesShown.Length)
                    platesShown[n++] = plate;
            }
            // nearest the camera first: the lowest on the screen
            for (int i = 1; i < n; i++)
            {
                LobbyPlate x = platesShown[i];
                int j = i - 1;
                for (; j >= 0 && platesShown[j].At.y < x.At.y; j--)
                    platesShown[j + 1] = platesShown[j];
                platesShown[j + 1] = x;
            }
            int t = 0;
            if (FootBar != null && VisibleInTree(FootBar))
                platesTaken[t++] = ToGRect(FootBar.worldBound).Grow(4f);
            VoiceButtons pill = SocialHooks.Current?.Voice;
            bool pillOn = pill != null && pill.panel == p && UiLayout.IsVisible(pill);
            if (pillOn && !lineupOn)
                platesTaken[t++] = ToGRect(pill.worldBound);
            for (int i = 0; i < n; i++)
            {
                LobbyPlate plate = platesShown[i];
                platesShown[i] = null;
                GRect2 r = LineupRules.Resolve(new GRect2(plate.At.x, plate.At.y, plate.Size.x, plate.Size.y), platesTaken, t);
                plate.MoveTo(new Vector2(r.position.x, r.position.y), origin);
                if (t < platesTaken.Length)
                    platesTaken[t++] = r;
                if (lineupOn && plate == HeroPlate && pillOn && t < platesTaken.Length)
                    platesTaken[t++] = LineupRules.PillTaken(r, PillSize, TalkSize, pill.Talk != null && UiLayout.IsVisible(pill.Talk));
            }
            if (lineupOn && UiLayout.IsVisible(HeroPlate))
            {
                GVec2 at = LineupRules.PillBeside(new GRect2(HeroPlate.At.x, HeroPlate.At.y, HeroPlate.Size.x, HeroPlate.Size.y), PillSize);
                pillAt = new Vector2(at.x, at.y);
            }
            else if (!lineupOn)
                pillAt = SoloPillSpot();
        }

        static readonly GVec2 PillSize = new GVec2(VoiceButtons.PILL.x, VoiceButtons.PILL.y);
        static readonly GVec2 TalkSize = new GVec2(VoiceButtons.TALK.x, VoiceButtons.TALK.y);

        /// <summary>_solo_pill_spot: "Alone nothing sits on the hero (since 1.14; the plate and the pill belong to the
        /// line-up): the voice pill stands at the left over the chat strip, flush with its left edge"; null without a
        /// chat strip (laid out).</summary>
        Vector2? SoloPillSpot()
        {
            if (ChatStrip == null || ChatStrip.panel == null)
                return null;
            Rect r = ChatStrip.worldBound;
            if (float.IsNaN(r.x) || float.IsNaN(r.y) || !(r.width > 0f))
                return null;                                    // (on its panel, not laid out yet)
            GVec2 at = LineupRules.SoloPillSpot(new GVec2(r.x, r.y), PillSize);
            return new Vector2(at.x, at.y);
        }

        /// <summary>lobby_plate.gd covered(l): "Whether the lobby has a window open over the podium (the plates step
        /// aside)": WARDROBE, PROFILE, a popup or SETTINGS ("the small team-size box leaves them, as the reference
        /// does"). Allocates nothing.</summary>
        public bool PlatesCovered() => Wardrobe.IsOpenOn(this) || ProfileOpen() || Dialogs.Modal != null || FindSettings() != null;

        /// <summary>_in_drag_zone(p) with WARDROBE closed, as the lobby stands now: "in the line-up only round the hero, not
        /// over the members beside him" (LineupRules.InDragZone; alone it is InDragZone's). `p` in canvas pixels of a `vs`
        /// canvas, y down.</summary>
        public bool InDragZoneNow(Vector2 p, Vector2 vs) =>
            LineupRules.InDragZone(p.x, p.y, vs.x, vs.y, lineupOn, Lineup != null && Lineup.MemberCount > 0);

        static Color LineupColor(GColor c) => new Color(c.r, c.g, c.b, c.a);

        static GRect2 ToGRect(Rect r) => new GRect2(r.x, r.y, r.width, r.height);

        /// <summary>CanvasItem.is_visible_in_tree: the element and every one above it shown.</summary>
        static bool VisibleInTree(VisualElement e)
        {
            for (; e != null; e = e.hierarchy.parent)
                if (!UiLayout.IsVisible(e))
                    return false;
            return true;
        }
    }
}
