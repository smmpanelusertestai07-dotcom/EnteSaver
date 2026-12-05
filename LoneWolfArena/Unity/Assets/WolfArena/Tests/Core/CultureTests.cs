// The culture the tests run under. Tools/dotnet_test.sh runs every engine-free test twice, the second time
// with WA_TEST_CULTURE=de-DE (a culture that writes 1,5 for 1.5, as a phone's language may: PLAN 2.9), and
// CultureFixture.cs makes the whole test assembly run under it. These tests prove the de-DE run really is
// one, and that Godot's texts do not follow it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using NUnit.Framework;

namespace WolfArena.Core.Tests
{
    [TestFixture]
    public sealed class CultureTests
    {
        [Test]
        public void TestsRunUnderTheCultureThatWaTestCultureNames()
        {
            string wanted = Environment.GetEnvironmentVariable("WA_TEST_CULTURE");
            if (string.IsNullOrEmpty(wanted))
            {
                Assert.Pass("WA_TEST_CULTURE is not set: the tests run under the machine's culture");
            }
            Assert.That(CultureInfo.CurrentCulture.Name, Is.EqualTo(wanted));
            Assert.That(CultureInfo.CurrentUICulture.Name, Is.EqualTo(wanted));
            string onNewThread = null;
            var thread = new Thread(() => onNewThread = CultureInfo.CurrentCulture.Name);
            thread.Start();
            thread.Join();
            Assert.That(onNewThread, Is.EqualTo(wanted), "a thread a test starts has the culture too");
            if (wanted == "de-DE")
            {
                // The reason for the run: here .NET's own number texts have a decimal comma.
                Assert.That(1.5.ToString(), Is.EqualTo("1,5"));
            }
        }

        [Test]
        public void GodotTextsDoNotFollowTheCulture()
        {
            var d = new GDict { ["x"] = 1.5, ["y"] = -1234567.25, ["z"] = new List<object> { 0.1, 1e20, 2.5e-5 } };
            Assert.That(GodotJson.Stringify(d), Is.EqualTo("{\"x\":1.5,\"y\":-1234567.25,\"z\":[0.1,100000000000000000000.0,0.000025]}"));
            Assert.That(GodotJson.Stringify(d, "", true, true), Is.EqualTo("{\"x\":1.5,\"y\":-1234567.25,\"z\":[0.1,1e+20,2.5e-05]}"));
            Assert.That(GV.Str(d), Is.EqualTo("{ \"x\": 1.5, \"y\": -1234567.25, \"z\": [0.1, 100000000000000000000.0, 0.000025] }"));
            Assert.That(GV.Float("1.5"), Is.EqualTo(1.5));
            Assert.That(GV.Float("1,5"), Is.EqualTo(1.0));
            Assert.That(GV.Int("1.5"), Is.EqualTo(1L));
            var back = (GDict)GodotJson.ParseString("{\"x\":1.5,\"y\":-1234567.25}");
            Assert.That(back["x"], Is.EqualTo(1.5));
            Assert.That(back["y"], Is.EqualTo(-1234567.25));
        }
    }
}
