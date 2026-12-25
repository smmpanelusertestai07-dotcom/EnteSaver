// A player's BANNER, ported from scripts/player_banner.gd: their name card's art filling the strip, darkened enough for white
// text, their profile picture (the DP) in a square at the left, their name and level. One component for every place a player
// shows as a banner on the CUSTOM ROOM pages (the room's top bar, its seats, the list and create pages' own strip).
// Make(info, w, h): info {"name", "avatar", "banner", "level" or "xp"} plus, optional: "style" "strip" (default: the DP, the
// name over a thin XP line, the level in a badge on the DP) or "seat" (a room's place: the DP, the name centred, the level at
// the right end); "me" the name in yellow; "host" a small solid yellow triangle in the bottom-left corner; "id" the player's id
// (VoiceButtons' SpeakingMark: the talking / muted mark at the right, seats only).
// A missing or unknown banner or picture shows the defaults; a level of 0 or none shows no level.
// Node names: PlayerBanner, PlayerBannerName (the name's Label), HostTag (the host's corner).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed class PlayerBanner : VisualElement
    {
        public static readonly Color DIM = new Color(0f, 0f, 0f, 0.5f);          // over the whole art: white text reads on any banner
        public static readonly Color SIDE_DIM = new Color(0f, 0f, 0f, 0.82f);    // the left part, under the picture and the name, darker still

        public GDict Info { get; private set; }
        public BannerLook Look { get; private set; }
        public Label NameLabel { get; private set; }
        public bool Seat { get; private set; }
        readonly Canvas2D canvas;
        float height;

        PlayerBanner()
        {
            name = "PlayerBanner";
            pickingMode = PickingMode.Ignore;
            style.overflow = Overflow.Hidden;                   // clip_contents
            canvas = new Canvas2D { name = "PlayerBannerArt" };
            canvas.Draw += ci => Paint(ci, ci.Size, Look, Info, Seat, Padding(Seat), height - Padding(Seat) * 2f);
            Add(canvas);
        }

        static float Padding(bool seat) => seat ? 4f : 5f;

        /// <summary>This phone's own player as banner info (the profile's name, picture, banner and xp).</summary>
        public static GDict Mine(GameState game)
        {
            GDict p = game.Profile;
            return new GDict { ["name"] = GV.Str(p.Get("name", "")), ["avatar"] = GV.Str(p.Get("avatar", "")), ["banner"] = GV.Str(p.Get("banner", "")),
                ["xp"] = GV.Int(p.Get("xp", 0L)), ["me"] = true };
        }

        /// <summary>A room's player (Cloud.group_members: "lk" [picture, banner, level]) as banner info for their seat.</summary>
        public static GDict FromMember(GDict m) => BannerLook.FromMember(m);

        /// <summary>A banner `w` x `h` (w 0: as wide as its parent makes it) for `info`, the names and pictures cleaned by `game` (the app's GameState when null).</summary>
        public static PlayerBanner Make(GDict info, float w, float h, GameState game = null)
        {
            game ??= Services.TryGet<GameState>(out var g) ? g : null;
            var b = new PlayerBanner { Info = info, height = h };
            if (w > 0f)
                b.style.width = w;
            b.style.height = h;
            b.style.minWidth = w;
            b.style.minHeight = h;
            b.Build(game);
            return b;
        }

        void Build(GameState game)
        {
            Func<string, string> clean = game != null ? game.CleanName : (s => s.Trim());
            ICollection<string> avatars = game != null ? game.AvatarIds() : new List<string>();
            Look = BannerLook.Of(Info, clean, avatars);
            Seat = GV.Str(Info.Get("style", "strip")) == "seat";
            float h = height;
            float pad = Padding(Seat);
            float dp = h - pad * 2f;
            bool me = GV.Truthy(Info.Get("me", false));
            NameLabel = UiKit.Ellipsis(UiKit.Outlined(UiKit.Label(Look.Name, Seat ? 20 : 19, me ? UiKit.ACCENT : UiKit.TEXT, "heavy"), 3, new Color(0f, 0f, 0f, 0.55f)));
            NameLabel.name = "PlayerBannerName";
            NameLabel.style.unityTextAlign = Seat ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            if (Seat)
                UiKit.Anchor(NameLabel, 0f, 0f, 1f, 1f, pad + dp + 10f, 0f, -(Look.Level > 0 ? 64f : 30f), 0f);   // the name centred between the picture and the level
            else
                UiKit.Anchor(NameLabel, 0f, 0f, 1f, 0f, pad + dp + 12f, 2f, -10f, h - 14f);
            Add(NameLabel);
            string id = GV.Str(Info.Get("id", ""));
            if (Seat && id != "" && !VoiceButtons.Voice.IsMuted(id))
            {
                // (talking, as the voice channel's rows show it) [sp-voice] this phone's own seat: its own voice going out
                // (NetVoice.ME: the account id never hears its own frames back)
                var mark = new SpeakingMark(me ? WolfArena.Net.Protocol.NetVoice.ME : id);
                float left = -(Look.Level > 0 ? 84f : 26f);
                float top = (h - 30f) * 0.5f;
                UiKit.Anchor(mark, 1f, 0f, 1f, 0f, left, top, left + 18f, top + 30f);
                Add(mark);
            }
            if (GV.Truthy(Info.Get("host", false)))
                Add(HostCorner(Mathf.Min(h * 0.42f, 22f)));
        }

        /// <summary>The room's host mark (HostTag): a small solid yellow triangle filling the bottom-left corner of its parent, s px on a side; no word.</summary>
        public static VisualElement HostCorner(float s)
        {
            var tag = new Canvas2D { name = "HostTag" };
            UiKit.Anchor(tag, 0f, 1f, 0f, 1f, 0f, -s, s, 0f);
            tag.Draw += ci => ci.DrawColoredPolygon(new[] { Vector2.zero, new Vector2(s, s), new Vector2(0f, s) }, UiKit.ACCENT);
            return tag;
        }

        /// <summary>_paint: the banner art, the dim, the side shade, the picture framed, the level (a seat's at the right end, a strip's in a badge) and a strip's XP line.</summary>
        public static void Paint(ICanvas2D ci, Vector2 sz, BannerLook lk, GDict info, bool seat, float pad, float dp)
        {
            Sprite art = Login.BannerTexture(lk.Banner) ?? Login.BannerTexture(GameState.BANNERS[0]);     // (an unknown banner: the first one's art)
            if (art != null)
                DrawCover(ci, art, new Rect(Vector2.zero, sz));
            else
                ci.DrawRect(new Rect(Vector2.zero, sz), new Color(0.1f, 0.1f, 0.12f));              // (LobbyProfile.draw_cover: no art at all)
            ci.DrawRect(new Rect(Vector2.zero, sz), DIM);
            float x1 = pad + dp + sz.x * 0.35f;
            var clear = new Color(0f, 0f, 0f, 0f);
            ci.DrawPolygon(new[] { Vector2.zero, new Vector2(x1, 0f), new Vector2(x1, sz.y), new Vector2(0f, sz.y) }, new[] { SIDE_DIM, clear, clear, SIDE_DIM });
            // the picture, framed: by the player's level (LevelFrame) or by a thin line
            var r = new Rect(pad, pad, dp, dp);
            long level = lk.Level;
            Sprite av = Login.AvatarTexture(lk.Avatar);
            if (LevelFrame.Has(level))
            {
                Rect room = Grow(r, pad * 0.75f), open = Grow(LevelFrame.Opening(room), 0.5f);
                ci.DrawRect(open, new Color(0.07f, 0.07f, 0.08f, 0.95f));
                if (av != null)
                    ci.DrawTextureRectRegion(av.texture, open, Login.RegionOf(av), Color.white);
                LevelFrame.Draw(ci, level, room);
            }
            else
            {
                ci.DrawRect(r, new Color(0.07f, 0.07f, 0.08f, 0.95f));
                if (av != null)
                    ci.DrawTextureRectRegion(av.texture, Grow(r, -2f), Login.RegionOf(av), Color.white);
                ci.DrawRect(r, new Color(1f, 1f, 1f, 0.5f), false, 1.5f);
            }
            if (seat)
            {
                string id = info != null ? GV.Str(info.Get("id", "")) : "";
                if (id != "" && VoiceButtons.Voice.IsMuted(id))
                {
                    // muted here: the speaker with its slash where the talking mark would be
                    VoiceButtons.DrawSpeaker(ci, new Vector2(sz.x - (level > 0 ? 75f : 17f), sz.y * 0.5f), 11f, new Color(1f, 1f, 1f, 0.75f), true);
                }
                if (level > 0)
                {
                    HudDraw.Text(ci, level.ToString(System.Globalization.CultureInfo.InvariantCulture), new Vector2(sz.x - 34f, sz.y * 0.5f + 6f), 15, UiKit.TEXT, 1, 0, "number");
                    HudDraw.Text(ci, "LV", new Vector2(sz.x - 34f, sz.y * 0.5f - 10f), 11, new Color(1f, 1f, 1f, 0.7f), 1, 0, "bold");
                }
                return;
            }
            if (level > 0)
            {
                // the level in a small badge on the picture's foot
                string t = level.ToString(System.Globalization.CultureInfo.InvariantCulture);
                float tw = (float)HudDraw.TextWidth(ci, t, 13, "number") + 10f;
                var badge = new Rect(r.x + (r.width - tw) * 0.5f, r.yMax - 15f, tw, 15f);
                ci.DrawRect(badge, new Color(0f, 0f, 0f, 0.8f));
                HudDraw.Text(ci, t, badge.center + new Vector2(0f, 1f), 13, UiKit.ACCENT, 1, 0, "number");
            }
            double p = lk.Progress;
            if (p >= 0.0)
            {
                float bx = pad + dp + 12f;
                var bar = new Rect(bx, sz.y - 12f, Mathf.Max(sz.x - bx - 14f, 10f), 4f);
                ci.DrawRect(bar, new Color(1f, 1f, 1f, 0.2f));
                ci.DrawRect(new Rect(bar.position, new Vector2(bar.width * (float)Math.Min(Math.Max(p, 0.0), 1.0), bar.height)), UiKit.ACCENT);
            }
        }

        /// <summary>LobbyProfile.draw_cover: `tex` filling `r` like CSS "cover" (centred crop, never stretched).</summary>
        public static void DrawCover(ICanvas2D ci, Sprite tex, Rect r)
        {
            Rect reg = Login.RegionOf(tex);
            float want = r.width / Mathf.Max(r.height, 1f);
            Rect src = reg.width / reg.height > want
                ? new Rect(reg.x + (reg.width - reg.height * want) * 0.5f, reg.y, reg.height * want, reg.height)
                : new Rect(reg.x, reg.y + (reg.height - reg.width / want) * 0.5f, reg.width, reg.width / want);
            ci.DrawTextureRectRegion(tex.texture, r, src, Color.white);
        }

        static Rect Grow(Rect r, float by) => new Rect(r.x - by, r.y - by, r.width + by * 2f, r.height + by * 2f);
    }
}
