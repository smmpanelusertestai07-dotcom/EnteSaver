// Relay lane, STEP 2d: NetPing (scripts/net_ping.gd's engine-free half at the pin 19eeff1), held to
// net_feature_check.gd's _ping (its NetPing rules) here and to Godot's own answers for a range of inputs in
// Goldens/Relay/relay_mqtt.txt (CloudMqttGoldenTests). The relay's PINGRESP that feeds it: CloudMqttTests.
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Net.Protocol.Tests.Relay
{
    [Category("Golden")]
    public sealed class NetPingTests
    {
        static bool Same(GColor a, GColor b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

        [Test]
        public void TheColourBarsAndNumberOfARoundTrip()
        {
            Assert.That(Same(NetPing.Color(99), NetPing.WHITE) && Same(NetPing.Color(100), NetPing.YELLOW)
                && Same(NetPing.Color(199), NetPing.YELLOW) && Same(NetPing.Color(200), NetPing.RED) && Same(NetPing.Color(-1), NetPing.GREY),
                Is.True, "white below GOOD_MS, yellow below FAIR_MS, red from there, grey unknown");
            Assert.That(new[] { NetPing.Bars(40), NetPing.Bars(150), NetPing.Bars(250), NetPing.Bars(400), NetPing.Bars(-1) },
                Is.EqualTo(new long[] { 4, 3, 2, 1, 0 }), "bars by quality, none offline");
            Assert.That(new[] { NetPing.Label(87), NetPing.Label(-1), NetPing.Label(123456) }, Is.EqualTo(new[] { "87", "--", "9999" }),
                "the number as the reference shows it");
        }

        [Test]
        public void ASampleIsAveragedWithTheLastValue()
        {
            Assert.That(NetPing.Smooth(-1, 180), Is.EqualTo(180), "the first as it is");
            Assert.That(NetPing.Smooth(180, 220), Is.EqualTo(200), "then averaged");
            Assert.That(NetPing.Smooth(200, -1), Is.EqualTo(200), "none ignored");
            Assert.That(NetPing.Smooth(-1, 50000), Is.EqualTo(NetPing.MAX_MS), "capped");
            Assert.That(NetPing.Smooth(100, 101), Is.EqualTo(101), "roundi: a half away from zero");
            Assert.That(NetPing.Smooth(0, 1), Is.EqualTo(1));
        }

        [Test]
        public void TheMatchShowsTheOpponentsRoundTripTheRelaysBeforeAndNothingOffline()
        {
            Assert.That(NetPing.MatchMs(140, 230, true), Is.EqualTo(140));
            Assert.That(NetPing.MatchMs(-1, 230, true), Is.EqualTo(230));
            Assert.That(NetPing.MatchMs(140, 230, false), Is.EqualTo(-1));
        }
    }
}
