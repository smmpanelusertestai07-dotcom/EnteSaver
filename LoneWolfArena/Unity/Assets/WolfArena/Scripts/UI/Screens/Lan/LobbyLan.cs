// The lan lane, STEP 3: Assets/WolfArena/Scripts/UI/Screens/Lan/LobbyLan.cs, ported from scripts/lobby_lan.gd on main (the
// file's last commit a99a825; Tools/ported_from/lan.txt): PLAY WITHOUT INTERNET's controls, build (the tab's head) and
// fill (JOIN's list), with Godot's node names, sizes, styles and colours; what each control does, the status line and
// the signature are the tab's steps (Net.Protocol's LanTab), its words LanTexts'. The window around it (the section, the
// status line, the list's scroll) is LanPage.cs. lobby_friends.gd's _text_field (the social lane's file) is here too, for
// the code field: TODO(social): SocialKit.TextField once it takes digits_only. The 21 Dec LAN fixes: the host's ask row
// (LanAsk, LanAccept, LanDecline) from main a685a805's lobby_lan.gd (d3a373f1), its sizes, styles and words.
// THE C# DIFFERENCES: Godot's LineEdit is UiLineEdit (its text_changed and text_submitted the player's, text set by
// code silent, as Godot's); its virtual keyboard type NUMBER is UI Toolkit's keyboardType NumberPad; autowrap is a
// label's whiteSpace Normal.
using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// The ONLINE window's tab PLAY WITHOUT INTERNET (Tab_local): HOST shows a pairing code and waits; JOIN lists the
    /// hosts it finds, a tap on one asks for its code (CONNECT). A good code asks the host first: "&lt;NAME&gt; #&lt;TAG&gt;
    /// WANTS TO PLAY" with ACCEPT and NO (the 21 Dec LAN fixes, main's lobby_lan.gd). Node names: LanHost, LanJoin,
    /// LanStop, LanCode, LanTag (this host's own tag), LanAsk (who asks), LanAccept, LanDecline, LanHost_&lt;n&gt; (a found
    /// host's row), LanUpdate_&lt;n&gt; (which phone needs the update, for a host of another version), LanCodeField,
    /// LanConnect, LanCheckTag (the tag the picked host's screen shows), LanAddress (NOT ON WI-FI), LanNetHint (Unity
    /// only: a VPN or mobile data in the way).
    /// </summary>
    public sealed class LobbyLan
    {
        /// <summary>The tab's steps (lobby_lan.gd's state and handlers).</summary>
        public readonly LanTab Tab;

        public LobbyLan(LanTab tab)
        {
            Tab = tab ?? throw new ArgumentNullException(nameof(tab));
        }

        /// <summary>GUIDE: the help behind the section's "?".</summary>
        public const string GUIDE = LanTexts.GUIDE;

        /// <summary>[Unity only: Tools/ported_from/gap_lan_page.txt, WHAT STANDS IN THE WAY] The head's warnings now: NOT ON WI-FI
        /// ("" on one), and a VPN or mobile data in the way ("": none). LanPage builds the page again when they are no longer the
        /// ones it shows (Warned), so a player who turned the hotspot on or the VPN off sees it.</summary>
        public (string wifi, string hint) Warnings()
        {
            Lan lan = Tab.Service();
            return (LanTab.NotOnWifi(lan) ? LanTexts.NOT_ON_WIFI : "", LanTexts.NetHint(lan.NetHint()));
        }

        /// <summary>[Unity only] The warnings the head was built with.</summary>
        public (string wifi, string hint) Warned { get; private set; }

        static void Warn(UiBox v, string text, string name)
        {
            if (text == "")
                return;
            var off = UiKit.Label(text, 18, UiKit.TEXT, "bold");
            off.name = name;
            off.style.whiteSpace = WhiteSpace.Normal;
            v.AddChild(off);
        }

        /// <summary>build(v): the tab's head: NOT ON WI-FI, HOST / JOIN (or what this phone is doing and CANCEL; a host's
        /// code and tag), what a host tells the other player, the picked host's code field, CONNECT and the tag to check.</summary>
        public void Build(UiBox v)
        {
            Lan lan = Tab.Service();
            Warned = Warnings();
            Warn(v, Warned.wifi, "LanAddress");
            Warn(v, Warned.hint, "LanNetHint");
            var row = new UiBox(false);
            row.Separation = 12;
            if (LanTab.Choosing(lan))
            {
                var h = UiKit.Button(LanTexts.HOST, 22, "primary", new Vector2(260f, 64f));
                h.name = "LanHost";
                h.Pressed += Tab.PressHost;
                row.AddChild(h);
                var j = UiKit.Button(LanTexts.JOIN, 22, "light", new Vector2(260f, 64f));
                j.name = "LanJoin";
                j.Pressed += Tab.PressJoin;
                row.AddChild(j);
            }
            else
            {
                if (lan.Role == "host")
                {
                    var c = UiKit.Label(LanTexts.CodeLine(lan.Code), 40, UiKit.TEXT, "heavy");
                    c.name = "LanCode";
                    UiLayout.SetSizeFlagsHorizontal(c, UiLayout.SIZE_EXPAND_FILL);
                    row.AddChild(c);
                    var tg = UiKit.Label(LanTexts.YourTag(lan.MyTag()), 20, UiKit.TEXT_DIM, "bold");
                    tg.name = "LanTag";
                    row.AddChild(tg);
                }
                else
                {
                    var t = UiKit.Label(LanTexts.GAMES_HERE, 22, UiKit.TEXT, "heavy");
                    UiLayout.SetSizeFlagsHorizontal(t, UiLayout.SIZE_EXPAND_FILL);
                    row.AddChild(t);
                }
                var s = UiKit.Button(LanTexts.CANCEL, 19, "dark", new Vector2(170f, 56f));
                s.name = "LanStop";
                s.Pressed += Tab.PressCancel;
                row.AddChild(s);
            }
            v.AddChild(row);
            if (lan.Role == "host" && lan.Asking != null)
            {
                // A guest typed the right code: it plays only with this player's OK (NO by itself after
                // Lan.ACCEPT_WAIT_MS). Its #TAG is the one its own screen shows. (The 21 Dec LAN fixes: main's ask row.)
                GDict who = lan.Asking.Who;
                var ask = new UiBox(false);
                ask.Separation = 12;
                var q = UiKit.Label(LanTexts.Asks(GV.Str(who.Get("name", "")), GV.Str(who.Get("id", ""))), 22, UiKit.TEXT, "heavy");
                q.name = "LanAsk";
                UiLayout.SetSizeFlagsHorizontal(q, UiLayout.SIZE_EXPAND_FILL);
                q.style.whiteSpace = WhiteSpace.Normal;
                ask.AddChild(q);
                var yes = UiKit.Button(LanTexts.ACCEPT, 20, "primary", new Vector2(170f, 56f));
                yes.name = "LanAccept";
                yes.Pressed += Tab.PressAccept;
                ask.AddChild(yes);
                var no = UiKit.Button(LanTexts.NO, 20, "dark", new Vector2(120f, 56f));
                no.name = "LanDecline";
                no.Pressed += Tab.PressDecline;
                ask.AddChild(no);
                v.AddChild(ask);
            }
            else if (lan.Role == "host")
            {
                var tell = UiKit.Label(LanTexts.Tell(Tab.PlayerName, lan.MyTag()), 17, UiKit.TEXT_DIM, "semi");
                tell.style.whiteSpace = WhiteSpace.Normal;
                v.AddChild(tell);
            }
            if (Tab.CodeFieldShown(lan))
            {
                var r = new UiBox(false);
                r.Separation = 10;
                UiLineEdit le = TextField(LanTexts.CodeHint(LanTab.HostName(lan, Tab.Picked)), (int)Lan.CODE_DIGITS, true);
                le.name = "LanCodeField";
                le.Text = Tab.CodeDraft;
                le.TextChanged += Tab.TypeCode;
                r.AddChild(le);
                var go = UiKit.Button(LanTexts.CONNECT, 20, "primary", new Vector2(190f, 56f));
                go.name = "LanConnect";
                go.Pressed += () => Tab.ConnectTo(le.Text);
                le.TextSubmitted += _ => Tab.ConnectTo(le.Text);
                r.AddChild(go);
                v.AddChild(r);
                var chk = UiKit.Label(LanTexts.CheckTag(LanTab.HostName(lan, Tab.Picked), Tab.Picked), 17, UiKit.TEXT_DIM, "semi");
                chk.name = "LanCheckTag";
                chk.style.whiteSpace = WhiteSpace.Normal;
                v.AddChild(chk);
            }
        }

        /// <summary>status_text(): the status line under the tabs.</summary>
        public string StatusText() => Tab.StatusText();

        /// <summary>signature(): what the list shows (it is built again when this changes).</summary>
        public string Signature() => Tab.Signature();

        /// <summary>fill(list): JOIN's list: every host found, a tap picks it (its code is typed above). A host of another
        /// version of the game is listed too, as UPDATE NEEDED (it cannot be picked), with which phone needs it.</summary>
        public void Fill(UiBox list)
        {
            Lan lan = Tab.Game.Lan;
            if (lan == null || lan.Role != "join")
                return;
            int i = 0;
            foreach (string id in lan.Hosts.Keys())
            {
                var h = lan.Hosts[id] as GDict;
                bool old = Lan.NeedsUpdate(h);
                var row = new UiBox(false);
                row.Separation = 14;
                var col = new UiBox(true);
                UiLayout.SetSizeFlagsHorizontal(col, UiLayout.SIZE_EXPAND_FILL);
                col.AddChild(UiKit.Label(LanTexts.HostRow(LanTab.HostName(lan, id), id), 22, old ? UiKit.TEXT_DIM : UiKit.TEXT, "bold"));
                if (old)
                {
                    var why = UiKit.Label(LanTexts.UpdateText(h, lan.Proto), 16, UiKit.TEXT_DIM, "semi");
                    why.name = GStr.Format("LanUpdate_%d", i);
                    why.style.whiteSpace = WhiteSpace.Normal;
                    col.AddChild(why);
                }
                row.AddChild(col);
                bool picked = !old && id == Tab.Picked;
                var b = old ? UiKit.Button(LanTexts.UPDATE_NEEDED, 17, "dark", new Vector2(210f, 56f))
                    : UiKit.Button(picked ? LanTexts.PICKED : LanTexts.JOIN, 19, picked ? "dark" : "primary", new Vector2(170f, 56f));
                b.name = GStr.Format("LanHost_%d", i);
                if (old)
                    b.Disabled = true;
                else
                    b.Pressed += () => Tab.Pick(id);
                row.AddChild(b);
                list.AddChild(row);
                i += 1;
            }
        }

        /// <summary>
        /// lobby_friends.gd _text_field(placeholder, max_len, digits_only): a text box in the lobby's style (the
        /// chamfered dark box, a yellow frame while it has the focus); digits_only keeps only 0-9 and opens the number
        /// keyboard. Its filter runs before any handler added after it (Godot's signal order).
        /// </summary>
        public static UiLineEdit TextField(string placeholder, int maxLen, bool digitsOnly)
        {
            var le = new UiLineEdit();
            le.PlaceholderText = placeholder;
            le.MaxLength = maxLen;
            UiLayout.SetSizeFlagsHorizontal(le, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetCustomMinimumSize(le, new Vector2(150f, 56f));
            le.keyboardType = digitsOnly ? TouchScreenKeyboardType.NumberPad : TouchScreenKeyboardType.Default;
            le.AddThemeFontOverride("bold");
            le.AddThemeFontSizeOverride(24);
            var br = new[] { "br" };
            le.AddThemeStyleboxOverride("normal", UiKit.Chamfer(new Color(0f, 0f, 0f, 0.72f), 8, 1, UiColor.WithAlpha(UiKit.LINE, 0.18f), 14f, br));
            le.AddThemeStyleboxOverride("focus", UiKit.Chamfer(new Color(0f, 0f, 0f, 0.72f), 8, 2, UiKit.TEXT, 14f, br));
            le.AddThemeColorOverride("font_color", UiKit.TEXT);
            le.AddThemeColorOverride("caret_color", UiKit.TEXT);
            if (digitsOnly)
            {
                le.TextChanged += t =>
                {
                    string d = RoomTexts.Digits(t);
                    if (d != t)
                    {
                        le.Text = d;
                        le.CaretColumn = GStr.Length(d);
                    }
                };
            }
            return le;
        }
    }
}
