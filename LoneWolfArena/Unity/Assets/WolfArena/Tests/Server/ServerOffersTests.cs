using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// What the server's settings say past Godot's clean_cfg (Tools/ported_from/gap_money.txt): the team sizes a paid room may be
    /// made for (cfg.paid_sizes), the coins a withdrawal needs bought (cfg.withdraw_min_bought, with the account's own "bought"),
    /// and which version its min_version_code is compared with (the installed one). Godot's own keys: ServerUnitTests and the
    /// goldens, which know no paid_sizes and no withdraw_min_bought.
    /// </summary>
    [Category("Golden")]
    public class ServerOffersTests
    {
        static GDict Dict(params object[] kv)
        {
            var d = new GDict();
            for (int i = 0; i + 1 < kv.Length; i += 2)
                d[(string)kv[i]] = kv[i + 1];
            return d;
        }

        static List<object> List(params object[] v) => new List<object>(v);

        static ServerApi With(object paidSizes)
        {
            var api = new ServerApi(null, new TestClock(), null, null, null);
            api.SetCfg(ServerApi.CleanCfg(paidSizes == null ? new GDict() : Dict("paid_sizes", paidSizes)));
            return api;
        }

        [Test]
        public void PaidSizesAreTheServersAmongTheGamesOwn()
        {
            Assert.That(With(null).PaidSizes(), Is.EqualTo(List(1L, 2L, 4L)), "a server that does not say: every team size");
            Assert.That(With(List(1L)).PaidSizes(), Is.EqualTo(List(1L)));
            Assert.That(With(List(4L, 1.0, 1L)).PaidSizes(), Is.EqualTo(List(1L, 4L)), "once each, in rising order");
            Assert.That(With(List(2L, 8L)).PaidSizes(), Is.EqualTo(List(2L)), "a size this build does not play is left out");
            foreach (object odd in new object[] { List(), List(8L), List("1"), "1", 1L, List(true), List(1.5) })
                Assert.That(With(odd).PaidSizes(), Is.EqualTo(List(1L, 2L, 4L)), "none of them known: every one");
            // a page may keep what it was given
            ServerApi api = With(List(1L));
            api.PaidSizes().Add(4L);
            Assert.That(api.PaidSizes(), Is.EqualTo(List(1L)));
        }

        [Test]
        public void ASizeTakenAwayChangesTheSettings()
        {
            ServerApi api = With(null);
            int told = 0;
            api.ConfigChanged += () => told++;
            api.SetCfg(ServerApi.CleanCfg(Dict("paid_sizes", List(1L))));
            Assert.That(told, Is.EqualTo(1), "the pages hear of it");
            api.SetCfg(ServerApi.CleanCfg(Dict("paid_sizes", List(1L))));
            Assert.That(told, Is.EqualTo(1));
        }

        /// The draft's team size kept while the server offers it, else the smallest offered (as PickFee for the fee).
        [Test]
        public void PickSizeKeepsTheSizeWhileItIsOffered()
        {
            Assert.That(With(List(1L, 2L)).PickSize(2), Is.EqualTo(2));
            Assert.That(With(List(1L, 2L)).PickSize(4), Is.EqualTo(1));
            Assert.That(With(null).PickSize(4), Is.EqualTo(4));
        }

        /// The rupees of bought coins a withdrawal needs, as the server says them (0: no such rule); -1 while it did not say.
        [Test]
        public void TheCoinsAWithdrawalNeedsBoughtAreTheServers()
        {
            var api = new ServerApi(null, new TestClock(), null, null, null);
            Assert.That(api.WithdrawMinBought(), Is.EqualTo(-1), "before the first answer");
            void Says(object min) => api.SetCfg(ServerApi.CleanCfg(Dict("withdraw_min_bought", min)));
            Says(10L);
            Assert.That(api.WithdrawMinBought(), Is.EqualTo(10));
            Says(25.0);
            Assert.That(api.WithdrawMinBought(), Is.EqualTo(25), "a whole number of JSON");
            Says(0L);
            Assert.That(api.WithdrawMinBought(), Is.EqualTo(0), "switched off");
            foreach (object odd in new object[] { -1L, 1.5, "10", true, null, ServerApi.AMOUNT_MAX + 1 })
            {
                Says(odd);
                Assert.That(api.WithdrawMinBought(), Is.EqualTo(-1), "not one: not known (" + odd + ")");
            }
            Assert.That(ServerApi.DefaultCfg().Has("withdraw_min_bought"), Is.False, "Godot's keys stay Godot's");
        }

        /// The release 33 of a server whose minimum is 33 plays; with the minimum 34 it must update. The newest release this
        /// build knows (BuildInfo.HighestRelease) is compared only while the installed code is not known, and for a test build,
        /// whose codes are above every release's.
        [Test]
        public void TheMinimumVersionIsComparedWithTheInstalledOne()
        {
            var api = new ServerApi(null, new TestClock(), null, null, null);
            void Minimum(long code) => api.SetCfg(ServerApi.CleanCfg(Dict("min_version_code", code)));
            int newest = BuildInfo.HighestRelease().Code;
            Assert.That(newest, Is.GreaterThanOrEqualTo(ServerApi.VERSION_CODE), "the last Godot game's, or a release's of this game");
            Assert.That(api.InstalledCode, Is.EqualTo(newest));
            Minimum(newest + 1);
            Assert.That(api.UpdateNeeded(), Is.True, "not known: the newest release's");
            api.InstalledCode = 33;
            Assert.That(ServerApi.VERSION_CODE, Is.LessThan(33));
            Minimum(33);
            Assert.That(api.UpdateNeeded(), Is.False, "the release the minimum asks for");
            Minimum(34);
            Assert.That(api.UpdateNeeded(), Is.True, "a newer one asked");
            foreach (long none in new long[] { 0, -5, BuildInfo.UnityVersionCode })
            {
                api.InstalledCode = none;
                Assert.That(api.InstalledCode, Is.EqualTo(newest), "no release's code: " + none);
            }
        }
    }
}
