using NUnit.Framework;
using WolfArena.Net;

namespace WolfArena.Net.Tests
{
    public class StatusResultTests
    {
        [Test]
        public void OkIsHttp200WithOkTrue()
        {
            var result = StatusResult.From(200, "{\"ok\":true,\"v\":1,\"test_mode\":false}", null, 123);
            Assert.That(result.Ok, Is.True);
            Assert.That(result.Line, Is.EqualTo("server OK 123 ms"));
        }

        [Test]
        public void ServerErrorShowsTheCodeAndItsErr()
        {
            var result = StatusResult.From(503, "{\"ok\":false,\"err\":\"maintenance\"}", "HTTP/1.1 503 Service Unavailable", 80);
            Assert.That(result.Ok, Is.False);
            Assert.That(result.Line, Is.EqualTo("server error: HTTP 503 maintenance"));
        }

        [Test]
        public void NoAnswerIsNotReachable()
        {
            var result = StatusResult.From(0, "", "Cannot resolve destination host", 8000);
            Assert.That(result.Ok, Is.False);
            Assert.That(result.Line, Is.EqualTo("server not reachable: Cannot resolve destination host"));
        }

        [Test]
        public void AnAnswerThatIsNotJsonIsNotOk()
        {
            var result = StatusResult.From(200, "<html>captive portal</html>", null, 40);
            Assert.That(result.Ok, Is.False);
            Assert.That(result.Line, Is.EqualTo("server error: HTTP 200 (answer not understood)"));
        }

        [Test]
        public void OkFalseIsNotOk()
        {
            Assert.That(StatusResult.From(200, "{\"ok\":false}", null, 5).Ok, Is.False);
        }
    }
}
