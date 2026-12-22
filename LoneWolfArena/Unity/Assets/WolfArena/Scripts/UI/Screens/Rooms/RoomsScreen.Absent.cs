// The host's page of a PAID room: the players who paid for it and are not in it (not in Godot: Tools/ported_from/gap_money.txt KICK
// IN A PAID ROOM). Each of them holds one of its places on the game's server, so the page names them in one bar under the seats, and
// each can be put out as a player in the room can: one alone by a tap on the bar, more of them from the list it opens. Who paid is
// the server's (IRoomsServer.FetchRoll), asked as the page opens and every RoomTexts.POLL_S while it shows; one who just paid is on
// the way in and is named only after RoomTexts.ABSENT_AFTER_MS.
// Node names: RoomAbsent (RoomAbsentText), AbsentList (AbsentName_<n>, AbsentKick_<n>).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed partial class RoomsScreen
    {
        UiButton rAbsent;               // the bar under the seats (null: a player's page, or none built)
        Label rAbsentText;
        string rollTid = "";            // the hosted paid room the list is of ("" none)
        long rollAt;                    // when the server is asked again (ticks)
        bool rollOut;                   // an ask is under way
        List<GDict> roll = new List<GDict>();                                       // who paid: {id, name}, the server's last word
        readonly List<GDict> absent = new List<GDict>();                            // of them, those named now
        readonly Dictionary<string, long> awaySince = new Dictionary<string, long>(StringComparer.Ordinal);
        readonly HashSet<string> putOut = new HashSet<string>(StringComparer.Ordinal);     // KICKed from this room here

        /// <summary>The players named in the bar now (tests).</summary>
        public IReadOnlyList<GDict> AbsentNow => absent;

        void AbsentBar(UiBox v)
        {
            rAbsent = new UiButton { name = "RoomAbsent", focusable = false };
            rAbsent.CustomMinimumSize = new Vector2(0f, UiKit.TOUCH_MIN);
            StyleBox bar = UiKit.Chamfer(new Color(0.05f, 0.045f, 0.055f, 0.9f), 8, 1, UiColor.WithAlpha(UiKit.BAD, 0.55f), 0f, new[] { "br" });
            foreach (string s in UiButton.STYLE_NAMES)
                if (s != "focus")
                    rAbsent.AddThemeStyleboxOverride(s, bar);
            var h = new UiBox(false) { Separation = 12, pickingMode = PickingMode.Ignore };
            UiKit.Anchor(h, 0f, 0f, 1f, 1f, 14f, 0f, -14f, 0f);
            rAbsent.Add(h);
            rAbsentText = UiKit.Ellipsis(UiKit.Label("", 17, UiKit.TEXT, "bold"));
            rAbsentText.name = "RoomAbsentText";
            rAbsentText.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiLayout.SetSizeFlagsHorizontal(rAbsentText, UiLayout.SIZE_EXPAND_FILL);
            rAbsentText.style.flexBasis = 0f;        // (an ellipsis label's minimum width is 0 in Godot: many names are cut, KICK keeps its place)
            h.AddChild(rAbsentText);
            Label kick = UiKit.Label("KICK", 18, UiColor.Lightened(UiKit.BAD, 0.2f), "heavy");
            kick.style.unityTextAlign = TextAnchor.MiddleRight;
            h.AddChild(kick);
            rAbsent.Pressed += OnAbsentBar;
            rAbsent.style.display = DisplayStyle.None;
            v.AddChild(rAbsent);
        }

        /// <summary>A refresh of the room's page: `paid` its challenge while this phone hosts it and it has not started ({} else),
        /// `members` who sits in it.</summary>
        void FollowAbsent(GDict paid, List<GDict> members)
        {
            string tid = rAbsent != null && paid != null && GV.Str(paid.Get("role", "")) == "host" ? GV.Str(paid.Get("tid", "")) : "";
            if (tid != rollTid)
            {
                rollTid = tid;
                rollAt = 0;
                rollOut = false;
                roll = new List<GDict>();
                awaySince.Clear();
                putOut.Clear();
            }
            long now = env.Ticks();
            if (tid != "" && !rollOut && now >= rollAt)
            {
                rollOut = true;
                rollAt = now + RoomTexts.POLL_S * 1000;
                server.FetchRoll((ok, got) =>
                {
                    if (rollTid != tid)
                        return;
                    rollOut = false;
                    if (ok && got != null)
                        roll = got;
                });
            }
            absent.Clear();
            foreach (GDict p in roll)
            {
                string id = GV.Str(p.Get("id", ""));
                if (putOut.Contains(id) || members.Exists(m => GV.Str(m.Get("id", "")) == id))
                {
                    awaySince.Remove(id);
                    continue;
                }
                if (!awaySince.TryGetValue(id, out long since))
                    awaySince[id] = since = now;
                if (now - since >= RoomTexts.ABSENT_AFTER_MS)
                    absent.Add(p);
            }
            if (rAbsent == null)
                return;
            rAbsent.style.display = absent.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (absent.Count > 0)
                rAbsentText.text = RoomTexts.AbsentText(string.Join(", ", absent.ConvertAll(p => GV.Str(p.Get("name", "PLAYER")))));
        }

        void OnAbsentBar()
        {
            UiKit.Play("ui_click", -4.0);
            if (absent.Count == 1)
            {
                AskKick(GV.Str(absent[0]["id"]));
                return;
            }
            UiBox v = OpenPopup(RoomTexts.ABSENT_TITLE, 760f, null);
            popup.name = "AbsentList";
            UiBox row = null;
            for (int i = 0; i < absent.Count; i++)
            {
                string id = GV.Str(absent[i]["id"]), n = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (i % 2 == 0)
                {
                    row = HBox(18);
                    v.AddChild(row);
                }
                UiBox one = HBox(10);
                UiLayout.SetSizeFlagsHorizontal(one, UiLayout.SIZE_EXPAND_FILL);
                one.style.flexBasis = 0f;            // (the two share the row equally)
                row.AddChild(one);
                Label name = UiKit.Ellipsis(UiKit.Label(GV.Str(absent[i].Get("name", "PLAYER")), 19, UiKit.TEXT, "heavy"));
                name.name = "AbsentName_" + n;
                name.style.unityTextAlign = TextAnchor.MiddleLeft;
                UiLayout.SetSizeFlagsHorizontal(name, UiLayout.SIZE_EXPAND_FILL);
                name.style.flexBasis = 0f;
                one.AddChild(name);
                one.AddChild(CardButton("AbsentKick_" + n, "KICK", "danger", 110f, () => AskKick(id)));
            }
            if (absent.Count % 2 != 0 && row != null)
                row.AddChild(Gap());
            v.AddChild(ButtonRow("CLOSE", Back, null, null, null, 0f, null));
        }

        /// <summary>The host's KICK went: out of the relay's room (Cloud.KickFromGroup) and, in a paid room, of the game server's,
        /// where the fee goes back (ServerApi.KickPaid).</summary>
        void PutOut(string id)
        {
            link.KickFromGroup(id);
            if (server.RoomPaid().IsEmpty())
                return;
            putOut.Add(id);
            server.KickPaid(id);
            RefreshRoomPage();
        }

        /// <summary>The name of the player `id`: in the room, else among those who paid.</summary>
        string NameOf(string id)
        {
            GDict p = MemberOf(id) ?? roll.Find(x => GV.Str(x.Get("id", "")) == id);
            return p != null ? GV.Str(p.Get("name", "PLAYER")) : "PLAYER";
        }
    }
}
