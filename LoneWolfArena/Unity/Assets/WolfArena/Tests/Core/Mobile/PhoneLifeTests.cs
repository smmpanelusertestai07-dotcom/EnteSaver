// The mobile lane: PhoneLife (Scripts/Core/Mobile/PhoneLife.cs), the app's life as one clean stream: each event once,
// the time away on the right clock, a listener that throws never stops the others. Runs under dotnet too.
using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace WolfArena.Core.Tests
{
    [Category("Golden")]
    public class PhoneLifeTests
    {
        sealed class Lines : ILog
        {
            public readonly List<string> Errors = new List<string>();
            public void Print(string line) { }
            public void Warn(string line) { }
            public void Error(string line) => Errors.Add(line);
        }

        FakeClock clock;
        long boot;
        PhoneLife life;
        Lines log;
        readonly List<string> heard = new List<string>();

        [SetUp]
        public void Make()
        {
            clock = new FakeClock();
            boot = 5000;
            log = new Lines();
            heard.Clear();
            life = new PhoneLife(clock, () => boot, log);
            life.WentAway += () => heard.Add("away");
            life.CameBack += a => heard.Add("back " + a.Ms);
            life.FocusChanged += f => heard.Add("focus " + f);
            life.NetChanged += (b, n) => heard.Add("net " + n);
            life.CallChanged += c => heard.Add("call " + c);
            life.ThermalChanged += (b, n) => heard.Add("heat " + b + ">" + n);
            life.AudioRouteChanged += () => heard.Add("route");
            life.LowMemory += () => heard.Add("memory");
        }

        void Sleep(long monotonicMs, long wallMs, long bootMs)
        {
            clock.TicksMs += monotonicMs;
            clock.UnixMs += wallMs;
            boot += bootMs;
        }

        [Test]
        public void TheStartsResumedAndADoublePauseFireNothingTwice()
        {
            Assert.That(life.SetPaused(false), Is.False, "Unity's resumed as the app starts");
            Assert.That(life.SetPaused(true), Is.True);
            Assert.That(life.SetPaused(true), Is.False, "onPause, then onStop");
            Sleep(10, 10, 10);
            Assert.That(life.SetPaused(false), Is.True);
            Assert.That(life.SetPaused(false), Is.False);
            Assert.That(heard, Is.EqualTo(new[] { "away", "back 10" }));
            Assert.That(life.Resumes, Is.EqualTo(1));
            Assert.That(life.Paused, Is.False);
        }

        [Test]
        public void TheTimeAwayCountsThePhonesSleep()
        {
            life.SetPaused(true);
            Sleep(2000, 600000, 600000);       // the monotonic clock stood still while the phone slept
            life.SetPaused(false);
            Assert.That(life.LastAway.Ms, Is.EqualTo(600000));
            Assert.That(life.LastAway.MonotonicMs, Is.EqualTo(2000));
            Assert.That(life.LastAway.SinceBootMs, Is.EqualTo(600000));
        }

        [Test]
        public void AClockSetBackOrForwardIsNotBelieved()
        {
            var noBoot = new PhoneLife(clock);
            noBoot.SetPaused(true);
            Sleep(3000, -3600000, 0);          // the wall clock set back an hour meanwhile
            noBoot.SetPaused(false);
            Assert.That(noBoot.LastAway.Ms, Is.EqualTo(3000), "the monotonic clock then");
            Assert.That(noBoot.LastAway.SinceBootMs, Is.EqualTo(-1));
            noBoot.SetPaused(true);
            Sleep(4000, 30L * 24 * 3600 * 1000, 0);   // a month forward
            noBoot.SetPaused(false);
            Assert.That(noBoot.LastAway.Ms, Is.EqualTo(4000));
            noBoot.SetPaused(true);
            Sleep(4000, 90000, 0);             // the phone slept 90 s, the wall clock saw it
            noBoot.SetPaused(false);
            Assert.That(noBoot.LastAway.Ms, Is.EqualTo(90000));
        }

        [Test]
        public void ABrokenBootClockFallsBackToTheWallClock()
        {
            var broken = new PhoneLife(clock, () => throw new InvalidOperationException("no JNI"));
            broken.SetPaused(true);
            Sleep(1000, 20000, 0);
            broken.SetPaused(false);
            Assert.That(broken.LastAway.Ms, Is.EqualTo(20000));
            Assert.That(PhoneLife.Away(500, 900, 100, 50).SinceBootMs, Is.EqualTo(-1), "a boot clock that went back");
            Assert.That(PhoneLife.Away(-5, -9, -1, -1).Ms, Is.EqualTo(0), "never below 0");
        }

        [Test]
        public void FocusCallHeatAndNetFireOnlyOnAChange()
        {
            Assert.That(life.Focused, Is.True);
            Assert.That(life.SetFocused(true), Is.False);
            Assert.That(life.SetFocused(false), Is.True);
            Assert.That(life.SetFocused(false), Is.False);
            Assert.That(life.SetCall(false), Is.False);
            Assert.That(life.SetCall(true), Is.True);
            Assert.That(life.SetThermal(0), Is.False);
            Assert.That(life.SetThermal(9), Is.True, "clamped to 6");
            Assert.That(life.Thermal, Is.EqualTo(6));
            Assert.That(life.SetNet(NetSample.Up(NetKind.Wifi)), Is.False, "Wi-Fi until the phone says otherwise");
            Assert.That(life.SetNet(NetSample.Offline), Is.True);
            Assert.That(life.SetNet(NetSample.Offline), Is.False);
            life.AudioRoute();
            life.MemoryLow();
            Assert.That(heard, Is.EqualTo(new[] { "focus False", "call True", "heat 0>6", "net none", "route", "memory" }));
        }

        [Test]
        public void AListenerThatThrowsIsLoggedAndTheOthersStillHear()
        {
            var second = new List<string>();
            life.WentAway += () => throw new InvalidOperationException("boom");
            life.WentAway += () => second.Add("away");
            life.CameBack += a => throw new InvalidOperationException("boom");
            life.CameBack += a => second.Add("back");
            life.NetChanged += (b, n) => throw new InvalidOperationException("boom");
            life.NetChanged += (b, n) => second.Add("net");
            life.SetPaused(true);
            life.SetPaused(false);
            life.SetNet(NetSample.Offline);
            Assert.That(second, Is.EqualTo(new[] { "away", "back", "net" }));
            Assert.That(log.Errors.Count, Is.EqualTo(3));
            Assert.That(log.Errors[0], Does.StartWith("[Phone] a WentAway listener failed"));
        }

        [Test]
        public void TheNetworksLineIsShort()
        {
            Assert.That(NetSample.Offline.ToString(), Is.EqualTo("none"));
            Assert.That(NetSample.Up(NetKind.Wifi).ToString(), Is.EqualTo("wifi validated"));
            var mobile = new NetSample { Kind = NetKind.Mobile, Metered = true, DataSaver = true };
            Assert.That(mobile.ToString(), Is.EqualTo("mobile not-validated metered data-saver"));
            Assert.That(mobile.Online, Is.True, "not validated by Android: maybe online all the same");
            Assert.That(new NetSample { Kind = NetKind.Wifi, Validated = true, CaptivePortal = true }.Online, Is.False);
            Assert.That(NetSample.Up(NetKind.Mobile).Online, Is.True);
        }

        /// NO INTERNET only from a phone that has none (a sign-in page before the network counts as none); with a network it is our
        /// server that does not answer. A line that says something else, and a phone nobody told of, stay as they are.
        [Test]
        public void NoInternetIsSaidOnlyByAPhoneWithoutOne()
        {
            const string LINE = "NO INTERNET: YOUR REPORT WAS NOT SENT.";
            Services.Reset();
            try
            {
                Assert.That(NoAnswer.Line(LINE), Is.EqualTo(LINE), "nobody says how the phone is");
                Services.Register<IPhoneLife>(life);
                foreach (NetSample up in new[] { NetSample.Up(NetKind.Wifi), NetSample.Up(NetKind.Mobile), new NetSample { Kind = NetKind.Mobile } })
                {
                    life.SetNet(up);
                    Assert.That(NoAnswer.Line(LINE), Is.EqualTo("SERVER NOT REACHABLE: YOUR REPORT WAS NOT SENT."), up.ToString());
                }
                foreach (NetSample none in new[] { NetSample.Offline, new NetSample { Kind = NetKind.Wifi, CaptivePortal = true } })
                {
                    life.SetNet(none);
                    Assert.That(NoAnswer.Line(LINE), Is.EqualTo(LINE), none.ToString());
                }
                life.SetNet(NetSample.Up(NetKind.Wifi));
                foreach (string other in new[] { "CONNECTING...", "", null })
                    Assert.That(NoAnswer.Line(other), Is.EqualTo(other));
            }
            finally
            {
                Services.Reset();
            }
        }
    }
}
