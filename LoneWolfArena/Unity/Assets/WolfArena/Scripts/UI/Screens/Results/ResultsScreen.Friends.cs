// A friend out of a match (not in the Godot game, which had one ADD FRIEND for the enemy): in a team's tables every other real player
// whose account the match knew has a plus at the end of his row. A tap sends the friend request the player card sends, and the plus
// becomes a tick. A friend and a blocked player have none. REPORT stands beside it, a flag of the same size.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;

namespace WolfArena.UI
{
    public sealed partial class ResultsScreen
    {
        /// <summary>The accounts with a plus on their own row, and its buttons.</summary>
        readonly Dictionary<string, UiButton> rowFriends = new Dictionary<string, UiButton>(StringComparer.Ordinal);

        /// <summary>The team tables' rows have a place for it (an "AddRow" on each TeamRow_i whose player can be asked).</summary>
        bool RowFriends => rowFriends.Count > 0;

        /// <summary>The account the plus on a team table's row is for: another real player's whose id the match's view was told, neither a
        /// friend nor blocked ("": none).</summary>
        string FriendIdOf(GDict row)
        {
            if (game == null || GV.Truthy(row.Get("me", false)) || GV.Truthy(row.Get("bot", false)))
                return "";
            string id = GV.Str(row.Get(ROW_ID_KEY, ""));
            return CanReport(id) && !game.IsFriend(id) && !game.IsBlocked(id) ? id : "";      // (CanReport: a player's, not this phone's own)
        }

        /// <summary>That row's plus, or the tick of one who was asked already (null: none).</summary>
        UiButton FriendButtonOf(GDict row)
        {
            string id = FriendIdOf(row);
            if (id == "")
                return null;
            bool asked = Cl() != null && Cl().FriendAsked(id);
            UiButton b = RowButton("AddRow", asked ? "dark" : "light", asked ? (Action<ICanvas2D>)DrawAsked : DrawPlus);
            b.Disabled = asked;
            b.Pressed += () => AskFriend(id);
            rowFriends[id] = b;
            return b;
        }

        /// <summary>The friend request to `id`; everything that asks for him says that it went.</summary>
        void AskFriend(string id)
        {
            Cloud cl = Cl();
            if (cl == null || !cl.RequestFriend(id))
            {
                if (status == null)
                    MakeStatus();
                Say("COULD NOT SEND THE FRIEND REQUEST: TRY AGAIN", UiKit.BAD);
                return;
            }
            UiKit.Play("ui_click", -4.0);
            Asked(id);
        }

        void Asked(string id)
        {
            if (friend != null && !friend.Disabled && id == enemyId)
            {
                friend.text = "REQUEST SENT";
                friend.Disabled = true;
            }
            if (!rowFriends.TryGetValue(id, out UiButton b) || b == null || b.Disabled)
                return;
            b.Disabled = true;
            var on = b.Q<Canvas2D>("AddRowDraw");
            on.Draw -= DrawPlus;
            on.Draw += DrawAsked;
            on.QueueRedraw();
        }

        // a button at the end of a row: a sign, no word
        static UiButton RowButton(string node, string style, Action<ICanvas2D> sign)
        {
            UiButton b = UiKit.Button("", 14, style, ON_ROW);
            b.name = node;
            var on = new Canvas2D { name = node + "Draw", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(on);
            on.Draw += sign;
            b.Add(on);
            return b;
        }

        static void DrawPlus(ICanvas2D ci)
        {
            Vector2 c = ci.Size * 0.5f;
            ci.DrawRect(new Rect(c.x - 11f, c.y - 2.5f, 22f, 5f), UiKit.INK);
            ci.DrawRect(new Rect(c.x - 2.5f, c.y - 11f, 5f, 22f), UiKit.INK);
        }

        static readonly Vector2[] askedPts = new Vector2[3];

        static void DrawAsked(ICanvas2D ci) => LobbyPlate.DrawTick(ci, ci.Size * 0.5f, 24f, UiKit.ACCENT_LINE, askedPts);

        static readonly Vector2[] flagPts = new Vector2[5];

        static void DrawFlag(ICanvas2D ci)
        {
            Vector2 c = ci.Size * 0.5f + new Vector2(-8f, 0f);
            ci.DrawRect(new Rect(c.x - 1.5f, c.y - 13f, 3f, 26f), UiKit.TEXT);
            flagPts[0] = c + new Vector2(1.5f, -12f);
            flagPts[1] = c + new Vector2(20f, -12f);
            flagPts[2] = c + new Vector2(14.5f, -5f);
            flagPts[3] = c + new Vector2(20f, 2f);
            flagPts[4] = c + new Vector2(1.5f, 2f);
            ci.DrawColoredPolygon(flagPts, UiKit.TEXT);
        }

        /// <summary>A sign's place at a row's end (null: nobody there, the place stays empty and the numbers under their headings).</summary>
        static VisualElement RowPlace(UiButton b)
        {
            var place = new VisualElement { pickingMode = PickingMode.Ignore };
            place.style.alignItems = Align.FlexEnd;
            if (b != null) place.Add(b);
            return Share(place, 0f, ROW_W);
        }
    }
}
