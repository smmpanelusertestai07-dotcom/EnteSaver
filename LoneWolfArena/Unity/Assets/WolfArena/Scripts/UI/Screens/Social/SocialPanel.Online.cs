// The friends who are online now, up to three of them, as small pictures over the social panel's arrow at the lobby's right edge (not in
// Godot): one tap asks a friend into the team, and his picture says how the question stands (SentInvites), as his row in the panel does.
// Nothing is there when no friend is online, or when this player cannot ask anybody now. The pictures are looked for again only when
// something has changed, and each stays in its place as long as it stands; a frame allocates nothing.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.UI
{
    public sealed partial class SocialPanel
    {
        sealed class Face
        {
            public UiButton Button;
            public Canvas2D Canvas;
            public string Id = "", Name = "", Avatar = "";
            public SentInvites.State Sent;
            public float Line;
            public bool Down;
        }

        /// <summary>A mark on a picture: how far in its corner it sits, and its radius.</summary>
        const float MARK_IN = 5f, MARK_R = 11f;

        readonly Face[] faces = new Face[LobbyChatRules.FACES];
        bool facesDue;
        int facesSent = -1;

        /// <summary>A window of the lobby lies over the right edge (the team-size box): the arrow and the pictures are not shown.</summary>
        public bool Covered { get; set; }

        /// <summary>The friend whose picture is shown at place `i`, 0 next to the arrow ("" nobody).</summary>
        public string FaceId(int i) => faces[i] != null && UiLayout.IsVisible(faces[i].Button) ? faces[i].Id : "";

        void BuildFaces(VisualElement edge)
        {
            for (int i = 0; i < faces.Length; i++)
            {
                var f = new Face
                {
                    Button = new UiButton { name = "OnlineFriend" + i, focusable = false },
                    Canvas = new Canvas2D { name = "OnlineFriendDraw" + i },
                };
                foreach (string st in UiButton.STYLE_NAMES)
                    f.Button.AddThemeStyleboxOverride(st, new StyleBoxEmpty());
                f.Canvas.Draw += ci => DrawFace(ci, f);
                f.Button.Add(f.Canvas);
                float bottom = LobbyChatRules.DOCK_TOP - i * LobbyChatRules.FACE_STEP;
                UiKit.Anchor(f.Button, 1f, 0.5f, 1f, 0.5f, -LobbyChatRules.DOCK_W, bottom - LobbyChatRules.FACE_STEP, 0f, bottom);
                f.Button.Pressed += () => TapFace(f);
                UiLayout.SetVisible(f.Button, false);
                edge.Add(f.Button);
                faces[i] = f;
            }
            facesDue = true;
            Link.PeersChanged += OnFacesDue;
            Link.DirectoryChanged += OnFacesDue;
            Link.FriendsChanged += OnFacesDue;
            Link.GroupChanged += OnFacesDue;
        }

        void UnbuildFaces()
        {
            if (faces[0] == null)
                return;
            Link.PeersChanged -= OnFacesDue;
            Link.DirectoryChanged -= OnFacesDue;
            Link.FriendsChanged -= OnFacesDue;
            Link.GroupChanged -= OnFacesDue;
            Array.Clear(faces, 0, faces.Length);
        }

        void OnFacesDue() => facesDue = true;

        void TapFace(Face f)
        {
            if (f.Id.Length == 0 || f.Sent != SentInvites.State.None)
                return;                         // (he is asked already: his answer comes)
            UiKit.Play("ui_click", -4.0);
            s.Env.AskFriendToGroup?.Invoke(f.Id, f.Name);
        }

        /// <summary>Each frame; `here`: the arrow is shown.</summary>
        void StepFaces(bool here)
        {
            if (faces[0] == null)
                return;
            SentInvites sent = s.Team.Sent;
            if (facesDue || sent.Changes != facesSent)
            {
                facesDue = false;
                facesSent = sent.Changes;
                FillFaces(sent);
            }
            for (int i = 0; i < faces.Length; i++)
            {
                Face f = faces[i];
                bool on = here && f.Id.Length != 0;
                if (UiLayout.IsVisible(f.Button) != on)
                    UiLayout.SetVisible(f.Button, on);
                if (!on)
                    continue;
                float line = Mathf.Ceil(LobbyChatRules.FACE * sent.Share(f.Id));
                bool down = f.Button.IsPressed();
                if (line == f.Line && down == f.Down)
                    continue;
                f.Line = line;
                f.Down = down;
                f.Canvas.QueueRedraw();
            }
        }

        // who may be asked now: online, not in a match, not in the team. Those who are shown stay where they are.
        void FillFaces(SentInvites sent)
        {
            List<string> mates = Link.GroupMemberIds();
            GDict friends = Game.Profile.Get("friends") as GDict;
            bool may = friends != null && Link.IsGroupLeader() && (!Link.InGroup() || mates.Count < Link.GroupMax);
            var ids = new List<string>();
            if (may)
            {
                for (int i = 0; i < faces.Length; i++)
                    if (CanAsk(faces[i].Id, friends, mates))
                        ids.Add(faces[i].Id);
                int stay = ids.Count;
                foreach (string id in friends.Keys())
                    if (CanAsk(id, friends, mates) && !ids.Contains(id))
                        ids.Add(id);
                ids.Sort(stay, ids.Count - stay, Comparer<string>.Create((a, b) => string.CompareOrdinal(NameOf(friends, a), NameOf(friends, b))));
            }
            for (int i = 0; i < faces.Length; i++)
            {
                Face f = faces[i];
                f.Id = i < ids.Count ? ids[i] : "";
                f.Name = f.Id.Length != 0 ? NameOf(friends, f.Id) : "";
                f.Avatar = GV.Str(Link.Directory.Get(f.Id) is GDict card ? card.Get("avatar", GameState.DEFAULT_PROFILE["avatar"])
                    : GameState.DEFAULT_PROFILE["avatar"]);
                f.Sent = sent.Of(f.Id);
                f.Line = -1f;                   // (drawn again)
            }
        }

        bool CanAsk(string id, GDict friends, List<string> mates) =>
            id.Length != 0 && friends.Has(id) && Link.Peers.Has(id) && !Link.PeerInMatch(id) && !mates.Contains(id) && !Game.IsBlocked(id);

        static string NameOf(GDict friends, string id) => friends.Get(id) is GDict f ? GV.Str(f.Get("name", "")) : "";

        void DrawFace(ICanvas2D ci, Face f)
        {
            const float S = LobbyChatRules.FACE;
            var r = new Rect(Mathf.Round((ci.Size.x - S) * 0.5f), Mathf.Round((ci.Size.y - S) * 0.5f), S, S);
            ci.DrawRect(r, UiKit.INK);
            Lobby.DrawAvatar(ci, f.Avatar, new Rect(r.x + 2f, r.y + 2f, S - 4f, S - 4f));
            bool asked = f.Sent == SentInvites.State.Asked;
            Color edge = f.Sent != SentInvites.State.None ? SocialTexts.ASKED_MARIGOLD : f.Down ? UiKit.ACCENT : UiColor.WithAlpha(UiKit.TEXT, 0.85f);
            ci.DrawRect(r, edge, false, 2f);
            var c = new Vector2(r.xMax - MARK_IN, r.yMax - MARK_IN);
            if (asked)
            {
                // three dots, and the line that shows how long he still has
                ci.DrawRect(new Rect(r.x, r.yMax - 17f, S, 17f), UiColor.WithAlpha(UiKit.INK, 0.82f));
                for (int i = -1; i <= 1; i++)
                    HudDraw.Disk(ci, new Vector2(r.center.x + i * 10f, r.yMax - 10f), 2.6f, UiKit.TEXT);
                ci.DrawRect(new Rect(r.x, r.yMax - 4f, Mathf.Max(f.Line, 0f), 4f), SocialTexts.ASKED_MARIGOLD);
                return;
            }
            bool no = f.Sent == SentInvites.State.Declined;
            HudDraw.Disk(ci, c, MARK_R, no ? SocialTexts.ASKED_MARIGOLD : UiKit.ACCENT);
            if (no)
            {
                ci.DrawLine(c + new Vector2(-4f, -4f), c + new Vector2(4f, 4f), UiKit.INK, 3f);
                ci.DrawLine(c + new Vector2(-4f, 4f), c + new Vector2(4f, -4f), UiKit.INK, 3f);
            }
            else
            {
                ci.DrawRect(new Rect(c.x - 6f, c.y - 1.5f, 12f, 3f), UiKit.INK);
                ci.DrawRect(new Rect(c.x - 1.5f, c.y - 6f, 3f, 12f), UiKit.INK);
            }
        }

        /// <summary>The picture at place `i` drawn on `ci` (tests read it from a recording canvas).</summary>
        public void PaintFace(ICanvas2D ci, int i) => DrawFace(ci, faces[i]);
    }
}
