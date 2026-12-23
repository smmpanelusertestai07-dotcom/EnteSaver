// scripts/server_api.gd at the pin 19eeff1: the texts the pages show for coins, rupees, errors and times:
// wallets_known, wallet_text, coins_text, inr_text, pack_text, buy_err_text, withdraw_err, wd_state_text, left_text,
// ist_text.
using System.Globalization;
using WolfArena.Core;

namespace WolfArena.Server
{
    public sealed partial class ServerApi
    {
        /// Whether both wallets can be shown: the coins are known and the server said their WINNING part.
        public bool WalletsKnown() => Coins >= 0 && WinKnown;

        /// A wallet's count as the pages write it (win_coins, deposit_coins): "--" until both are known.
        public string WalletText(long n) => CoinsText(WalletsKnown() ? n : -1);

        /// The coin pill's text: the count, "--" while it is not known.
        public static string CoinsText(long n) => n < 0 ? "--" : n.ToString(CultureInfo.InvariantCulture);

        /// Rupees as the page writes them: "₹10", "₹10.50" ("" for none). A whole number of rupees (within Godot's
        /// is_equal_approx) has no paise; a text that is a number is read as one.
        public static string InrText(object v)
        {
            if (IsNum(v))
            {
                double f = GV.Float(v);
                return GMath.IsEqualApprox(f, GMath.Roundf(f)) ? GStr.Format("₹%d", GV.Int(f)) : GStr.Format("₹%.2f", f);
            }
            if (v is string s && GStr.IsValidFloat(s))
                return InrText(GStr.ToFloat(s));
            return "";
        }

        /// A pack card's text: "100 COINS ₹100" ("₹10.50" for a price with paise).
        public static string PackText(GDict p) =>
            GStr.StripEdges(GStr.Format("%d COINS %s", GV.Int(p.Get("coins", 0L)), InrText(p.Get("inr", 0L))));

        /// What BUY COINS says for an error code; data: the whole answer (its own reason: AnswerText).
        public static string BuyErrText(string err, GDict data = null)
        {
            string said = data != null && err != null ? AnswerText(err, data) : "";
            return said == "" && err != null && BUY_ERR_TEXT.TryGetValue(err, out string text) ? text : ErrText(err, data);
        }

        /// What WITHDRAW says for an error code; data: the answer, for 402 "buy" {need, bought} (whole rupees: what
        /// the rule needs bought in all, and what this account has bought so far) how much more to buy. A code it
        /// does not know says what ErrText says.
        public static string WithdrawErr(string err, GDict data = null)
        {
            if (err == "buy" && data != null)
            {
                long need = IsNum(data.Get("need")) ? GV.Int(data.Get("need", 0L)) : 0;
                long bought = IsNum(data.Get("bought")) ? GV.Int(data.Get("bought", 0L)) : 0;
                if (need > 0)
                    return bought > 0 && bought < need ? GStr.Format(WITHDRAW_BUY_MORE_FMT, need - bought) : GStr.Format(WITHDRAW_BUY_FMT, need);
            }
            return err != null && WITHDRAW_ERR_TEXT.TryGetValue(err, out string text) ? text : ErrText(err, data);
        }

        /// A withdrawal's state as its chip says it (REQUESTED, PAID, REJECTED).
        public static string WdStateText(string state) =>
            state != null && WD_STATES.TryGetValue(state, out string text) ? text : "REQUESTED";

        /// "CLOSES IN 12:34" ("" when not known).
        public static string LeftText(long ms)
        {
            if (ms < 0)
                return "";
            long s = ms / 1000;
            return GStr.Format("CLOSES IN %d:%02d", s / 60, s % 60);
        }

        /// A time in India's clock (unix ms): "04 DEC 2026  ·  18:42 IST".
        public static string IstText(long ms)
        {
            if (ms <= 0)
                return "";
            DateParts d = DatetimeFromUnixTime(ms / 1000 + IST_S);
            return GStr.Format("%02d %s %d  ·  %02d:%02d IST", d.Day, MONTHS[(int)GMath.Clampi(d.Month - 1, 0, 11)], d.Year, d.Hour, d.Minute);
        }

        /// The fields of Godot's Time.get_datetime_dict_from_unix_time (UTC, the proleptic Gregorian calendar).
        internal struct DateParts
        {
            public long Year, Month, Day, Hour, Minute, Second;
        }

        /// Godot's Time.get_datetime_dict_from_unix_time(unix seconds): the time of the day from posmod(t, 86400),
        /// the day from floor(t / 86400.0) counted in whole years and months from 1970-01-01 (no year limit, unlike
        /// System.DateTime: a time past 9999 gives year 10000 as in Godot).
        internal static DateParts DatetimeFromUnixTime(long unixTime)
        {
            const long DAY = 86400;
            var d = new DateParts();
            long dayClock = ((unixTime % DAY) + DAY) % DAY;
            d.Second = dayClock % 60;
            d.Minute = dayClock / 60 % 60;
            d.Hour = dayClock / 3600;
            long dayNumber = (long)System.Math.Floor(unixTime / (double)DAY);
            // days since 1970-01-01 -> year, month, day (H. Hinnant's civil_from_days: the same days Godot's
            // year-by-year count gives, in constant time)
            long z = dayNumber + 719468;
            long era = (z >= 0 ? z : z - 146096) / 146097;
            long doe = z - era * 146097;
            long yoe = (doe - doe / 1460 + doe / 36524 - doe / 146096) / 365;
            long doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
            long mp = (5 * doy + 2) / 153;
            d.Day = doy - (153 * mp + 2) / 5 + 1;
            d.Month = mp < 10 ? mp + 3 : mp - 9;
            d.Year = yoe + era * 400 + (d.Month <= 2 ? 1 : 0);
            return d;
        }
    }
}
