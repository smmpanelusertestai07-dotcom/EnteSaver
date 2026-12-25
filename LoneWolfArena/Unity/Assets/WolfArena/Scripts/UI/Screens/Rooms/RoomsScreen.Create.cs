// The CUSTOM ROOM create page, ported from scripts/room_create.gd: the side tabs ROOM and GAME, the page's head with its "?", the
// options (ROOM TYPE PUBLIC / PRIVATE, ROOM NAME, PASSWORD, ENTRY FEE for a PAID CUSTOM room, GAME MODE, MAP, TEAM MODE, PLAYERS; GAME:
// presets CLASSIC / CUSTOM and every rule RoomRules plays) and CREATE ROOM / CREATE PAID ROOM in the bottom bar. The draft is
// RoomsFlow.Draft (it lives through a redraw, and the page keeps the place it was scrolled to); what CREATE comes to (the money first)
// is RoomsFlow.CreateRoom.
// Node names: RoomPage_<room|game>, RoomCreateHead (Help), RoomPublic_<yes|no>, RoomTypeLine, RoomName, RoomPin, RoomFee_<n>,
// RoomFeeMark, RoomFeeLine, RoomGameMode, RoomMap, RoomMode_<1|2|4>, RoomPlayers, RoomPreset_<classic|custom>,
// Rule_<rounds|hp|speed|jump|gun_id> (fields), Rule_gun_<pick|fixed|random>, Rule_<key>_<yes|no>, RoomHelp_<key>, RoomCreate.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed partial class RoomsScreen
    {
        /// <summary>room_create.gd's numbers: an option's word, a dropdown, the ROOM page's fields, an option's height.</summary>
        public const float LABEL_W = 170f, FIELD_W = 190f, WIDE_W = 520f, OPTION_H = 48f;

        UiScroll createScroll;
        UiBox createForm;
        float createAt = -1f;                                // where the page built again goes back to (-1: where the player scrolls it)
        string createOffers = "";                            // the ENTRY FEES and team sizes the PAID form was drawn with (OffersNow)

        void BuildCreate()
        {
            RoomDraft d = Flow.Draft;
            createAt = -1f;
            createOffers = d.Paid ? OffersNow() : "";
            if (!d.Public)
                d.EnsurePin(env.Random);                     // (a PRIVATE room gets a made-up password to start from)
            UiBox main = PageColumn(true, out UiBox side);
            foreach (string[] t in new[] { new[] { "room", "ROOM" }, new[] { "game", "GAME" } })
            {
                string key = t[0];
                UiButton b = UiKit.SideTab(t[1], d.Page == key, 19, new Vector2(0f, 64f));
                b.name = "RoomPage_" + key;
                b.Pressed += () =>
                {
                    if (d.Page != key)
                    {
                        d.Page = key;
                        Redraw();
                    }
                };
                side.AddChild(b);
            }
            main.AddChild(SectionHead("RoomCreateHead", RoomTexts.CreateHead(d.Page)));
            PlaceNote(main, 20);
            createScroll = new UiScroll { name = "RoomCreateScroll" };
            UiKit.StyleScroll(createScroll);
            UiLayout.SetSizeFlagsHorizontal(createScroll, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetSizeFlagsVertical(createScroll, UiLayout.SIZE_EXPAND_FILL);
            UiBox form = createForm = VBox(8);
            form.name = "RoomCreatePage";
            UiLayout.SetSizeFlagsHorizontal(form, UiLayout.SIZE_EXPAND_FILL);
            if (d.Page == "game")
                BuildGame(form, d);
            else
                BuildRoom(form, d);
            createScroll.Add(form);
            form.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (createAt >= 0f && !createScroll.Dragging)
                    createScroll.ScrollVertical = createAt;
            });
            UiKit.DragScroll(createScroll, form);            // a finger drag on an option scrolls the page
            main.AddChild(createScroll);
            var bar = HBox(10);
            bar.name = "RoomCreateBar";
            bar.Alignment = UiBox.AlignmentMode.Center;
            var make = UiKit.Button(RoomTexts.CreateCaption(d.FeeShown), 22, "primary", new Vector2(300f, 60f));
            make.name = "RoomCreate";
            make.Pressed += () => Flow.CreateRoom();
            bar.AddChild(make);
            main.AddChild(bar);
        }

        /// <summary>lobby_friends.gd open's section head of a page: its title and the "?" with the page's help.</summary>
        static UiBox SectionHead(string nodeName, string title)
        {
            UiBox head = UiKit.Section(title, 21);
            head.name = nodeName;
            head.AddChild(UiKit.HelpButton(RoomTexts.CREATE_HELP));
            return head;
        }

        /// <summary>lobby_friends.gd redraw_room: the page again (a tab, a mode, a rule changed), the draft kept, at the place it was scrolled
        /// to: put back there as it is laid out, before it is seen, until the next refresh finds it standing (FollowCreate).</summary>
        void Redraw()
        {
            float at = createScroll.ScrollVertical;
            Show("room");
            createAt = at;
        }

        /// <summary>The page's refresh: laid out once, it stays where the player scrolls it.</summary>
        void FollowCreate()
        {
            if (createAt >= 0f && createForm.layout.height > 0f)
                createAt = -1f;
        }

        /// <summary>lobby_friends.gd _on_config_changed: the server's settings changed: a PAID room's create page that shows other fees (or
        /// team sizes, not in Godot) than the server's now is drawn again with them, where it stood, saying so when the one picked is not
        /// offered any more; the rest of the pages follow as ever.</summary>
        void OnConfigChanged()
        {
            if (PaidFormOpen() && !string.Equals(createOffers, OffersNow(), StringComparison.Ordinal))
            {
                string was = pageNote, gone = Flow.FollowOffers();
                Redraw();
                Note(gone != "" ? gone : was);
            }
            OnRoomsChanged();
        }

        /// <summary>lobby_friends.gd _paid_form_open: a PAID room's create page is the page on screen (no room, no join, no question over
        /// it).</summary>
        bool PaidFormOpen() => page == "room" && Flow.Draft.Paid && createOffers != "" && popup == null && env.Shown()
            && link.RoomCode == "" && string.IsNullOrEmpty(link.JoinState) && !link.InRoom();

        /// <summary>What the PAID form offers now: the server's fees and the team sizes.</summary>
        string OffersNow() => GodotJson.Stringify(server.CreateFees(true)) + GodotJson.Stringify(server.PaidSizes());

        /// <summary>lobby_friends.gd room_help: a "?" of an option puts its help on the status line.</summary>
        void RoomHelp(string head, string text) => Note(head + ": " + text);

        static readonly string[] FONT_COLORS = { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_disabled_color" };

        /// <summary>An option's button: its word, and `draw` over it (Godot's draw signal, given the button's size: a child would keep the
        /// button from being as wide as its word).</summary>
        static UiButton Option(string nodeName, string text, int fontSize, Vector2 size, Color ink, Action<PolyCanvas, Vector2> draw)
        {
            var b = new UiButton { name = nodeName, text = text, focusable = false, CustomMinimumSize = size };
            b.style.unityTextAlign = TextAnchor.MiddleLeft;
            b.AddThemeFontOverride("bold");
            b.AddThemeFontSizeOverride(fontSize);
            foreach (string c in FONT_COLORS)
                b.AddThemeColorOverride(c, ink);
            b.Draw += mgc =>
            {
                draw(pageCanvas, b.Size);
                pageCanvas.Paint(mgc);
            };
            b.Pressed += () => UiKit.Play("ui_click", -4.0);
            return b;
        }

        static readonly Vector2[] tagFilled = new Vector2[5], tagEdge = new Vector2[6], caret = new Vector2[3], tickMark = new Vector2[3];

        /// <summary>room_create.gd radio: a choice: a small notched tag (yellow and filled when chosen, else a grey outline) before its word.</summary>
        static UiButton Radio(string text, bool on, string nodeName)
        {
            // (as wide as a finger needs, however short its word)
            UiButton b = Option(nodeName, text, 16, new Vector2(UiKit.TOUCH_MIN, UiKit.TOUCH_MIN), on ? UiKit.TEXT : UiKit.TEXT_DIM, (ci, size) => DrawTag(ci, size, on));
            var room = new StyleBoxEmpty { ContentMarginLeft = 26f, ContentMarginRight = 4f };
            foreach (string s in UiButton.STYLE_NAMES)
                b.AddThemeStyleboxOverride(s, room);
            UiLayout.SetMeta(b, "on", on);
            return b;
        }

        public static void DrawTag(PolyCanvas ci, Vector2 size, bool on)
        {
            float cy = size.y * 0.5f;
            Vector2[] p = on ? tagFilled : tagEdge;
            p[0] = new Vector2(2f, cy - 6f);
            p[1] = new Vector2(12f, cy - 6f);
            p[2] = new Vector2(17f, cy);
            p[3] = new Vector2(12f, cy + 6f);
            p[4] = new Vector2(2f, cy + 6f);
            if (on)
            {
                ci.DrawColoredPolygon(p, UiKit.ACCENT);
                return;
            }
            p[5] = p[0];
            ci.DrawPolyline(p, new Color(0.7f, 0.7f, 0.72f), 1.5f);
        }

        /// <summary>room_create.gd field: a dark dropdown: a light square with a dark caret at its right end (`live` false: a value that cannot
        /// change, the square greyed).</summary>
        static UiButton Field(string text, bool live, string nodeName, float w = FIELD_W, float h = 44f)
        {
            UiButton b = Option(nodeName, text, 17, new Vector2(w, h), UiKit.TEXT, (ci, size) => DrawCaret(ci, size, live));
            b.Disabled = !live;
            foreach (string s in UiButton.STYLE_NAMES)
            {
                StyleBoxFlat box = UiKit.Box(s.StartsWith("hover", StringComparison.Ordinal) ? new Color(0.1f, 0.1f, 0.1f, 0.6f) : new Color(0f, 0f, 0f, 0.5f), 0, 0, null, 12f);
                box.ContentMarginRight = 52f;
                b.AddThemeStyleboxOverride(s, box);
            }
            return b;
        }

        public static void DrawCaret(PolyCanvas ci, Vector2 size, bool live)
        {
            var sq = new Rect(size.x - 44f, 0f, 44f, size.y);
            ci.DrawRect(sq, live ? new Color(0.86f, 0.86f, 0.86f) : new Color(0.45f, 0.45f, 0.47f));
            caret[0] = sq.center + new Vector2(-8f, -4f);
            caret[1] = sq.center + new Vector2(8f, -4f);
            caret[2] = sq.center + new Vector2(0f, 5f);
            ci.DrawColoredPolygon(caret, UiKit.INK);
        }

        /// <summary>room_create.gd help: the small grey "?" of an option, 30 px drawn in a full touch area: its help on the status line.</summary>
        UiButton Help(string key, string head, string text)
        {
            var b = new UiButton { name = "RoomHelp_" + key, focusable = false, Flat = true };
            b.CustomMinimumSize = new Vector2(UiKit.TOUCH_MIN, UiKit.TOUCH_MIN);
            UiLayout.SetSizeFlagsVertical(b, UiLayout.SIZE_SHRINK_CENTER);
            var art = new Canvas2D { name = "Glyph" };
            art.Draw += ci => DrawHelpMark(ci, b.IsPressed());
            b.Add(art);
            RedrawOnPress(b, art);
            b.Pressed += () => RoomHelp(head, text);         // (without a sound, as Godot's)
            return b;
        }

        public static void DrawHelpMark(ICanvas2D ci, bool held)
        {
            var r = new Rect((ci.Size - new Vector2(30f, 30f)) * 0.5f, new Vector2(30f, 30f));
            ci.DrawRect(r, held ? new Color(0.78f, 0.78f, 0.8f) : new Color(0.62f, 0.62f, 0.64f));
            HudDraw.Text(ci, "?", r.center, 16, UiKit.INK, 1, 0, "heavy");
        }

        /// <summary>room_create.gd _map_tile: the map as a picture (CARGO CAGE, the only one: chosen, a yellow frame and a tick).</summary>
        static VisualElement MapTile()
        {
            var t = new VisualElement { name = "RoomMap", pickingMode = PickingMode.Ignore };
            UiLayout.SetCustomMinimumSize(t, new Vector2(190f, 96f));
            Texture2D pic = UiKit.Texture("mode_lonewolf.jpg");
            var art = new Canvas2D { name = "MapArt" };
            art.Draw += ci => DrawMapTile(ci, pic);
            t.Add(art);
            return t;
        }

        public static void DrawMapTile(ICanvas2D ci, Texture pic)
        {
            var r = new Rect(Vector2.zero, ci.Size);
            if (pic != null)
                ci.DrawTextureRect(pic, r, Color.white);
            ci.DrawRect(new Rect(0f, r.yMax - 24f, r.width, 24f), new Color(0f, 0f, 0f, 0.62f));
            HudDraw.Text(ci, RoomTexts.MAP_NAME, new Vector2(r.center.x, r.yMax - 12f), 15, UiKit.TEXT, 1, 0, "heavy");
            ci.DrawRect(new Rect(1.5f, 1.5f, r.width - 3f, r.height - 3f), UiKit.ACCENT, false, 3f);
            // ui.gd draw_tick_corner, 26 px: the chosen tile's corner
            const float s = 26f;
            Vector2 e = ci.Size;
            tickMark[0] = new Vector2(e.x, e.y - s);
            tickMark[1] = e;
            tickMark[2] = new Vector2(e.x - s, e.y);
            ci.DrawColoredPolygon(tickMark, UiKit.ACCENT);
            var a = new Vector2(e.x - s * 0.4f, e.y - s * 0.22f);
            tickMark[0] = a + new Vector2(-s * 0.16f, -s * 0.14f);
            tickMark[1] = a;
            tickMark[2] = a + new Vector2(s * 0.26f, -s * 0.34f);
            ci.DrawPolyline(tickMark, UiKit.INK, Mathf.Max(2f, s * 0.08f), true);
        }

        /// <summary>room_create.gd _cell_label: an option's word.</summary>
        static Label CellLabel(string text)
        {
            Label l = UiKit.Label(text, 16, UiKit.TEXT, "bold");
            UiLayout.SetCustomMinimumSize(l, new Vector2(LABEL_W, OPTION_H));
            l.style.width = LABEL_W;
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            l.style.whiteSpace = WhiteSpace.Normal;
            return l;
        }

        /// <summary>room_create.gd _row: an option: its word, its control and its "?".</summary>
        static UiBox FormRow(string label, VisualElement c, VisualElement extra = null)
        {
            var row = HBox(12);
            row.AddChild(CellLabel(label));
            row.AddChild(c);
            if (extra != null)
                row.AddChild(extra);
            return row;
        }

        /// <summary>The line under an option (what PUBLIC shows, what the fee comes to), under its control.</summary>
        static UiBox LineRow(string text, Color col, string nodeName)
        {
            var row = HBox(12);
            var gap = new VisualElement { pickingMode = PickingMode.Ignore };
            UiLayout.SetCustomMinimumSize(gap, new Vector2(LABEL_W, 0f));
            row.AddChild(gap);
            Label line = UiKit.Label(text, 14, col, "semi");
            line.name = nodeName;
            line.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetSizeFlagsHorizontal(line, UiLayout.SIZE_EXPAND_FILL);
            row.AddChild(line);
            return row;
        }

        /// <summary>room_create.gd _style_edit: the ROOM page's text fields.</summary>
        static UiLineEdit EditField(string nodeName, string text, string placeholder, int maxLen)
        {
            var le = new UiLineEdit { name = nodeName, MaxLength = maxLen, PlaceholderText = placeholder };
            le.Text = text;
            UiLayout.SetCustomMinimumSize(le, new Vector2(WIDE_W, 46f));
            le.AddThemeFontOverride("bold");
            le.AddThemeFontSizeOverride(18);
            le.AddThemeStyleboxOverride("normal", UiKit.Box(new Color(0f, 0f, 0f, 0.5f), 0, 0, null, 12f));
            StyleBoxFlat focus = UiKit.Box(new Color(0f, 0f, 0f, 0.5f), 0, 0, null, 12f);
            focus.BorderWidthBottom = 2;
            focus.BorderColor = UiKit.ACCENT;
            le.AddThemeStyleboxOverride("focus", focus);
            return le;
        }

        static readonly List<object> EverySize = new List<object> { 1L, 2L, 4L };      // (a free room: every team size)

        void BuildRoom(UiBox form, RoomDraft d)
        {
            // ROOM TYPE (PUBLIC by default): listed for every player online, or joined by its ID only
            var pub = HBox(26);
            foreach (bool on in new[] { true, false })
            {
                bool isOn = on;
                UiButton r = Radio(isOn ? "PUBLIC" : "PRIVATE", d.Public == isOn, "RoomPublic_" + (isOn ? "yes" : "no"));
                r.Pressed += () =>
                {
                    if (!d.SetPublic(isOn))
                    {
                        RoomHelp("ROOM TYPE", RoomTexts.PAID_ALWAYS_PUBLIC);
                        return;
                    }
                    Redraw();
                };
                pub.AddChild(r);
            }
            form.AddChild(FormRow("ROOM TYPE", pub, Help("public", "ROOM TYPE", RoomTexts.HELP_PUBLIC)));
            form.AddChild(LineRow(d.Public ? RoomTexts.PUBLIC_LINE : RoomTexts.PRIVATE_LINE, d.Public ? UiKit.ACCENT : UiKit.TEXT_DIM, "RoomTypeLine"));
            UiLineEdit nm = EditField("RoomName", d.Name, RoomRules.DefaultName(env.PlayerName()), (int)RoomRules.NAME_MAX);
            nm.TextChanged += s => d.Name = s;
            form.AddChild(FormRow("ROOM NAME", nm));
            UiLineEdit pin = EditField("RoomPin", d.Pin, d.Public ? "OPTIONAL" : "4-6 DIGITS", 6);
            SocialKit.DigitsOnly(pin, d.TypePin);            // (a password the player typed is kept)
            form.AddChild(FormRow("PASSWORD", pin));
            // ENTRY FEE (a PAID CUSTOM room only): coins every player pays, the server's fees, no FREE; always PUBLIC
            if (d.Paid)
            {
                var fees = HBox(14);
                foreach (object o in server.CreateFees(true))
                {
                    long n = GV.Int(o);
                    UiButton r = Radio(n.ToString(System.Globalization.CultureInfo.InvariantCulture), d.FeeShown == n, "RoomFee_" + n.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    r.Pressed += () =>
                    {
                        d.SetFee(n);
                        Redraw();
                    };
                    fees.AddChild(r);
                }
                var mark = new VisualElement { name = "RoomFeeMark", pickingMode = PickingMode.Ignore };
                UiLayout.SetCustomMinimumSize(mark, new Vector2(40f, UiKit.TOUCH_MIN));
                var art = new Canvas2D { name = "MarkArt" };
                art.Draw += ci => PaidArt.DrawPaidIcon(ci, ci.Size * 0.5f, 32f);
                mark.Add(art);
                fees.AddChild(mark);
                form.AddChild(FormRow("ENTRY FEE", fees, Help("fee", "ENTRY FEE", RoomTexts.HELP_FEE)));
                form.AddChild(LineRow(RoomTexts.FeeLine(d.FeeShown, d.Size), UiKit.ACCENT, "RoomFeeLine"));
            }
            form.AddChild(FormRow("GAME MODE", Field(RoomTexts.MODE_NAME, false, "RoomGameMode", WIDE_W), Help("mode", "GAME MODE", RoomTexts.HELP_MODE)));
            form.AddChild(FormRow("MAP", MapTile()));
            var radios = HBox(26);
            foreach (object o in d.Paid ? server.PaidSizes() : EverySize)
            {
                long size = GV.Int(o), n = size;
                UiButton r = Radio(RoomTexts.SizeWord(size) + " (" + N(n) + " VS " + N(n) + ")", d.Size == size, "RoomMode_" + N(n));
                r.Pressed += () =>
                {
                    d.SetSize(size);                  // (CLASSIC follows the mode's rounds)
                    Redraw();
                };
                radios.AddChild(r);
            }
            form.AddChild(FormRow("TEAM MODE", radios));
            form.AddChild(FormRow("PLAYERS", Field(N(2 * d.Size), false, "RoomPlayers", WIDE_W)));
        }

        void BuildGame(UiBox form, RoomDraft d)
        {
            bool team = d.Size > 1;
            GDict r = d.Rules;
            bool classic = RoomRules.IsClassic(r, team);
            var presets = HBox(12);
            foreach (string[] p in new[] { new[] { "classic", "CLASSIC" }, new[] { "custom", "CUSTOM" } })
            {
                string key = p[0];
                bool on = classic == (key == "classic");
                var b = UiKit.Button(p[1], 17, on ? "light" : "dark", new Vector2(200f, 48f));
                b.name = "RoomPreset_" + key;
                b.Pressed += () =>
                {
                    d.SetPreset(key);
                    Redraw();
                };
                presets.AddChild(b);
            }
            form.AddChild(presets);
            form.AddChild(UiKit.Label(RoomTexts.PresetLine(classic), 15, UiKit.TEXT, "semi"));
            var grid = new UiGrid { Columns = 4, HSeparation = 12, VSeparation = 8 };
            foreach (string key in RoomDraft.STEPS)
            {
                string k = key;
                UiButton f = Field(RoomTexts.StepText(k, GV.Int(r[k])), true, "Rule_" + k);
                f.Pressed += () =>
                {
                    d.Step(k);                       // (a dark dropdown steps to the next choice)
                    Redraw();
                };
                grid.AddChild(CellLabel(RoomTexts.StepName(k, GV.Int(r[k]))));
                grid.AddChild(f);
            }
            form.AddChild(grid);
            var guns = HBox(16);
            foreach (string[] g in new[] { new[] { "pick", "PICK" }, new[] { "fixed", "ONE GUN" }, new[] { "random", "RANDOM" } })
            {
                string key = g[0];
                UiButton b = Radio(g[1], GV.Str(r["gun"]) == key, "Rule_gun_" + key);
                b.Pressed += () =>
                {
                    r["gun"] = key;
                    Redraw();
                };
                guns.AddChild(b);
            }
            if (GV.Str(r["gun"]) == "fixed")
            {
                string gunName = "";
                foreach (RoomRules.TableRow row in RoomRules.Table(r, team))
                    if (row.Key == "gun")
                        gunName = row.Value;
                UiButton gf = Field(gunName, true, "Rule_gun_id", 170f);
                gf.Pressed += () =>
                {
                    IReadOnlyList<string> list = SaveTables.PICKABLE;
                    int at = -1;
                    for (int i = 0; i < list.Count; i++)
                        if (list[i] == GV.Str(r["gun_id"]))
                            at = i;
                    r["gun_id"] = list[(at + 1) % list.Count];
                    Redraw();
                };
                guns.AddChild(gf);
            }
            form.AddChild(FormRow("GUN", guns, Help("gun", "GUN", RoomTexts.HELP_GUN)));
            var yn = new UiGrid { Columns = 2, HSeparation = 24, VSeparation = 6 };
            foreach (string[] y in RoomTexts.YES_NO)
                yn.AddChild(YesNo(r, y[0], y[1], y[2]));
            form.AddChild(yn);
        }

        /// <summary>room_create.gd _yes_no: one "LABEL ? (YES) (NO)" option.</summary>
        UiBox YesNo(GDict r, string key, string text, string tip)
        {
            var row = HBox(10);
            row.name = "Rule_" + key;
            row.AddChild(CellLabel(text));
            row.AddChild(Help(key, text, tip));
            foreach (bool want in new[] { true, false })
            {
                bool w = want;
                UiButton b = Radio(w ? "YES" : "NO", GV.Truthy(r[key]) == w, "Rule_" + key + "_" + (w ? "yes" : "no"));
                b.CustomMinimumSize = new Vector2(76f, UiKit.TOUCH_MIN);
                b.Pressed += () =>
                {
                    r[key] = w;
                    Redraw();
                };
                row.AddChild(b);
            }
            return row;
        }
    }
}
