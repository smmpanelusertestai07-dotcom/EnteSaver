using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// The texts the pages show, against Godot's own (Goldens/Server/texts.json, make_server.gd at the pin
    /// 2e3ed58): err_text, buy_err_text and withdraw_err for every error word the server answers with;
    /// closed_why, refused_why, err_why and full_text in 13 settings states; coins_text, wallet_text, inr_text,
    /// pack_text, wd_state_text, left_text, ist_text.
    /// </summary>
    [Category("Golden")]
    public class ServerTextTests
    {
        /// <summary>The error words that are this game's own on purpose: [Godot's, ours] (Tools/ported_from/gap_doors.txt NO ACCOUNT FOR
        /// THIS PHONE).</summary>
        static readonly Dictionary<string, (string godot, string ours)> NOT_AS_GODOT = new Dictionary<string, (string godot, string ours)>(StringComparer.Ordinal)
        {
            ["accounts"] = ("TOO MANY REQUESTS, TRY LATER", ServerApi.CROWDED_TEXT),
        };

        static string Ours(string err, string godot)
        {
            if (!NOT_AS_GODOT.TryGetValue(err, out var change))
                return godot;
            Assert.That(godot, Is.EqualTo(change.godot), err + ": Godot's, at the pin");
            return change.ours;
        }

        [Test]
        public void ErrTextIsGodotsForEveryWord()
        {
            foreach (object c in Golden.List("texts.json", "err_text"))
            {
                var pair = (List<object>)c;
                Assert.That(ServerApi.ErrText(Golden.Str(pair[0])), Is.EqualTo(Ours(Golden.Str(pair[0]), Golden.Str(pair[1]))), "err_text " + pair[0]);
            }
        }

        [Test]
        public void BuyErrTextIsGodotsForEveryWord()
        {
            foreach (object c in Golden.List("texts.json", "buy_err_text"))
            {
                var pair = (List<object>)c;
                Assert.That(ServerApi.BuyErrText(Golden.Str(pair[0])), Is.EqualTo(Ours(Golden.Str(pair[0]), Golden.Str(pair[1]))), "buy_err_text " + pair[0]);
            }
        }

        [Test]
        public void WithdrawErrIsGodotsForEveryWordAndNeed()
        {
            // 402 "buy" {need, bought}: how much more to buy (whole rupees: int() of a float), else the word's text
            foreach (object c in Golden.List("texts.json", "withdraw_err"))
            {
                var e = Golden.Obj(c);
                var data = (GDict)Golden.Input(Golden.Str(e["json"]), (bool)e["ints"]);
                Assert.That(ServerApi.WithdrawErr(Golden.Str(e["err"]), data), Is.EqualTo(Ours(Golden.Str(e["err"]), Golden.Str(e["text"]))),
                    "withdraw_err " + e["err"] + " " + e["json"]);
            }
            Assert.That(ServerApi.WithdrawErr("buy"), Is.EqualTo("BUY COINS FIRST, THEN WITHDRAW"), "no answer's data");
        }

        [Test]
        public void CoinsTextIsGodots()
        {
            foreach (object c in Golden.List("texts.json", "coins_text"))
            {
                var pair = (List<object>)c;
                Assert.That(ServerApi.CoinsText(Golden.Long(pair[0])), Is.EqualTo(Golden.Str(pair[1])));
            }
        }

        [Test]
        public void WalletTextIsGodotsBeforeAndAfterBothWalletsAreKnown()
        {
            var api = new ServerApi(null, new TestClock(), null, null, null);
            foreach (object c in Golden.List("texts.json", "wallet_text"))
            {
                var e = (List<object>)c;
                if ((bool)e[0])
                {
                    api.Coins = 50;              // (as an answer with both wallets leaves it: wallets_known)
                    api.WinKnown = true;
                }
                Assert.That(api.WalletText(Golden.Long(e[1])), Is.EqualTo(Golden.Str(e[2])), "wallet_text " + e[1] + " known " + e[0]);
            }
        }

        [Test]
        public void InrTextIsGodots()
        {
            // "₹%d" for a whole number (is_equal_approx: 99999.99 is "₹99999"), else "₹%.2f" (Godot's rounding:
            // 10.005 -> 10.01, 10.555 -> 10.55); a text that is a number read as one; "" for anything else
            Golden.NeedMath();
            foreach (object c in Golden.List("texts.json", "inr_text"))
            {
                var e = Golden.Obj(c);
                Assert.That(ServerApi.InrText(Golden.Input(Golden.Str(e["json"]), (bool)e["ints"])), Is.EqualTo(Golden.Str(e["text"])),
                    "inr_text " + e["json"]);
            }
        }

        [Test]
        public void PackTextIsGodots()
        {
            Golden.NeedMath();
            foreach (object c in Golden.List("texts.json", "pack_text"))
            {
                var e = Golden.Obj(c);
                var pack = (GDict)Golden.Input(Golden.Str(e["json"]), (bool)e["ints"]);
                Assert.That(ServerApi.PackText(pack), Is.EqualTo(Golden.Str(e["text"])), "pack_text " + e["json"]);
            }
        }

        [Test]
        public void WdStateTextIsGodots()
        {
            foreach (object c in Golden.List("texts.json", "wd_state_text"))
            {
                var pair = (List<object>)c;
                Assert.That(ServerApi.WdStateText(Golden.Str(pair[0])), Is.EqualTo(Golden.Str(pair[1])), "wd_state_text " + pair[0]);
            }
        }

        [Test]
        public void LeftTextIsGodots()
        {
            foreach (object c in Golden.List("texts.json", "left_text"))
            {
                var pair = (List<object>)c;
                Assert.That(ServerApi.LeftText(Golden.Long(pair[0])), Is.EqualTo(Golden.Str(pair[1])), "left_text " + pair[0]);
            }
        }

        [Test]
        public void IstTextIsGodots()
        {
            Golden.NeedMath();
            foreach (object c in Golden.List("texts.json", "ist_text"))
            {
                var pair = (List<object>)c;
                Assert.That(ServerApi.IstText(Golden.Long(pair[0])), Is.EqualTo(Golden.Str(pair[1])), "ist_text " + pair[0]);
            }
        }

        [Test]
        public void IstTextsDateIsGodotsTimeGetDatetimeDict()
        {
            // Time.get_datetime_dict_from_unix_time as ist_text uses it (ms / 1000 + IST_S): the day, month, year,
            // hour and minute of each golden text, to year 10000 (past System.DateTime's last day)
            foreach (object c in Golden.List("texts.json", "ist_text"))
            {
                var pair = (List<object>)c;
                long ms = Golden.Long(pair[0]);
                string text = Golden.Str(pair[1]);
                if (ms <= 0)
                {
                    Assert.That(text, Is.EqualTo(""));
                    continue;
                }
                // "05 DEC 2025  ·  21:30 IST"
                string[] parts = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                var d = ServerApi.DatetimeFromUnixTime(ms / 1000 + ServerApi.IST_S);
                string[] hm = parts[4].Split(':');
                Assert.That(d.Day, Is.EqualTo(long.Parse(parts[0], CultureInfo.InvariantCulture)), text);
                Assert.That(ServerApi.MONTHS[(int)d.Month - 1], Is.EqualTo(parts[1]), text);
                Assert.That(d.Year, Is.EqualTo(long.Parse(parts[2], CultureInfo.InvariantCulture)), text);
                Assert.That(d.Hour, Is.EqualTo(long.Parse(hm[0], CultureInfo.InvariantCulture)), text);
                Assert.That(d.Minute, Is.EqualTo(long.Parse(hm[1], CultureInfo.InvariantCulture)), text);
            }
            var leap = ServerApi.DatetimeFromUnixTime(951782400);       // 2000-02-29 00:00:00 UTC (a 400-year leap day)
            Assert.That(new[] { leap.Year, leap.Month, leap.Day, leap.Hour }, Is.EqualTo(new long[] { 2000, 2, 29, 0 }));
            var before = ServerApi.DatetimeFromUnixTime(-1);              // 1969-12-31 23:59:59 (posmod and floor)
            Assert.That(new[] { before.Year, before.Month, before.Day, before.Hour, before.Minute, before.Second },
                Is.EqualTo(new long[] { 1969, 12, 31, 23, 59, 59 }));
        }

        [Test]
        public void WhyTextsAreGodotsInEverySettingsState()
        {
            // closed_why / refused_why / err_why for every part and word, full_text and withdraw_priced, after the
            // settings came (set_cfg(clean_cfg(raw))) and after 503 "maintenance" / 403 "off" answers (_closed_now)
            Golden.NeedMath();
            foreach (object s in Golden.List("texts.json", "why"))
            {
                var e = Golden.Obj(s);
                string state = Golden.Str(e["state"]);
                var api = new ServerApi(null, new TestClock(), null, null, null);
                api.SetCfg(ServerApi.CleanCfg(Golden.Input(Golden.Str(e["cfg"]), false)));
                foreach (object n in (List<object>)e["closed_now"])
                {
                    var call = (List<object>)n;
                    api.ClosedNow((bool)call[0], Golden.Str(call[1]), Golden.Str(call[2]));
                }
                Assert.That(Golden.Out(api.Cfg), Is.EqualTo(Golden.Str(e["cfg_after"])), state + ": the settings");
                Assert.That(api.WithdrawPriced(), Is.EqualTo((bool)e["withdraw_priced"]), state + ": withdraw_priced");
                // (this game's own words, ServerConstsTests.NOT_AS_GODOT, with the number Godot's have)
                long most = GV.Int(api.Cfg["max_accounts"]);
                Assert.That(Golden.Str(e["full_text"]), Is.EqualTo(GStr.Format(ServerConstsTests.NOT_AS_GODOT["SERVER_FULL_FMT"].godot, most)), state + ": Godot's full_text");
                Assert.That(api.FullText(), Is.EqualTo(GStr.Format(ServerConstsTests.NOT_AS_GODOT["SERVER_FULL_FMT"].ours, most)), state + ": full_text");
                foreach (object c in (List<object>)e["closed_why"])
                {
                    var pair = (List<object>)c;
                    Assert.That(api.ClosedWhy(Golden.Str(pair[0])), Is.EqualTo(Golden.Str(pair[1])), state + ": closed_why " + pair[0]);
                }
                foreach (object c in (List<object>)e["refused_why"])
                {
                    var t = (List<object>)c;
                    Assert.That(api.RefusedWhy(Golden.Str(t[0]), Golden.Str(t[1])), Is.EqualTo(Golden.Str(t[2])), state + ": refused_why " + t[0] + " " + t[1]);
                }
                foreach (object c in (List<object>)e["err_why"])
                {
                    var t = (List<object>)c;
                    Assert.That(api.ErrWhy(Golden.Str(t[0]), Golden.Str(t[1])), Is.EqualTo(Golden.Str(t[2])), state + ": err_why " + t[0] + " " + t[1]);
                }
            }
        }

        [Test]
        public void SettingsThatChangeSayConfigChangedOnce()
        {
            // set_cfg: config_changed only when anything in them changed
            var api = new ServerApi(null, new TestClock(), null, null, null);
            int said = 0;
            api.ConfigChanged += () => said++;
            api.SetCfg(ServerApi.DefaultCfg());
            Assert.That(said, Is.EqualTo(0), "the same settings again");
            var off = ServerApi.DefaultCfg();
            ((GDict)off["features"])["buy"] = false;
            api.SetCfg(off);
            api.SetCfg(off.Duplicate(true));
            Assert.That(said, Is.EqualTo(1));
            Assert.That(api.Feature("buy"), Is.False);
            Assert.That(api.Feature("chat"), Is.True, "a part this build does not know: on");
        }
    }
}
