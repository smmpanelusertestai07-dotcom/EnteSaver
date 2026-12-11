// The CUSTOM ROOM create page, ported from scripts/room_create.gd: the side tabs ROOM and GAME, the options (ROOM TYPE PUBLIC /
// PRIVATE, ROOM NAME, PASSWORD, ENTRY FEE for a PAID CUSTOM room, GAME MODE, MAP, TEAM MODE, PLAYERS; GAME: presets CLASSIC / CUSTOM
// and every rule RoomRules plays) and CREATE ROOM / CREATE PAID ROOM in the bottom bar. The draft is RoomsFlow.Draft (it lives
// through a redraw); what CREATE comes to (the money first) is RoomsFlow.CreateRoom.
// Node names: RoomPage_<room|game>, RoomPublic_<yes|no>, RoomTypeLine, RoomName, RoomPin, RoomFee_<n>, RoomFeeLine, RoomGameMode,
// RoomMap, RoomMode_<1|2|4>, RoomPlayers, RoomPreset_<classic|custom>, Rule_<rounds|hp|speed|jump|gun_id> (fields),
// Rule_gun_<pick|fixed|random>, Rule_<key>_<yes|no>, RoomHelp_<key>, RoomCreate.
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
        public const float LABEL_W = 170f;
        public const float WIDE_W = 520f;

        void BuildCreate()
        {
            RoomDraft d = Flow.Draft;
            if (!d.Public)
                d.EnsurePin(env.Random);                     // (a PRIVATE room gets a made-up password to start from)
            var col = HBox(12);
            UiKit.FullRect(col);
            body.Add(col);
            var side = VBox(6);
            UiLayout.SetCustomMinimumSize(side, new Vector2(200f, 0f));
            foreach (string[] t in new[] { new[] { "room", "ROOM" }, new[] { "game", "GAME" } })
            {
                string key = t[0];
                UiButton b = UiKit.SideTab(t[1], d.Page == key, 19, new Vector2(200f, 64f));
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
            col.AddChild(side);
            var main = VBox(8);
            UiLayout.SetSizeFlagsHorizontal(main, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetSizeFlagsVertical(main, UiLayout.SIZE_EXPAND_FILL);
            var scroll = new UiScroll { name = "RoomCreateScroll" };
            UiKit.StyleScroll(scroll);
            UiLayout.SetSizeFlagsHorizontal(scroll, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetSizeFlagsVertical(scroll, UiLayout.SIZE_EXPAND_FILL);
            var form = VBox(8);
            form.name = "RoomCreatePage";
            UiLayout.SetSizeFlagsHorizontal(form, UiLayout.SIZE_EXPAND_FILL);
            if (d.Page == "game")
                BuildGame(form, d);
            else
                BuildRoom(form, d);
            scroll.Add(form);
            main.AddChild(scroll);
            var bar = HBox(10);
            bar.name = "RoomCreateBar";
            bar.Alignment = UiBox.AlignmentMode.Center;
            var make = UiKit.Button(RoomTexts.CreateCaption(d.FeeShown), 22, "primary", new Vector2(300f, 60f));
            make.name = "RoomCreate";
            make.Pressed += () => Flow.CreateRoom();
            bar.AddChild(make);
            main.AddChild(bar);
            col.AddChild(main);
        }

        /// <summary>redraw_room: the page again, the draft kept (and the scroll).</summary>
        void Redraw()
        {
            Show("room");
        }

        /// <summary>room_help: a "?" on the page puts its help on the status line.</summary>
        void RoomHelp(string head, string text) => Note(head + ": " + text);

        UiButton Radio(string text, bool on, string nodeName)
        {
            var b = UiKit.Button((on ? "(X) " : "( ) ") + text, 18, on ? "light" : "dark", new Vector2(0f, 48f));
            b.name = nodeName;
            UiLayout.SetMeta(b, "on", on);
            return b;
        }

        UiButton Help(string key, string head, string text)
        {
            UiButton h = UiKit.HelpButton(text, 36f);
            h.name = "RoomHelp_" + key;
            h.Pressed += () => RoomHelp(head, text);
            return h;
        }

        UiBox FormRow(string label, VisualElement c, VisualElement extra = null)
        {
            var row = HBox(12);
            Label l = UiKit.Label(label, 17, UiKit.TEXT_DIM, "heavy");
            UiLayout.SetCustomMinimumSize(l, new Vector2(LABEL_W, UiKit.TOUCH_MIN));
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            row.AddChild(l);
            row.AddChild(c);
            if (extra != null)
                row.AddChild(extra);
            return row;
        }

        UiBox ValueField(string text, string nodeName)
        {
            var f = new UiBox(false) { name = nodeName };
            UiLayout.SetCustomMinimumSize(f, new Vector2(WIDE_W, UiKit.TOUCH_MIN));
            f.style.backgroundColor = new Color(0f, 0f, 0f, 0.5f);
            f.style.paddingLeft = 14f;
            f.AddChild(UiKit.Label(text, 20, UiKit.TEXT, "bold"));
            return f;
        }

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
            Label line = Wrapped(d.Public ? RoomTexts.PUBLIC_LINE : RoomTexts.PRIVATE_LINE, 14, d.Public ? UiKit.ACCENT : UiKit.TEXT_DIM, "semi", 600f, "RoomTypeLine");
            form.AddChild(FormRow("", line));
            var nm = new UiLineEdit { name = "RoomName" };
            nm.MaxLength = (int)RoomRules.NAME_MAX;
            nm.PlaceholderText = RoomRules.DefaultName(env.PlayerName());
            nm.Text = d.Name;
            UiLayout.SetCustomMinimumSize(nm, new Vector2(WIDE_W, UiKit.TOUCH_MIN));
            StyleField(nm, 20);
            nm.TextChanged += s => d.Name = s;
            form.AddChild(FormRow("ROOM NAME", nm));
            var pin = new UiLineEdit { name = "RoomPin" };
            pin.MaxLength = 6;
            pin.PlaceholderText = d.Public ? "OPTIONAL" : "4-6 DIGITS";
            pin.Text = d.Pin;
            UiLayout.SetCustomMinimumSize(pin, new Vector2(WIDE_W, UiKit.TOUCH_MIN));
            StyleField(pin, 20);
            pin.TextChanged += s =>
            {
                string only = RoomTexts.Digits(s);
                if (only != s)
                    pin.Text = only;
                d.TypePin(only);                     // (a password the player typed is kept)
            };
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
                form.AddChild(FormRow("ENTRY FEE", fees, Help("fee", "ENTRY FEE", RoomTexts.HELP_FEE)));
                form.AddChild(FormRow("", Wrapped(RoomTexts.FeeLine(d.FeeShown, d.Size), 14, UiKit.ACCENT, "semi", 760f, "RoomFeeLine")));
            }
            form.AddChild(FormRow("GAME MODE", ValueField(RoomTexts.MODE_NAME, "RoomGameMode"), Help("mode", "GAME MODE", RoomTexts.HELP_MODE)));
            form.AddChild(FormRow("MAP", ValueField(RoomTexts.MAP_NAME, "RoomMap")));
            var radios = HBox(26);
            foreach (long n in new long[] { 1, 2, 4 })
            {
                long size = n;
                UiButton r = Radio(RoomTexts.SizeWord(size) + " (" + n + " VS " + n + ")", d.Size == size, "RoomMode_" + n.ToString(System.Globalization.CultureInfo.InvariantCulture));
                r.Pressed += () =>
                {
                    d.SetSize(size);                  // (CLASSIC follows the mode's rounds)
                    Redraw();
                };
                radios.AddChild(r);
            }
            form.AddChild(FormRow("TEAM MODE", radios));
            form.AddChild(FormRow("PLAYERS", ValueField((2 * d.Size).ToString(System.Globalization.CultureInfo.InvariantCulture), "RoomPlayers")));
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
            var grid = new UiGrid();
            grid.Columns = 4;
            foreach (string key in RoomDraft.STEPS)
            {
                string k = key;
                var f = UiKit.Button(RoomTexts.StepText(k, GV.Int(r[k])), 18, "dark", new Vector2(190f, 48f));
                f.name = "Rule_" + k;
                f.Pressed += () =>
                {
                    d.Step(k);                       // (a dark dropdown steps to the next choice)
                    Redraw();
                };
                Label l = UiKit.Label(RoomDraft.StepLabel(k), 15, UiKit.TEXT_DIM, "heavy");
                UiLayout.SetCustomMinimumSize(l, new Vector2(LABEL_W, 48f));
                grid.Add(l);
                grid.Add(f);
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
                var gf = UiKit.Button(gunName, 18, "dark", new Vector2(170f, 48f));
                gf.name = "Rule_gun_id";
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
            var yn = new UiGrid();
            yn.Columns = 2;
            foreach (string[] y in RoomTexts.YES_NO)
                yn.Add(YesNo(r, y[0], y[1], y[2]));
            form.AddChild(yn);
        }

        /// <summary>One "LABEL ? (YES) (NO)" option.</summary>
        UiBox YesNo(GDict r, string key, string text, string tip)
        {
            var row = HBox(10);
            row.name = "Rule_" + key;
            Label l = UiKit.Label(text, 15, UiKit.TEXT_DIM, "heavy");
            UiLayout.SetCustomMinimumSize(l, new Vector2(230f, 48f));
            row.AddChild(l);
            row.AddChild(Help(key, text, tip));
            foreach (bool want in new[] { true, false })
            {
                bool w = want;
                UiButton b = Radio(w ? "YES" : "NO", GV.Truthy(r[key]) == w, "Rule_" + key + "_" + (w ? "yes" : "no"));
                UiLayout.SetCustomMinimumSize(b, new Vector2(100f, 48f));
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
