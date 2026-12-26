// Two team columns, BLUE and ORANGE, of slot boxes, ported from scripts/slot_panel.gd: the one control the GROUP's TEAMS popup and
// the CUSTOM ROOM share. ShowSlots(perTeam, entries) draws perTeam places a team (SOLO 1, DUO 2, SQUAD 4) and the players in
// theirs: entries [{"id", "name", "team" 0 | 1, "slot", "host", "me"}]. An empty place stays empty (no bots). The host / leader
// carries a tag (HostTag, HostWord: "LEADER" in a group, "HOST" in a room).
// Editable (the group's leader): tap a player, then a place: Moved(id, team, slot); uneven teams are fine. TakeEmpty (a room's
// player): a tap on an empty place = SlotTapped(team, slot). Kick (the room's host): SlotKick_<n> on every other player =
// KickTapped(id). Seats (a CUSTOM ROOM's page): the reference's seats instead, one numbered bar per place (a square number box
// SeatNo_<n> + the bar), a column per side with its name in its colour above; an empty place is a plain dark bar, a taken one the
// player's PlayerBanner, dimmed with AWAY in his level's place while he is in another app (an entry's "away"; not in Godot:
// Tools/ported_from/gap_away.txt). A tap: an empty place = SlotTapped, another player's = PlayerTapped, your own nothing.
// The decisions are SlotSeats' (Server/RoomPrize.cs), held by tests.
// Node names: SlotPanel, SlotTeam_<0|1>, Slot_<team>_<i>, SlotKick_<n> (n = team * per_team + i), SeatNo_<n>, SeatAway_<n> (its
// number), HostTag.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed class SlotPanel : UiBox
    {
        public const float SEAT_H = 56f;                           // RoomPage.SEAT_H: a seat's bar: a touch target
        public static readonly Color[] TEAM_COLORS = { new Color(0.106f, 0.569f, 0.851f), new Color(0.95f, 0.47f, 0.13f) };

        public event Action<string, int, int> Moved;
        public event Action<int, int> SlotTapped;
        public event Action<string> KickTapped;
        public event Action<string> PlayerTapped;

        public bool Editable;
        public bool TakeEmpty;
        public bool Kick;
        public string HostWord = "LEADER";
        public bool Seats;
        /// <summary>The player the leader tapped (moves with the next tap).</summary>
        public string Picked = "";
        int per = 1;
        List<GDict> entries = new List<GDict>();

        public SlotPanel() : base(false)
        {
            name = "SlotPanel";
            Separation = 18;
            Alignment = AlignmentMode.Center;
        }

        /// <summary>The players a team for a team size: SOLO 1, DUO 2, SQUAD 4.</summary>
        public static int PlacesFor(long teamSize) => SlotSeats.PlacesFor(teamSize);

        /// <summary>Who sits where: "&lt;team&gt;_&lt;slot&gt;" to the entry.</summary>
        public static Dictionary<string, GDict> SeatMap(IEnumerable<GDict> entries) => SlotSeats.SeatMap(entries);

        public void ShowSlots(int perTeam, IEnumerable<GDict> entriesIn)
        {
            per = Math.Max(perTeam, 1);
            entries = new List<GDict>(entriesIn);
            if (Picked != "" && !entries.Exists(e => GV.Str(e.Get("id", "")) == Picked))
                Picked = "";
            Clear();
            Dictionary<string, GDict> taken = SlotSeats.SeatMap(entries);
            for (int t = 0; t < 2; t++)
            {
                var col = new UiBox(true) { name = "SlotTeam_" + t, Separation = Seats ? 8 : 6 };
                if (Seats)
                    UiLayout.SetSizeFlagsHorizontal(col, UiLayout.SIZE_EXPAND_FILL);
                AddChild(col);
                col.AddChild(UiKit.Label(SlotSeats.TEAM_NAMES[t], Seats ? 17 : 18, TEAM_COLORS[t], "heavy"));
                for (int i = 0; i < per; i++)
                {
                    taken.TryGetValue(SlotSeats.Key(t, i), out GDict e);
                    col.AddChild(Seats ? SeatRow(t, i, e) : SlotRow(t, i, e));
                }
            }
            Sort();
        }

        VisualElement SlotRow(int t, int i, GDict e)
        {
            var row = new UiBox(false) { Separation = 6 };
            var b = new UiButton { name = "Slot_" + t + "_" + i };
            b.CustomMinimumSize = new Vector2(SlotSeats.SLOT_W, UiKit.TOUCH_MIN);
            UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_EXPAND_FILL);
            bool filled = e != null && !e.IsEmpty();
            string id = filled ? GV.Str(e.Get("id", "")) : "";
            bool lit = filled && id == Picked;
            Color edge = lit ? UiKit.ACCENT : UiColor.WithAlpha(TEAM_COLORS[t], filled ? 0.7f : 0.3f);
            Color bg = filled ? UiColor.WithAlpha(TEAM_COLORS[t], 0.22f) : new Color(0f, 0f, 0f, 0.4f);
            StyleBox st = UiKit.Chamfer(bg, 8, lit ? 3 : 1, edge, 8f, new[] { "br" });
            foreach (string s in new[] { "normal", "focus", "hover", "pressed", "hover_pressed", "disabled" })
                b.AddThemeStyleboxOverride(s, st);
            var h = new UiBox(false) { Separation = 8, pickingMode = PickingMode.Ignore };
            UiKit.Anchor(h, 0f, 0f, 1f, 1f, 12f, 0f, -8f, 0f);
            b.Add(h);
            string who = filled ? GV.Str(e.Get("name", "PLAYER")) + (GV.Truthy(e.Get("me", false)) ? "  (YOU)" : "") : "EMPTY";
            Label l = UiKit.Ellipsis(UiKit.Label(who, 19, filled ? UiKit.TEXT : UiKit.TEXT_DIM, filled ? "heavy" : "bold"));
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiLayout.SetSizeFlagsHorizontal(l, UiLayout.SIZE_EXPAND_FILL);
            h.AddChild(l);
            if (filled && GV.Truthy(e.Get("host", false)))
            {
                UiPanelBox tag = Plate("HostTag", UiKit.Label(HostWord, 17, UiKit.INK, "heavy"), UiKit.Chamfer(UiKit.ACCENT, 4, 0, Color.clear, 4f, new[] { "br" }));
                UiLayout.SetSizeFlagsVertical(tag, UiLayout.SIZE_SHRINK_CENTER);
                h.AddChild(tag);
            }
            int tt = t, ii = i;
            b.Pressed += () => OnSlot(tt, ii);
            row.AddChild(b);
            if (Kick && filled && !GV.Truthy(e.Get("me", false)) && !GV.Truthy(e.Get("host", false)))
            {
                UiButton k = UiKit.Button("KICK", 17, "danger", new Vector2(84f, UiKit.TOUCH_MIN));
                k.name = "SlotKick_" + (t * per + i);
                k.Pressed += () => KickTapped?.Invoke(id);
                row.AddChild(k);
            }
            return row;
        }

        /// <summary>A label on a StyleBox plate (a label's own style takes no border or corners): the box is the panel, its margins the padding.</summary>
        static UiPanelBox Plate(string name, Label inner, StyleBox box)
        {
            var plate = new UiPanelBox { name = name, pickingMode = PickingMode.Ignore, Panel = box };
            UiKit.SetPadding(plate, box);
            plate.Add(inner);
            return plate;
        }

        /// <summary>The place of a player who is in another app: his banner dimmed, and AWAY at its right end.</summary>
        static void AwayMark(VisualElement bar, string nodeName)
        {
            bar.Add(UiKit.FullRect(new UiColorRect { Color = new Color(0f, 0f, 0f, 0.4f), pickingMode = PickingMode.Ignore }));
            Label word = UiKit.Label(RoomTexts.AWAY, 17, UiKit.INK, "heavy");
            word.style.unityTextAlign = TextAnchor.MiddleCenter;
            word.style.flexGrow = 1f;
            UiPanelBox tag = Plate(nodeName, word, UiKit.Chamfer(UiKit.ACCENT, 4, 0, Color.clear, 4f, new[] { "br" }));
            UiKit.Anchor(tag, 1f, 0.5f, 1f, 0.5f, -63f, -19f, -5f, 19f);
            bar.Add(tag);
        }

        /// <summary>A room's seat: the number box and the bar; a taken bar shows the player's banner.</summary>
        VisualElement SeatRow(int t, int i, GDict e)
        {
            var row = new UiBox(false) { Separation = 4 };
            int n = t * per + i + 1;
            Label num = UiKit.Label(n.ToString(System.Globalization.CultureInfo.InvariantCulture), 22, UiKit.TEXT, "number");
            num.style.unityTextAlign = TextAnchor.MiddleCenter;
            num.style.flexGrow = 1f;
            UiPanelBox no = Plate("SeatNo_" + n, num, UiKit.Box(new Color(0.03f, 0.03f, 0.035f, 0.92f), 0, 1, new Color(1f, 1f, 1f, 0.12f), 0f));
            UiLayout.SetCustomMinimumSize(no, new Vector2(SEAT_H, SEAT_H));
            row.AddChild(no);
            var b = new UiButton { name = "Slot_" + t + "_" + i };
            b.CustomMinimumSize = new Vector2(0f, SEAT_H);
            UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_EXPAND_FILL);
            b.style.overflow = Overflow.Hidden;
            bool filled = e != null && !e.IsEmpty();
            StyleBox empty = UiKit.Box(new Color(0.03f, 0.03f, 0.035f, 0.7f), 0, 1, new Color(1f, 1f, 1f, 0.1f), 0f);
            StyleBox press = UiKit.Box(new Color(1f, 1f, 1f, 0.1f), 0, 1, UiColor.WithAlpha(UiKit.ACCENT, 0.6f), 0f);
            if (filled)
            {
                empty = new StyleBoxEmpty();
                press = UiKit.Box(new Color(1f, 1f, 1f, 0.12f), 0, 0, Color.clear, 0f);     // (slot_panel.gd: a pressed seat is lit)
            }
            foreach (string s in new[] { "normal", "focus", "hover", "disabled" })
                b.AddThemeStyleboxOverride(s, empty);
            foreach (string s in new[] { "pressed", "hover_pressed" })
                b.AddThemeStyleboxOverride(s, press);
            if (filled)
            {
                GDict info = BannerLook.FromMember(new GDict { ["id"] = e.Get("id", ""), ["name"] = e.Get("name", ""), ["me"] = e.Get("me", false),
                    ["leader"] = e.Get("host", false), ["lk"] = e.Get("lk", new List<object>()) });
                bool away = GV.Truthy(e.Get("away", false));
                if (away)
                {
                    info["level"] = 0L;             // (AWAY stands where his level and his talking mark are)
                    info["id"] = "";
                }
                PlayerBanner ban = PlayerBanner.Make(info, 0f, SEAT_H);
                UiKit.Anchor(ban, 0f, 0f, 1f, 1f);
                b.Add(ban);
                if (away)
                {
                    ban.NameLabel.style.marginRight = 68f;
                    AwayMark(b, "SeatAway_" + n);
                }
            }
            int tt = t, ii = i;
            b.Pressed += () => OnSlot(tt, ii);
            row.AddChild(b);
            return row;
        }

        /// <summary>
        /// slot_panel.gd rules_strip: the room's rules for its lobby: the room's name and a strip of tags (FIRST TO 5, HP 100, ONE GUN...:
        /// RoomRules.Lines): node "RoomRules" with "RoomName" and "RuleTag_&lt;n&gt;", the first tag on yellow.
        /// </summary>
        public static VisualElement RulesStrip(GDict rules, bool team)
        {
            var box = new VisualElement { name = "RoomRules" };
            box.style.flexDirection = FlexDirection.Row;
            box.style.flexWrap = Wrap.Wrap;
            GDict s = Core.Rules.RoomRules.Sanitize(rules);
            if (GV.Str(s.Get("name", "")) != "")
            {
                Label nm = UiKit.Label(GV.Str(s["name"]), 19, UiKit.TEXT, "heavy");
                nm.name = "RoomName";
                nm.style.marginRight = 8f;
                nm.style.marginBottom = 6f;
                box.Add(nm);
            }
            int n = 0;
            foreach (string t in Core.Rules.RoomRules.Lines(s, team))
            {
                Label tag = UiKit.Label(t, 17, n == 0 ? UiKit.INK : UiKit.TEXT, "heavy");
                tag.name = "RuleTag_" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
                StyleBoxFlat ts = UiKit.Chamfer(n == 0 ? UiKit.ACCENT : new Color(1f, 1f, 1f, 0.12f), 5, 0, Color.clear, 12f, new[] { "br" });
                ts.ContentMarginTop = 5f;
                ts.ContentMarginBottom = 5f;
                UiKit.SetLabelStyle(tag, ts);
                tag.style.marginRight = 8f;
                tag.style.marginBottom = 6f;
                box.Add(tag);
                n++;
            }
            return box;
        }

        /// <summary>A tap on a place: the leader picks a player, then the place they go to; a room's player takes an empty place.</summary>
        public void OnSlot(int t, int i)
        {
            UiKit.Play("ui_click", -4.0);
            Dictionary<string, GDict> map = SlotSeats.SeatMap(entries);
            map.TryGetValue(SlotSeats.Key(t, i), out GDict e);
            GDict mine = entries.Find(x => GV.Str(x.Get("id", "")) == Picked);
            switch (SlotSeats.OnSlot(Editable, TakeEmpty, Seats, Picked, e, mine, t, i))
            {
                case SlotSeats.Tap.Move:
                    string id = Picked;
                    Picked = "";
                    Moved?.Invoke(id, t, i);
                    ShowSlots(per, entries);
                    break;
                case SlotSeats.Tap.Pick:
                    Picked = GV.Str(e.Get("id", ""));
                    ShowSlots(per, entries);
                    break;
                case SlotSeats.Tap.TakeEmpty:
                    SlotTapped?.Invoke(t, i);
                    break;
                case SlotSeats.Tap.PlayerTapped:
                    PlayerTapped?.Invoke(GV.Str(e.Get("id", "")));
                    break;
                default:
                    // editable with a player picked, tapped on its own place: it is let go (_on_slot: picked = "", redraw)
                    if (Editable && Picked != "")
                    {
                        Picked = "";
                        ShowSlots(per, entries);
                    }
                    break;
            }
        }
    }
}
