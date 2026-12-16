// scripts/lobby_coins.gd (main), class PillFx and the bursts it draws (draw_coin_burst, draw_gem_burst): a wallet pill's
// moving parts. Its other drawings are already ported and used from here: draw_shine, draw_glint and gem_glint_at are
// the coins lane's CoinsDraw, draw_mini_gem is PaidArt.DrawMiniGem (a port of the same function).
//
// What the port does in Unity's terms:
//   - The PillFx Control is this element (CoinPillFx / GemPillFx), over the whole pill: LobbyWallets.WalletPill adds it
//     after the pill's own drawing ("<pill>Draw"), so it is painted over it. It takes no touch (MOUSE_FILTER_IGNORE).
//     It draws on its Canvas2D ("<name>Draw"), as Lobby.DrawnButton's buttons do.
//   - _process is Process(delta): the element's scheduler runs it every frame while the element is on a panel.
//   - _ready connects to the Server's signals. Here the element follows ServerApi's CoinsChanged (and the COINS pill
//     its CoinsAdded) while it is on a panel: AttachToPanelEvent, then DetachFromPanelEvent. So nothing stays
//     connected to the server when the lobby goes (LobbyWallets' own rule).
//   - _on_full (SERVER IS FULL, once a run) is not here: the lobby calls LobbyHooks.ServerFull (CoinsPopups.FullNotice)
//     at its start and when the server turns full.
//   - global_position is the element's worldBound, in the panel's design space (Godot's canvas). A notice line that
//     was not laid out yet counts from 0, as a node at the origin would.
//   - LobbyNet.toast is the social lane's (lobby_net.gd): it goes through the Toast hook below (App's SocialIntegration).
using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// lobby_coins.gd class PillFx: "A pill's moving parts, drawn over it: its icon's shine and the burst of what
    /// arrives (coins for the COINS pill, diamonds for the DIAMONDS one). Redrawn only while one runs." What arrives:
    /// the wallet going up from a known count (Server.coins_changed), or a payment found paid (Server.coins_added,
    /// the COINS pill's only), which also says "+N COINS ADDED".
    /// </summary>
    public sealed class PillFx : VisualElement
    {
        /// <summary>Coins or diamonds that arrive: a small burst out of their pill ..</summary>
        public const float BURST_S = 1.1f;
        /// <summary>.. its "+N" centred this far under the pill (or the notice strip) ..</summary>
        public const float PLUS_FROM = 14f;
        /// <summary>.. sinking this much while it fades.</summary>
        public const float PLUS_FALL = 10f;
        /// <summary>Half the "+N"'s height (22 px numbers).</summary>
        public const float PLUS_HALF = 12f;
        /// <summary>LobbyNet.TOAST_TOP: where a toast goes when it does not go under the wallets.</summary>
        public const float TOAST_TOP = 10f;

        /// <summary>
        /// LobbyNet.toast(owner_lobby, text, caption, on_tap, icon_name, top): the social lane's toast (lobby_net.gd),
        /// which App's SocialIntegration sets before the first scene (the social screens' SocialLobby.Toast). Null: no
        /// toast; the burst and the sound still go.
        /// </summary>
        public static Action<Lobby, string, string, Action, string, float> Toast;

        /// <summary>The DIAMONDS pill's (else the COINS pill's).</summary>
        public readonly bool Gem;
        /// <summary>What it draws on (named "<name>Draw").</summary>
        public readonly Canvas2D Canvas;
        /// <summary>burst_t: seconds into the burst (-1: none).</summary>
        public float BurstT { get; private set; } = -1f;
        /// <summary>burst_n: the "+N" it shows ..</summary>
        public long BurstN { get; private set; }
        /// <summary>plus_drop: .. this much lower than under the pill: under the notice strip while it shows.</summary>
        public float PlusDrop { get; private set; }

        readonly Lobby lobby;
        readonly Action<long> onCoins, onAdded;
        long last = -1;
        bool shineWas;
        string plusText = "";
        ServerApi followed;

        static ServerApi Server => Services.TryGet<ServerApi>(out var s) ? s : null;

        public PillFx(Lobby lobby, bool gem)
        {
            this.lobby = lobby;
            Gem = gem;
            name = gem ? "GemPillFx" : "CoinPillFx";
            pickingMode = PickingMode.Ignore;
            UiKit.FullRect(this);
            Canvas = new Canvas2D { name = name + "Draw" };
            Canvas.Draw += Draw;
            Add(Canvas);
            onCoins = _ => OnCoins();
            onAdded = OnAdded;
            last = Count();
            RegisterCallback<AttachToPanelEvent>(_ =>
            {
                Follow(Server);
                last = Count();
            });
            RegisterCallback<DetachFromPanelEvent>(_ => Follow(null));
            schedule.Execute(ts => Process(ts.deltaTime / 1000f)).Every(0);
        }

        /// <summary>The server whose signals the pill follows (null: none, off a panel).</summary>
        void Follow(ServerApi server)
        {
            if (server == followed)
                return;
            if (followed != null)
            {
                followed.CoinsChanged -= onCoins;
                if (!Gem)
                    followed.CoinsAdded -= onAdded;
            }
            followed = server;
            if (server != null)
            {
                server.CoinsChanged += onCoins;
                if (!Gem)
                    server.CoinsAdded += onAdded;
            }
        }

        /// <summary>_count: "This pill's wallet (-1 until the server said both)."</summary>
        public long Count()
        {
            var server = Server;
            if (server == null || !server.WalletsKnown())
                return -1;
            return Gem ? server.WinCoins : server.DepositCoins;
        }

        /// <summary>_on_coins: "The wallet went up from a known count: coins (or diamonds) arrived." The pill is drawn
        /// again too.</summary>
        public void OnCoins()
        {
            long n = Count();
            if (last >= 0 && n > last)
                Burst(n - last);
            last = n;
            if (parent is UiButton pill)
                lobby?.RedrawOf(pill);
        }

        /// <summary>_on_added: "A payment found paid (Server.check_orders): the burst and "+N COINS ADDED", over the
        /// bare lobby under the wallets, the notice line and the "+N" (none of them covered), else (a page open over
        /// them) where every toast goes."</summary>
        public void OnAdded(long n)
        {
            Burst(n);
            if (lobby == null || lobby.panel == null)
                return;
            UiKit.Play("ui_select", -2.0);
            float top = lobby.Bare() ? PlusBottom() + 8f : TOAST_TOP;
            var at = lobby;
            Toast?.Invoke(at, CoinsTexts.AddedText(n), CoinsTexts.ADDED_CAPTION, () => at.OpenCoins(""), "v_player", top);
        }

        /// <summary>burst: the burst of `n` from its start, its "+N" under the notice strip while the line shows.</summary>
        public void Burst(long n)
        {
            BurstT = 0f;
            BurstN = n;
            plusText = GStr.Format("+%d", n);
            PlusDrop = NoticeDrop();
            Canvas.QueueRedraw();
        }

        /// <summary>notice_drop: "How much lower than right under the pill the "+N" goes: under the lobby's notice strip
        /// while the notice line shows (LobbyNotice, the wallet bar's neighbour), never over its words; 0 else."</summary>
        public float NoticeDrop()
        {
            VisualElement bar = parent?.parent;
            VisualElement line = bar?.parent != null ? UiKit.Child(bar.parent, "LobbyNotice") : null;
            if (line == null || !VisibleInTree(line))
                return 0f;
            return NoticeDrop(Top(line), Top(this) + Height());
        }

        /// <summary>notice_drop's sum: the notice line's top `lineTop` and this pill's bottom `pillEnd`, on the
        /// screen.</summary>
        public static float NoticeDrop(float lineTop, float pillEnd)
        {
            float stripEnd = lineTop + LobbyRules.NOTICE_STRIP_Y + LobbyRules.NOTICE_STRIP_H;
            return Mathf.Max(0f, stripEnd - pillEnd + PLUS_HALF - PLUS_FROM + 4f);
        }

        /// <summary>plus_y: "The "+N"'s centre `k` (0..1) into the burst, in this pill's coordinates."</summary>
        public float PlusY(float k) => PlusY(k, Height(), PlusDrop);

        /// <summary>plus_y for a pill `height` high, the "+N" `drop` lower.</summary>
        public static float PlusY(float k, float height, float drop) => height + drop + PLUS_FROM + PLUS_FALL * k;

        /// <summary>plus_bottom: "The lowest the "+N" goes, on the screen (a toast about it drops under this)."</summary>
        public float PlusBottom() => Top(this) + PlusY(1f) + PLUS_HALF;

        /// <summary>_shine_t: seconds into the icon's SHINE_S cycle (the two pills take turns: the DIAMONDS' half a
        /// cycle later).</summary>
        public float ShineT()
        {
            double t = UiTime.TicksMs / 1000.0 + (Gem ? CoinsDraw.SHINE_S * 0.5 : 0.0);
            return (float)(t % CoinsDraw.SHINE_S);
        }

        /// <summary>_process: the burst runs on and is drawn again; else drawn again while the shine runs and once
        /// more after it.</summary>
        public void Process(float delta)
        {
            bool shine = ShineT() < CoinsDraw.SHINE_LEN;
            if (BurstT >= 0f)
            {
                BurstT += delta;
                if (BurstT > BURST_S)
                    BurstT = -1f;
                Canvas.QueueRedraw();
            }
            else if (shine || shineWas)
                Canvas.QueueRedraw();
            shineWas = shine;
        }

        /// <summary>_draw: the icon's shine (the coin's band, the gem's glint), then the burst and its "+N" (on its
        /// Canvas at each repaint).</summary>
        public void Draw(ICanvas2D ci)
        {
            Vector2 s = ci.Size;
            var c = new Vector2(21f, s.y * 0.5f - 1f);
            float st = ShineT();
            if (st < CoinsDraw.SHINE_LEN)
            {
                if (Gem)
                    CoinsDraw.DrawGlint(ci, CoinsDraw.GemGlintAt(c, 11.5f), 9f, st / CoinsDraw.SHINE_LEN);
                else
                    CoinsDraw.DrawShine(ci, c, 12f, st / CoinsDraw.SHINE_LEN);
            }
            if (BurstT >= 0f)
            {
                float k = BurstT / BURST_S;
                if (Gem)
                    DrawGemBurst(ci, c, k);
                else
                    DrawCoinBurst(ci, c, k);
                HudDraw.Text(ci, plusText, new Vector2(s.x * 0.5f, PlusY(k, s.y, PlusDrop)), 22,
                    UiColor.WithAlpha(Gem ? CoinsDraw.GEM_BLUE : CoinsDraw.GREEN, 1f - k * k), 1, 3, "number");
            }
        }

        /// <summary>Control.size.y: the element's height, the pill's TOUCH_MIN until it is laid out.</summary>
        float Height()
        {
            float h = layout.height;
            return float.IsNaN(h) || h <= 0f ? UiKit.TOUCH_MIN : h;
        }

        /// <summary>Control.global_position.y: the element's top on the screen (0 until it is laid out).</summary>
        static float Top(VisualElement e)
        {
            float y = e.worldBound.y;
            return float.IsNaN(y) ? 0f : y;
        }

        /// <summary>CanvasItem.is_visible_in_tree: the element and every one above it shown.</summary>
        static bool VisibleInTree(VisualElement e)
        {
            for (; e != null; e = e.hierarchy.parent)
                if (!UiLayout.IsVisible(e))
                    return false;
            return true;
        }

        // ---------------------------------------------------------------- the bursts

        /// <summary>The burst's bit `i` (0..8) `t` seconds out of `c`: thrown up and out, then falling (draw_coin_burst's
        /// and draw_gem_burst's p).</summary>
        public static Vector2 BurstBit(Vector2 c, int i, float t)
        {
            double ang = -Math.PI * 0.5 + (i / 8.0 - 0.5) * Math.PI * 1.1;
            double speed = 110.0 + 50.0 * (i * 0.618 % 1.0);
            return c + new Vector2((float)Math.Cos(ang), (float)Math.Sin(ang)) * (float)speed * t + new Vector2(0f, 300f * t * t);
        }

        /// <summary>draw_coin_burst: "A small burst of coins out of `c` (k 0..1): they jump up and out, fall and
        /// fade."</summary>
        public static void DrawCoinBurst(ICanvas2D ci, Vector2 c, float k)
        {
            if (k < 0f || k > 1f)
                return;
            float t = k * BURST_S;
            float a = 1f - k * k;
            for (int i = 0; i < 9; i++)
            {
                Vector2 p = BurstBit(c, i, t);
                ci.DrawSetTransform(p, 0f, new Vector2(Mathf.Abs(Mathf.Cos(t * 10f + i)) * 0.8f + 0.2f, 1f));
                ci.DrawCircle(Vector2.zero, 6f, UiColor.WithAlpha(UiKit.ACCENT_EDGE, a));
                ci.DrawCircle(new Vector2(-0.6f, -0.6f), 4.4f, UiColor.WithAlpha(UiKit.ACCENT, a));
            }
            ci.DrawSetTransform(Vector2.zero, 0f, Vector2.one);
        }

        /// <summary>draw_gem_burst: "A small burst of diamonds out of `c` (k 0..1), as draw_coin_burst's coins."</summary>
        public static void DrawGemBurst(ICanvas2D ci, Vector2 c, float k)
        {
            if (k < 0f || k > 1f)
                return;
            float t = k * BURST_S;
            for (int i = 0; i < 9; i++)
                PaidArt.DrawMiniGem(ci, BurstBit(c, i, t), 6.5f, Mathf.Abs(Mathf.Cos(t * 9f + i)) * 0.7f + 0.3f, 1f - k * k);
        }
    }
}
