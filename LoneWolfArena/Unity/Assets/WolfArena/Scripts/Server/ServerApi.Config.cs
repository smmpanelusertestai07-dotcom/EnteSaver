// scripts/server_api.gd at the pin 19eeff1 (1.14.1's UPDATE_HOSTS and direct_strangers: 2e3ed58): the RUNTIME
// SETTINGS (cfg): default_cfg, clean_cfg and the clean_* helpers, fetch_config (GET /v1/status), set_cfg,
// _closed_now, _cfg_soon, the accessors (fees ... update_url, direct_strangers), closed_why, refused_why, err_why,
// withdraw_priced, priced_right, full_text.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Server
{
    public sealed partial class ServerApi
    {
        /// The team sizes the game plays (1 VS 1, 2 VS 2, 4 VS 4): cfg.paid_sizes keeps the ones paid rooms are offered in.
        public static readonly IReadOnlyList<long> PAID_SIZES = new long[] { 1, 2, 4 };

        /// (_cfg_wait) GET /v1/status is out or queued: no other one.
        internal bool CfgWait;

        /// The parts that take coins or pay money out. They count as switched off until this run knows the server's own word on them
        /// (SettingsKnown); every other setting is the built-in one until then. Not in Godot (gap_doors.txt).
        public static readonly IReadOnlyList<string> MONEY_PARTS = new[] { "buy", "paid", "withdraw", "gift" };

        /// Whether this run has the server's settings (a good answer of GET /v1/status: SetCfg). A later question without an answer
        /// leaves the last ones as they are. Nothing of them is kept for the next run: a part may have been switched off since.
        public bool SettingsKnown { get; private set; }

        /// The built-in settings (every key; what a run uses until GET /v1/status answers).
        public static GDict DefaultCfg()
        {
            var features = new GDict();
            features["buy"] = true;
            features["paid"] = true;
            features["withdraw"] = true;
            features["gift"] = true;
            features["direct_strangers"] = true;
            var d = new GDict();
            d["fees"] = Ints(FEES);
            d["packs"] = PacksValue();
            d["withdraw_amounts"] = Ints(WITHDRAW_AMOUNTS);
            d["features"] = features;
            d["notice"] = "";
            d["maintenance"] = "";
            d["min_version_code"] = 0L;
            d["update_url"] = "";
            d["chat_keep_h"] = CHAT_KEEP_H;
            d["max_accounts"] = MAX_ACCOUNTS;
            d["signup_bonus"] = SIGNUP_BONUS;
            d["gift_amounts"] = Ints(GIFT_AMOUNTS);
            d["gift_daily_max"] = GIFT_DAILY_MAX;
            return d;
        }

        /// PACKS as the Godot value it is (an Array of {id, coins, inr} Dictionaries, ints): a new one each time
        /// (PACKS.duplicate(true)).
        public static List<object> PacksValue()
        {
            var list = new List<object>(PACKS.Count);
            foreach (var p in PACKS)
            {
                var d = new GDict();
                d["id"] = p.id;
                d["coins"] = p.coins;
                d["inr"] = p.inr;
                list.Add(d);
            }
            return list;
        }

        /// A list of ints as a Godot Array (a new one each time: duplicate()).
        static List<object> Ints(IReadOnlyList<long> values)
        {
            var list = new List<object>(values.Count);
            foreach (long v in values)
                list.Add(v);
            return list;
        }

        /// GET /v1/status's `cfg` as the pages may use it: every key there, each value checked (its type, its range,
        /// a list's size; a list keeps its numbers once each, in rising order) and else the default: nothing the
        /// server sends can break a page. Anything but a Dictionary: the defaults.
        public static GDict CleanCfg(object raw)
        {
            GDict output = DefaultCfg();
            if (!(raw is GDict c))
                return output;
            List<object> n = CleanAmounts(c.Get("fees"), FEE_MAX, FEES_MAX);
            if (n.Count > 0)
                output["fees"] = n;
            List<object> p = CleanPacks(c.Get("packs"));
            if (p.Count > 0)
                output["packs"] = p;
            n = CleanAmounts(c.Get("withdraw_amounts"), AMOUNT_MAX, AMOUNTS_MAX);
            if (n.Count > 0)
                output["withdraw_amounts"] = n;
            if (c.Get("features") is GDict features)
            {
                var into = (GDict)output["features"];
                foreach (string k in FEATURES)
                {
                    object v = features.Get(k);
                    if (v is bool)
                        into[k] = v;
                }
            }
            output["notice"] = CleanText(c.Get("notice"), CFG_TEXT_MAX);
            output["maintenance"] = CleanText(c.Get("maintenance"), CFG_TEXT_MAX);
            output["min_version_code"] = CleanInt(c.Get("min_version_code"), 0, VERSION_MAX, 0);
            output["update_url"] = CleanUrl(c.Get("update_url"));
            output["chat_keep_h"] = CleanInt(c.Get("chat_keep_h"), 1, CHAT_KEEP_H_MAX, CHAT_KEEP_H);
            output["max_accounts"] = CleanInt(c.Get("max_accounts"), 0, ACCOUNTS_MAX, MAX_ACCOUNTS);
            output["signup_bonus"] = CleanInt(c.Get("signup_bonus"), 0, AMOUNT_MAX, SIGNUP_BONUS);
            n = CleanAmounts(c.Get("gift_amounts"), GIFT_MAX, AMOUNTS_MAX);
            if (n.Count > 0)
                output["gift_amounts"] = n;
            output["gift_daily_max"] = CleanInt(c.Get("gift_daily_max"), 0, GIFT_MAX, GIFT_DAILY_MAX);
            var sizes = new List<object>();
            if (c.Get("paid_sizes") is List<object> said)
                foreach (long size in PAID_SIZES)
                    if (said.Exists(v => CleanInt(v, 1, AMOUNT_MAX, 0) == size))
                        sizes.Add(size);
            if (sizes.Count > 0)
                output["paid_sizes"] = sizes;                // (PaidSizes: every size without it)
            long bought = CleanInt(c.Get("withdraw_min_bought"), 0, AMOUNT_MAX, -1);
            if (bought >= 0)
                output["withdraw_min_bought"] = bought;      // (WithdrawMinBought: not known without it)
            if (c.Get("adult_only") is bool only && only)
                output["adult_only"] = true;                 // (AdultOnly: false without it)
            if (c.Get("cups") is bool cups && cups)
                output["cups"] = true;                       // (CupsOn: false without it)
            if (c.Get(BAY_KEY) is bool bay && bay)
                output[BAY_KEY] = true;                      // (BayOpen: false without it)
            return output;
        }

        /// The rupees an account must have bought coins for before it can withdraw (the server's setting withdraw_min_bought;
        /// 0: no such rule), -1 while the server has not said it. Bought is held to it. Not in Godot (gap_money.txt THE MINIMUM
        /// BEFORE A WITHDRAWAL).
        public long WithdrawMinBought() => Cfg.TryGetValue("withdraw_min_bought", out object v) ? GV.Int(v) : -1;

        /// Whether a JSON value is a number (an int or a float: never a bool).
        public static bool IsNum(object v) => GV.IsNum(v);

        /// A whole number of JSON (a float with no fraction too) from lo to hi, else `def`.
        public static long CleanInt(object v, long lo, long hi, long def)
        {
            if (!IsNum(v))
                return def;
            double f = GV.Float(v);
            if (f != GMath.Floorf(f) || f < lo || f > hi)
                return def;
            return GV.Int(v);
        }

        /// A list of whole numbers from 1 to hi, each once, in rising order; [] when it is not one, empty, or longer
        /// than `most`.
        public static List<object> CleanAmounts(object v, long hi, long most)
        {
            var output = new List<object>();
            if (!(v is List<object> list) || list.Count == 0 || list.Count > most)
                return output;
            foreach (object x in list)
            {
                long k = CleanInt(x, 1, hi, -1);
                if (k < 0)
                    return new List<object>();
                if (!output.Contains(k))
                    output.Add(k);
            }
            output.Sort((a, b) => ((long)a).CompareTo((long)b));
            return output;
        }

        /// The packs BUY COINS sells: [{id, coins, inr (rupees, a number)}], at most PACKS_MAX, each id once (a-z,
        /// 0-9, _ and -); [] when any pack is not one (the defaults are kept then).
        public static List<object> CleanPacks(object v)
        {
            var output = new List<object>();
            if (!(v is List<object> list) || list.Count == 0 || list.Count > PACKS_MAX)
                return output;
            var ids = new HashSet<string>(System.StringComparer.Ordinal);
            foreach (object x in list)
            {
                if (!(x is GDict d))
                    return new List<object>();
                object id = d.Get("id");
                if (!(id is string text) || text.Length == 0 || GStr.Length(text) > PACK_ID_MAX || ids.Contains(text))
                    return new List<object>();
                foreach (char ch in text)
                {
                    if (!((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '_' || ch == '-'))
                        return new List<object>();
                }
                long coinsN = CleanInt(d.Get("coins"), 1, PACK_COINS_MAX, -1);
                object inr = d.Get("inr");
                double rupees = IsNum(inr) ? GV.Float(inr)
                    : (inr is string s && GStr.IsValidFloat(s) ? GStr.ToFloat(s) : -1.0);
                if (coinsN < 0 || rupees < 1.0 || rupees > PACK_INR_MAX)
                    return new List<object>();
                ids.Add(text);
                var pack = new GDict();
                pack["id"] = text;
                pack["coins"] = coinsN;
                pack["inr"] = GMath.Snapped(rupees, 0.01);
                output.Add(pack);
            }
            return output;
        }

        /// A server text as a page shows it: printable, one line, trimmed, at most `most` characters.
        public static string CleanText(object v, long most)
        {
            if (!(v is string text))
                return "";
            var output = new System.Text.StringBuilder(text.Length);
            foreach (char ch in text)
            {
                // (a UTF-16 unit; every code point tested here is one unit, and a pair's halves are kept)
                int u = ch;
                bool odd = u < 32 || u == 127 || (u >= 0x80 && u < 0xA0) || u == 0x2028 || u == 0x2029;
                output.Append(odd ? ' ' : ch);
            }
            return GStr.StripEdges(GStr.Left(GStr.StripEdges(output.ToString()), (int)most));
        }

        /// The update link: an https:// address on the game's download site (its host exactly one of UPDATE_HOSTS: no
        /// other host, port or user name) with nothing odd in it (no spaces, quotes or angle brackets), at most
        /// URL_MAX; "" when it is not one (the UPDATE NEEDED panel then has no link: GET THE NEW VERSION WHERE YOU GOT
        /// THE GAME).
        public static string CleanUrl(object v)
        {
            if (!(v is string s))
                return "";
            if (GStr.Length(s) > URL_MAX || !s.StartsWith("https://", System.StringComparison.Ordinal) || GStr.Length(s) <= "https://".Length)
                return "";
            foreach (char ch in s)
            {
                int u = ch;
                if (u <= 32 || u >= 127 || "\"'<>\\^`{|}".IndexOf(ch) >= 0)
                    return "";
            }
            // the host: what comes before the first "/", "?" or "#" (all of it without one), exactly one of UPDATE_HOSTS
            string rest = s.Substring(8);
            int end = rest.Length;
            foreach (char sep in new[] { '/', '?', '#' })
            {
                int i = rest.IndexOf(sep);
                if (i >= 0)
                    end = Math.Min(end, i);
            }
            if (!Has(UPDATE_HOSTS, rest.Substring(0, end)))
                return "";
            return s;
        }

        /// GET /v1/status (unsigned: before an account exists too): the runtime settings (Cfg; a server with no
        /// `cfg`: the defaults) and the test mode. Again CFG_REFRESH_S later (CFG_MAINT_S in a maintenance;
        /// CFG_RETRY_S when it did not answer; not as Godot, while no answer came this run: HELLO_RETRY_S, as the first
        /// hello, and soon after a hello was answered). done(reply) once it is in (Godot's done gets reply.Ok only).
        public void FetchConfig(Action<ServerReply> done = null)
        {
            if (CfgWait)
                return;
            CfgWait = true;
            CfgT = CFG_REFRESH_S;
            Request("GET", STATUS_PATH, null, r =>
            {
                CfgWait = false;
                if (r.Ok)
                {
                    TestMode = r.Data.Get("test_mode") is bool test && test;   // (not a bool: false, as OnReply's "ok")
                    CfgMs = clock.TicksMs;
                    GDict c = CleanCfg(r.Data.Get("cfg"));
                    bool opens = !SettingsKnown && GV.Equal(c, Cfg);
                    SetCfg(c);
                    if (opens)
                        ConfigChanged?.Invoke();     // (the built-in settings, now the server's word: the money parts show)
                    CfgT = Maintenance() != "" ? CFG_MAINT_S : CFG_REFRESH_S;
                }
                else
                    CfgT = SettingsKnown ? CFG_RETRY_S : HELLO_RETRY_S;
                done?.Invoke(r);
            });
        }

        /// Takes the server's own settings (CleanCfg's): from now on they are known (SettingsKnown); config_changed when
        /// anything in them changed.
        public void SetCfg(GDict c)
        {
            SettingsKnown = true;
            TakeCfg(c);
        }

        /// Settings that are not (all) the server's own word: another call's answer or this phone's storage changed one of them
        /// (ClosedNow, HoldForStorage). Whether the server's settings are known stays as it was.
        void TakeCfg(GDict c)
        {
            if (GV.Equal(c, Cfg))
                return;
            Cfg = c;
            ConfigChanged?.Invoke();
        }

        /// A call answered 503 "maintenance" (`maint`, the server's text `msg`) or 403 "off" (the part `what`
        /// switched off; one this build does not know: nothing to switch): taken at once (the pages say NOT
        /// AVAILABLE RIGHT NOW), the settings asked again CFG_NOW_S later (at most once every CFG_SOON_S for this
        /// reason). (server_api.gd _closed_now)
        internal void ClosedNow(bool maint, string msg, string what)
        {
            GDict c = Cfg.Duplicate(true);
            if (maint)
                c["maintenance"] = msg != "" ? msg : MAINTENANCE_TEXT;
            else if (Has(FEATURES, what))
                ((GDict)c["features"])[what] = false;
            TakeCfg(c);
            CfgSoon();
        }

        /// The settings asked again CFG_NOW_S from now, because of an answer (at most once every CFG_SOON_S).
        /// (server_api.gd _cfg_soon)
        void CfgSoon()
        {
            long now = clock.TicksMs;
            if (CfgSoonMs < 0 || now - CfgSoonMs >= (long)(CFG_SOON_S * 1000.0))
            {
                CfgSoonMs = now;
                CfgT = Math.Min(CfgT, CFG_NOW_S);
            }
        }

        /// The entry fees a paid room may ask now (the create page's row).
        public List<object> Fees() => (List<object>)Cfg["fees"];

        /// The team sizes a paid room may be made for (cfg.paid_sizes; not in Godot, gap_money.txt), rising: a new list
        /// each time. A server that does not say: every size the game plays. It is no key of DefaultCfg, whose keys are
        /// Godot's.
        public List<object> PaidSizes() => Cfg.Get("paid_sizes") is List<object> sizes ? new List<object>(sizes) : Ints(PAID_SIZES);

        /// The draft's team size kept while the server offers it, else the smallest offered (as PickFee for the fee).
        public long PickSize(long size)
        {
            List<object> sizes = PaidSizes();
            return sizes.Contains(size) ? size : GV.Int(sizes[0]);
        }

        /// The packs BUY COINS sells now: [{id, coins, inr}].
        public List<object> Packs() => (List<object>)Cfg["packs"];

        /// The amounts WITHDRAW offers now, in diamonds.
        public List<object> WithdrawAmounts() => (List<object>)Cfg["withdraw_amounts"];

        /// Whether a part of the server is switched on ("buy", "paid", "withdraw", "gift"; any other: on). Not as Godot, where
        /// each is on until the server says otherwise: the money parts (MONEY_PARTS) are off until the server's settings are
        /// known (SettingsKnown), so that nothing shows that the owner may have switched off.
        public bool Feature(string what) => !SwitchedOff(what) && (SettingsKnown || !Has(MONEY_PARTS, what));

        /// Whether a part is switched off, as the server or this build says it: a live-test build keeps the money parts off
        /// whatever the server says (LiveTestBuild.MoneyOff) [sp-release], and so does a test-world build
        /// (TestWorldBuild.MoneyOff), but for its kind with money, where its own world's word counts.
        bool SwitchedOff(string what)
        {
            bool liveTest = ServerConfig.LiveTest, world = ServerConfig.TestWorld;
            if ((liveTest && LiveTestBuild.MoneyOff(what)) || (world && TestWorldBuild.MoneyOff(what)))
                return true;
            return !GV.Truthy(((GDict)Cfg["features"]).Get(what, true));
        }

        /// Whether any money part shows on this phone now (W03: one that is switched off is hidden, not greyed): the paid rooms
        /// or adding coins are on, or this account owns diamonds, in a build that makes the money calls to its server. None: no
        /// page names one (CoinsTexts.Said). The screens' own look: CoinsPage.MoneyShown. Not in Godot.
        public bool MoneyShown() => RoomTexts.PaidCallsOn(BaseUrl()) && (Feature("paid") || Feature("buy") || OwnsDiamonds());

        /// Whether a free match's direct path may go to a player who is not a friend (Cloud.direct_peer_ok in the
        /// Godot game): cfg.features' "direct_strangers", on unless the owner switched it off (a server that does not
        /// say it: on, as before 1.14.1). This game has no direct path (OWNER CHANGE 5 Dec 22:40: online matches go to
        /// the match server; Cloud.Direct is always null), so nothing reads it: it is kept so the setting is cleaned
        /// and means the same in both games.
        public bool DirectStrangers() => Feature("direct_strangers");

        /// The lobby's one-line notice ("" none).
        public string Notice() => GV.Str(Cfg["notice"]);

        /// The maintenance text ("" none: the server is open).
        public string Maintenance() => GV.Str(Cfg["maintenance"]);

        /// Whether this build is too old for the server: the online parts say UPDATE NEEDED.
        public bool UpdateNeeded() => GV.Int(Cfg["min_version_code"]) > InstalledCode;

        /// The versionCode this app is installed with (RoomsHooks.BackInLobby gives the phone's). A test build's codes are above
        /// every release's (BuildInfo.TestCodeBase): it stands for the newest release it knows (BuildInfo.HighestRelease: the
        /// last Godot game's VERSION_CODE until a release of this game is in the table), and so does a code not known (yet).
        public long InstalledCode
        {
            get => installedCode;
            set => installedCode = value >= 1 && value <= BuildInfo.TestCodeBase ? value : BuildInfo.HighestRelease().Code;
        }

        long installedCode = BuildInfo.HighestRelease().Code;

        /// Where the update is ("" no link; a build that opens no web page has none: ServerConfig.MayOpenPage).
        public string UpdateUrl() => ServerConfig.MayOpenPage ? GV.Str(Cfg["update_url"]) : "";

        /// Why the part `what` cannot be used now ("" when it can): the maintenance text, else its OFF_TEXT when the
        /// owner switched it off (said only once the server said it: before its first answer a money part does not show,
        /// Feature, and nothing calls it switched off). Withdrawals are off too while a pack sells a coin for less than a
        /// diamond pays out (WithdrawPriced): no rupee rate is shown for diamonds then.
        public string ClosedWhy(string what = "")
        {
            if (Maintenance() != "")
                return Maintenance();
            if (what != "" && SwitchedOff(what))
                return OFF_TEXT.TryGetValue(what, out string off) ? off : CLOSED_TEXT;
            if (what == "withdraw" && !WithdrawPriced())
                return OFF_TEXT["withdraw"];
            return "";
        }

        /// Why a call about the part `what` ("paid", "buy", "withdraw", "gift"; "" none of them) was refused with
        /// `err` when that is a maintenance or the part switched off (503 "maintenance", 403 "off": the settings took
        /// it already, ClosedNow): the server's text or the part's OFF_TEXT; "" for any other answer.
        public string RefusedWhy(string err, string what = "")
        {
            if (err != "maintenance" && err != "off")
                return "";
            string why = ClosedWhy(what);
            if (why == "")
                why = err == "maintenance" ? MAINTENANCE_TEXT : (OFF_TEXT.TryGetValue(what, out string off) ? off : "");
            return why;
        }

        /// What a page says for the answer `err` to a call about the part `what`: NOT AVAILABLE RIGHT NOW and why
        /// (RefusedWhy) for a maintenance or the part switched off, else ErrText's. data: the whole answer (SaysClosed).
        public string ErrWhy(string err, string what = "", GDict data = null)
        {
            if (!SaysClosed(err, data))
                return ErrText(err, data);
            string why = RefusedWhy(err, what);
            return CLOSED_TEXT + (why != "" ? ": " + why : "");
        }

        /// Whether every pack sold now costs at least DIAMOND_INR a coin (PricedRight): only then may diamonds be
        /// withdrawn at DIAMOND_INR each.
        public bool WithdrawPriced() => PricedRight(Packs());

        /// Whether no pack in `list` ({coins, inr}) sells a coin for less than DIAMOND_INR rupees (a pack without a
        /// number of coins or a price: not priced right).
        public static bool PricedRight(List<object> list)
        {
            foreach (object p in list)
            {
                if (!(p is GDict d) || !IsNum(d.Get("coins")) || !IsNum(d.Get("inr")))
                    return false;
                double c = GV.Float(d["coins"]);
                if (c <= 0.0 || GV.Float(d["inr"]) < c * DIAMOND_INR - 0.001)
                    return false;
            }
            return true;
        }

        /// What the lobby and the COINS page say when a first hello was refused (403 "server_full"), with the
        /// server's own limit.
        public string FullText() => GStr.Format(SERVER_FULL_FMT, GV.Int(Cfg["max_accounts"]));

        static bool Has(IReadOnlyList<string> list, string item)
        {
            foreach (string s in list)
            {
                if (s == item)
                    return true;
            }
            return false;
        }
    }
}
