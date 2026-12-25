using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// BUY COINS: scripts/lobby_buy.gd (on main). A pack's tap makes a UPI order on the game's server (ServerApi.Buy:
    /// CREATING ORDER... meanwhile), then the PAY WITH UPI page shows it (PayPage): the order's QR on a white square
    /// (PayQrCard: PayQr from its base64 SVG through QrSvg, PayPrice under it), "Scan with any UPI app", the order ID,
    /// the clock to the QR's end (PayClock, red under RED_S), DOWNLOAD QR (PayDownload: a PNG of the white square into
    /// the phone's Pictures/WolfArena), BACK and CANCEL (both only close the page: AskLeave), the state (PayNote);
    /// GET /v1/buy/&lt;oid&gt; every BUY_POLL_S while the page is open and BUY_LATE_S more after the QR expired (PayWatch):
    /// paid -> PAYMENT RECEIVED (a tick, DONE), failed -> PAYMENT FAILED, expired -> QR EXPIRED (each with TRY AGAIN).
    /// The order is kept on this phone (ServerApi.KeepOrder) until it is finished.
    /// </summary>
    public static class CoinsBuy
    {
        /// <summary>QR_PX: the QR's side on the page.</summary>
        public const float QR_PX = (float)QrSvg.QR_PX;

        /// <summary>OS.get_system_dir(SYSTEM_DIR_PICTURES): the phone's shared Pictures folder ("" none). The app
        /// sets it (WolfArena.App.Pictures).</summary>
        public static Func<string> PicturesDir;

        static ServerApi Api => Services.TryGet(out ServerApi api) ? api : null;

        /// <summary>The mark on the modal of CREATING ORDER, the PAY page and its question LEAVE?: a search waits, and says nothing over
        /// it (LobbyOnline).</summary>
        const string PAYING = "paying";

        /// <summary>`modal` (a frame's Modal) is a payment's: CREATING ORDER, the PAY page or its question LEAVE?.</summary>
        public static bool Paying(VisualElement modal) => modal != null && UiLayout.HasMeta(modal, PAYING);

        /// <summary>start: a pack's tap (and TRY AGAIN's): the order made (Order). Not as Godot: ARE YOU 18 OR OLDER? before it,
        /// where the owner has it asked and the player has not said yes yet (CoinsAdult).</summary>
        public static void Start(IPopupFrame frame, string packId)
        {
            ServerApi api = Api;
            if (api == null || api.PackOf(packId).IsEmpty())
                return;
            UiKit.Play("ui_click", -4.0);
            // A DUO / SQUAD search cannot wait for a payment as QUICK MATCH's does (others count on it): it is stopped first.
            if (Lobby.SearchKind() == "group")
            {
                frame.Notice(CoinsTexts.BUY_TITLE, LobbyRules.CANCEL_SEARCH_FIRST);
                return;
            }
            CoinsAdult.Before(frame, "buy", () => Order(frame, packId), () => CoinsPage.Open(frame));
        }

        /// <summary>start's order: CREATING ORDER... over the COINS page, then the PAY page (or why not; a maintenance or adding coins
        /// switched off: NOT AVAILABLE RIGHT NOW and why; for players of 18 or older only: the question).</summary>
        static void Order(IPopupFrame frame, string packId)
        {
            ServerApi api = Api;
            if (api == null)
                return;
            UiBox v = frame.OpenModal(CoinsTexts.BUY_TITLE, 560f);
            UiLayout.SetMeta(frame.Modal, PAYING, true);
            frame.OnBack = () => CoinsPage.Open(frame);
            var row = new UiBox(false);
            row.Separation = 16;
            v.AddChild(row);
            VisualElement spin = Spinner();
            row.AddChild(spin);
            var l = UiKit.Label(CoinsTexts.CREATING, 22, UiKit.TEXT, "heavy");
            l.name = "BuyWait";
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            l.style.whiteSpace = WhiteSpace.Normal;           // (not in Godot, whose words fit one line: gap_money.txt)
            UiLayout.SetSizeFlagsHorizontal(l, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetSizeFlagsVertical(l, UiLayout.SIZE_FILL);
            row.AddChild(l);
            VisualElement modal = frame.Modal;
            api.Buy(packId, r =>
            {
                if (frame.Modal != modal)
                    return;                          // (the player went back meanwhile: the order is the last one)
                if (r.Ok)
                    OpenPay(frame, r.Data);
                else if (r.Err == ServerApi.ADULT_ERR)
                    CoinsAdult.Ask(frame, "buy", () => Order(frame, packId), () => CoinsPage.Open(frame));
                else if (ServerApi.SaysClosed(r.Err, r.Data))
                    CoinsPage.ClosedNotice(frame, "buy", () => CoinsPage.Open(frame));
                else
                {
                    l.text = ServerApi.BuyErrText(r.Err, r.Data);
                    l.style.color = UiKit.BAD;
                    UiLayout.SetVisible(spin, false);
                }
            });
        }

        /// <summary>spinner: a small turning arc (CREATING ORDER...), drawn again 30 times a second.</summary>
        public static VisualElement Spinner(float px = 40f)
        {
            var c = new VisualElement { name = "Spinner" };
            UiLayout.SetCustomMinimumSize(c, new Vector2(px, px));
            UiLayout.SetMouseFilter(c, UiLayout.MOUSE_FILTER_IGNORE);
            var canvas = new Canvas2D();
            canvas.Draw += ci =>
            {
                float a = UiTime.TicksMs / 1000f * Mathf.PI * 2f;
                ci.DrawArc(ci.Size * 0.5f, px * 0.4f, a, a + Mathf.PI * 1.4f, 24, UiKit.ACCENT, 4f, true);
            };
            c.Add(canvas);
            canvas.schedule.Execute(canvas.QueueRedraw).Every(33);
            return c;
        }

        /// <summary>qr_texture: the QR of an order as a texture (null when its SVG does not load): QrSvg's picture,
        /// its rows turned for Unity (the bottom row first), drawn with no filtering.</summary>
        public static Texture2D QrTexture(string svgB64, float side = QR_PX)
        {
            QrImage img = QrSvg.FromBase64(svgB64, side);
            if (img == null)
                return null;
            int stride = img.Width * 4;
            var rows = new byte[img.Rgba.Length];
            for (int y = 0; y < img.Height; y++)
                Buffer.BlockCopy(img.Rgba, y * stride, rows, (img.Height - 1 - y) * stride, stride);
            var tex = new Texture2D(img.Width, img.Height, TextureFormat.RGBA32, false)
            {
                name = "PayQr", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
            };
            tex.LoadRawTextureData(rows);
            tex.Apply(false, false);
            return tex;
        }

        /// <summary>open_pay: the PAY WITH UPI page of `order` (ServerApi.CleanOrder's). Built again by STAY and TRY
        /// AGAIN. Returns its PayWatch (stepped every frame while the page is on screen).</summary>
        public static PayWatch OpenPay(IPopupFrame frame, GDict order)
        {
            ServerApi api = Api;
            UiBox body = frame.OpenPage(CoinsTexts.PAY_TITLE, false);
            UiLayout.SetMeta(frame.Modal, PAYING, true);
            frame.OnBack = () => AskLeave(frame, order);
            var root = new UiBox(false) { name = "PayPage", Alignment = UiBox.AlignmentMode.Center };
            root.Separation = 40;
            UiLayout.SetSizeFlagsVertical(root, UiLayout.SIZE_EXPAND_FILL);
            body.AddChild(root);
            // the white square: the QR and, under it, the price (DOWNLOAD QR saves exactly this square)
            var white = new UiPanel { name = "PayQrCard" };
            white.AddThemeStyleboxOverride("panel", UiKit.Box(Color.white, 10, 0, Color.clear, 18f));
            UiLayout.SetSizeFlagsVertical(white, UiLayout.SIZE_SHRINK_CENTER);
            root.AddChild(white);
            var wv = new UiBox(true);
            wv.Separation = 6;
            white.AddChild(wv);
            var qr = new UiTextureRect { name = "PayQr" };
            UiLayout.SetCustomMinimumSize(qr, new Vector2(QR_PX, QR_PX));
            qr.StretchMode = UiTextureRect.STRETCH_KEEP_ASPECT_CENTERED;
            Texture2D tex = QrTexture(GV.Str(order.Get("qr_svg", "")));
            qr.Texture = tex;
            wv.AddChild(qr);
            if (tex == null)
            {
                var none = UiKit.Label(CoinsTexts.NO_QR, 18, UiKit.INK, "heavy");
                none.style.unityTextAlign = TextAnchor.UpperCenter;
                wv.AddChild(none);
            }
            var price = UiKit.Label(CoinsTexts.PriceLine(order), 24, UiKit.INK, "heavy");
            price.name = "PayPrice";
            price.style.unityTextAlign = TextAnchor.UpperCenter;
            wv.AddChild(price);
            // the right column: how, the time left, the buttons, the state
            var col = new UiBox(true) { name = "PayInfo" };
            col.Separation = 10;
            UiLayout.SetCustomMinimumSize(col, new Vector2(470f, 0f));
            UiLayout.SetSizeFlagsVertical(col, UiLayout.SIZE_SHRINK_CENTER);
            root.AddChild(col);
            CoinsPage.RealMoney(col, "PayRealMoney", 20, 470f);        // (the test-world build with money alone)
            var how = UiKit.Label(CoinsTexts.HOW, 20, UiKit.TEXT, "semi");
            how.name = "PayHow";
            how.style.whiteSpace = WhiteSpace.Normal;
            col.AddChild(how);
            var oid = UiKit.Label(GStr.Format(CoinsTexts.ORDER_FMT, GV.Str(order.Get("oid", ""))), 14, UiKit.TEXT_DIM, "semi");
            oid.name = "PayOrder";
            col.AddChild(oid);
            var timeRow = new UiBox(false);
            timeRow.Separation = 12;
            col.AddChild(timeRow);
            var tl = UiKit.Label(CoinsTexts.VALID_FOR, 18, UiKit.TEXT_DIM, "bold");
            tl.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiLayout.SetSizeFlagsVertical(tl, UiLayout.SIZE_FILL);
            timeRow.AddChild(tl);
            var left = UiKit.Label(CoinsTexts.Clock(GV.Int(order.Get("ttl", 0L))), 44, UiKit.TEXT, "number");
            left.name = "PayClock";
            timeRow.AddChild(left);
            UiButton save = UiKit.Button(CoinsTexts.DOWNLOAD, 20, "light", new Vector2(0f, UiKit.TOUCH_MIN));
            save.name = "PayDownload";
            save.Disabled = tex == null;
            col.AddChild(save);
            var row = new UiBox(false) { name = "PayButtons" };
            row.Separation = 12;
            col.AddChild(row);
            UiButton back = UiKit.Button("BACK", 20, "dark", new Vector2(0f, UiKit.TOUCH_MIN));
            back.name = "PayBack";
            UiLayout.SetSizeFlagsHorizontal(back, UiLayout.SIZE_EXPAND_FILL);
            back.style.flexBasis = 0f;                       // (the two share the row equally)
            back.Pressed += () => AskLeave(frame, order);
            row.AddChild(back);
            UiButton cancel = UiKit.Button("CANCEL", 20, "dark", new Vector2(0f, UiKit.TOUCH_MIN));
            cancel.name = "PayCancel";
            UiLayout.SetSizeFlagsHorizontal(cancel, UiLayout.SIZE_EXPAND_FILL);
            cancel.style.flexBasis = 0f;
            cancel.Pressed += () => AskLeave(frame, order, true);
            row.AddChild(cancel);
            var note = UiKit.Label(CoinsTexts.WAITING, 17, UiKit.ACCENT, "bold");
            note.name = "PayNote";
            note.style.whiteSpace = WhiteSpace.Normal;
            col.AddChild(note);
            save.Pressed += () => SaveQr(white, order, ok => note.text = ok ? CoinsTexts.SAVED : CoinsTexts.SCREENSHOT);
            // PayWatch: the clock every frame and the order's state every BUY_POLL_S; it goes with the page
            var watch = new PayWatch(order, api != null ? api.BuyState : (Action<string, Action<bool, string, string, long>>)null);
            watch.Ends += state =>
            {
                if (state == "paid")
                    UiKit.Play("ui_click", -2.0);
                ShowEnd(frame, root, order, state);
            };
            watch.PaidLater += coins =>
            {
                if (frame.Modal?.Q("PayPage") == null)   // (STAY: the page is there again, and says it itself)
                    Api?.TellAdded(GV.Str(order.Get("oid", "")), coins);
            };
            Action gone = null;
            gone = () =>
            {
                watch.InTree = false;                    // (the page went with its popup: a late answer shows nothing)
                frame.ModalClosed -= gone;
            };
            frame.ModalClosed += gone;
            string shown = null;
            bool checking = false;
            root.schedule.Execute(ts =>
            {
                string text = watch.Step(UiTime.TicksMs, ts.deltaTime / 1000.0, out bool red);
                if (watch.Checking != checking)
                {
                    checking = watch.Checking;
                    note.text = checking ? CoinsTexts.CHECKING : CoinsTexts.WAITING;
                }
                if (ReferenceEquals(text, shown))
                    return;                              // (the same second: its text and colour are on already)
                shown = text;
                left.text = text;
                left.style.color = red ? UiKit.BAD : UiKit.TEXT;
            }).Every(0);
            return watch;
        }

        /// <summary>ask_leave: BACK (the X, the phone's back, PayBack) and CANCEL (PayCancel) only close the PAY page,
        /// never the order (LEAVE_TEXT); STAY (ConfirmCancel): the same page again.</summary>
        public static void AskLeave(IPopupFrame frame, GDict order, bool cancel = false)
        {
            UiButton stay = frame.Confirm(CoinsTexts.LeaveTitle(cancel), CoinsTexts.LEAVE_TEXT, CoinsTexts.LeaveOk(cancel),
                () => CoinsPage.Open(frame), () => OpenPay(frame, order));
            UiLayout.SetMeta(frame.Modal, PAYING, true);
            UiKit.SetCaption(stay, CoinsTexts.STAY);
        }

        /// <summary>show_end: the end of an order on its page: RECEIVED (a tick, DONE: the COINS page, the first time after the recovery
        /// code's own: CoinsCode), FAILED or EXPIRED (TRY AGAIN).</summary>
        public static void ShowEnd(IPopupFrame frame, VisualElement page, GDict order, string state)
        {
            if (frame.Modal == null || !frame.Modal.Contains(page) || !(page.parent is UiBox host))
                return;                                  // (is_instance_valid: the page went with its popup)
            bool paid = state == "paid";
            UiKit.Child(host, "PayEnd")?.RemoveFromHierarchy();
            UiLayout.SetVisible(page, !paid);
            page.style.opacity = state == "expired" || state == "failed" ? 0.35f : 1f;     // (that QR is no use any more)
            var panel = new UiPanel { name = "PayEnd" };
            UiLayout.SetSizeFlagsHorizontal(panel, UiLayout.SIZE_SHRINK_CENTER);
            UiLayout.SetSizeFlagsVertical(panel, paid ? UiLayout.SIZE_SHRINK_CENTER : UiLayout.SIZE_SHRINK_BEGIN);
            panel.AddThemeStyleboxOverride("panel", UiKit.Chamfer(UiKit.PANEL, 14, 2, paid ? UiKit.ACCENT : UiKit.BAD, 26f, new[] { "tl", "br" }));
            if (paid)
            {
                host.Insert(0, panel);
                host.Sort();
            }
            else
            {
                host.AddChild(panel);
            }
            var v = new UiBox(true) { Alignment = UiBox.AlignmentMode.Center };
            v.Separation = 12;
            panel.AddChild(v);
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.Center };
            row.Separation = 16;
            v.AddChild(row);
            if (paid)
                row.AddChild(Tick());
            var t = UiKit.Label(CoinsTexts.EndText(state, order), paid ? 30 : 24, paid ? UiKit.ACCENT : UiKit.BAD, "heavy");
            t.name = "PayEndText";
            t.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiLayout.SetSizeFlagsVertical(t, UiLayout.SIZE_FILL);
            row.AddChild(t);
            if (paid && Api != null)
            {
                var sub = UiKit.Label(CoinsTexts.HaveText(Api), 18, UiKit.TEXT_DIM, "bold");
                sub.name = "PayEndSub";
                sub.style.unityTextAlign = TextAnchor.UpperCenter;
                v.AddChild(sub);
            }
            if (!paid)
            {
                var sure = UiKit.Label(CoinsTexts.SureText(), 17, UiKit.TEXT, "semi");
                sure.name = "PayEndSure";
                sure.style.whiteSpace = WhiteSpace.Normal;
                sure.style.unityTextAlign = TextAnchor.UpperCenter;
                UiLayout.SetCustomMinimumSize(sure, new Vector2(600f, 0f));
                v.AddChild(sure);
            }
            UiButton b = UiKit.Button(paid ? CoinsTexts.DONE : CoinsTexts.TRY_AGAIN, 22, "primary", new Vector2(240f, UiKit.TOUCH_MIN));
            b.name = paid ? "PayDone" : "PayAgain";
            UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_SHRINK_CENTER);
            v.AddChild(b);
            if (paid)
            {
                void Read() => CoinsCode.AfterPurchase(frame, () => CoinsPage.Open(frame));     // (not in Godot: the recovery code comes by itself)
                b.Pressed += Read;
                frame.OnBack = Read;
            }
            else
            {
                string pack = GV.Str(order.Get("pack", ""));
                b.Pressed += () => Start(frame, pack);
            }
        }

        /// <summary>tick: a drawn tick in a gold ring (PAYMENT RECEIVED).</summary>
        public static VisualElement Tick(float px = 64f)
        {
            return CoinsDraw.Drawn(px, (ci, s) =>
            {
                Vector2 m = s * 0.5f;
                ci.DrawCircle(m, px * 0.46f, UiKit.ACCENT);
                ci.DrawPolyline(new[] { m + new Vector2(-px * 0.22f, 0f), m + new Vector2(-px * 0.06f, px * 0.16f), m + new Vector2(px * 0.24f, -px * 0.17f) },
                    UiKit.INK, px * 0.1f, true);
            }, "PayTick");
        }

        /// <summary>save_qr: DOWNLOAD QR: the white square as a PNG in Pictures/WolfArena (done(false) when it cannot
        /// be written: the page then says TAKE A SCREENSHOT INSTEAD). The screen is taken at the frame's end.</summary>
        public static void SaveQr(VisualElement card, GDict order, Action<bool> done)
        {
            if (card.panel == null)
            {
                done(false);
                return;
            }
            CoinsShot.Take(shot =>
            {
                bool ok;
                try
                {
                    ok = SaveShot(shot, card, order);
                }
                catch (Exception)
                {
                    ok = false;                          // (no folder, no room, no permission: a screenshot instead)
                }
                finally
                {
                    if (shot != null)
                        UnityEngine.Object.Destroy(shot);
                }
                done(ok);
            });
        }

        static bool SaveShot(Texture2D shot, VisualElement card, GDict order)
        {
            if (shot == null || shot.width <= 0 || shot.height <= 0 || card.panel == null)
                return false;
            float k = UiRoot.Scale(new Vector2(shot.width, shot.height));        // screen px per canvas px
            Rect wb = card.worldBound;
            if (!CoinsTexts.QrCrop(wb.x * k, wb.y * k, wb.width * k, wb.height * k, shot.width, shot.height, out int x, out int y, out int w, out int h))
                return false;
            string dir = PicturesDir?.Invoke() ?? "";
            if (dir == "")
                return false;
            dir = Path.Combine(dir, CoinsTexts.SAVE_DIR);
            Directory.CreateDirectory(dir);
            var region = new Texture2D(w, h, TextureFormat.RGBA32, false);
            try
            {
                region.SetPixels(shot.GetPixels(x, shot.height - y - h, w, h));     // (Unity's rows: the bottom one first)
                region.Apply(false, false);
                File.WriteAllBytes(Path.Combine(dir, CoinsTexts.QrFileName(order)), region.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.Destroy(region);
            }
            return true;
        }
    }

    /// <summary>The screen at the end of a frame for DOWNLOAD QR (a coroutine on a hidden object that lives as long as
    /// the app); none outside Play.</summary>
    sealed class CoinsShot : MonoBehaviour
    {
        static CoinsShot instance;

        public static void Take(Action<Texture2D> done)
        {
            if (!Application.isPlaying)
            {
                done(null);
                return;
            }
            if (instance == null)
            {
                var go = new GameObject("CoinsShot") { hideFlags = HideFlags.HideAndDontSave };
                DontDestroyOnLoad(go);
                instance = go.AddComponent<CoinsShot>();
            }
            instance.StartCoroutine(instance.Grab(done));
        }

        IEnumerator Grab(Action<Texture2D> done)
        {
            yield return new WaitForEndOfFrame();
            Texture2D shot;
            try
            {
                shot = ScreenCapture.CaptureScreenshotAsTexture();
            }
            catch (Exception)
            {
                shot = null;
            }
            done(shot);
        }
    }
}
