using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// The runtime settings' cleaning against Godot's own (Goldens/Server/clean.json, make_server.gd at the pin
    /// 19eeff1): default_cfg, then clean_cfg, clean_int, clean_amounts, clean_packs, clean_text and clean_url on odd
    /// inputs (JSON text as an answer brings it; "ints": its whole numbers as the game's own literals). An output
    /// that is not a String is compared as JSON.stringify's text (sorted keys; an int and a float stay apart).
    /// </summary>
    public class ServerCleanTests
    {
        [Test]
        public void DefaultCfgIsGodots()
        {
            Golden.NeedRuntime();
            Assert.That(Golden.Out(ServerApi.DefaultCfg()), Is.EqualTo(Golden.Str(Golden.Load("clean.json")["default_cfg"])));
            var api = new ServerApi(null, new TestClock(), null, null, null);
            Assert.That(Golden.Out(api.Cfg), Is.EqualTo(Golden.Str(Golden.Load("clean.json")["default_cfg"])), "a new run's settings");
        }

        [Test]
        public void CleanCfgIsGodotsForEveryInput()
        {
            Golden.NeedRuntime();
            foreach (object c in Golden.List("clean.json", "clean_cfg"))
            {
                var e = Golden.Obj(c);
                object raw = Golden.Input(Golden.Str(e["json"]), (bool)e["ints"]);
                Assert.That(Golden.Out(ServerApi.CleanCfg(raw)), Is.EqualTo(Golden.Str(e["out"])), "clean_cfg " + e["json"]);
            }
        }

        [Test]
        public void CleanIntIsGodotsForEveryInput()
        {
            Golden.NeedRuntime();
            foreach (object c in Golden.List("clean.json", "clean_int"))
            {
                var e = Golden.Obj(c);
                object v = Golden.Input(Golden.Str(e["json"]), (bool)e["ints"]);
                long got = ServerApi.CleanInt(v, Golden.Long(e["lo"]), Golden.Long(e["hi"]), Golden.Long(e["def"]));
                Assert.That(Golden.Out(got), Is.EqualTo(Golden.Str(e["out"])), "clean_int " + e["json"] + " " + e["lo"] + ".." + e["hi"]);
            }
        }

        [Test]
        public void CleanAmountsIsGodotsForEveryInput()
        {
            Golden.NeedRuntime();
            foreach (object c in Golden.List("clean.json", "clean_amounts"))
            {
                var e = Golden.Obj(c);
                object v = Golden.Input(Golden.Str(e["json"]), (bool)e["ints"]);
                Assert.That(Golden.Out(ServerApi.CleanAmounts(v, Golden.Long(e["hi"]), Golden.Long(e["most"]))), Is.EqualTo(Golden.Str(e["out"])),
                    "clean_amounts " + e["json"] + " hi " + e["hi"] + " most " + e["most"]);
            }
        }

        [Test]
        public void CleanPacksIsGodotsForEveryInput()
        {
            Golden.NeedRuntime();
            foreach (object c in Golden.List("clean.json", "clean_packs"))
            {
                var e = Golden.Obj(c);
                object v = Golden.Input(Golden.Str(e["json"]), (bool)e["ints"]);
                Assert.That(Golden.Out(ServerApi.CleanPacks(v)), Is.EqualTo(Golden.Str(e["out"])), "clean_packs " + e["json"]);
            }
        }

        [Test]
        public void CleanTextIsGodotsForEveryInput()
        {
            Golden.NeedRuntime();
            foreach (object c in Golden.List("clean.json", "clean_text"))
            {
                var e = Golden.Obj(c);
                object v = Golden.Input(Golden.Str(e["json"]), false);
                Assert.That(ServerApi.CleanText(v, Golden.Long(e["most"])), Is.EqualTo(Golden.Str(e["out"])), "clean_text " + e["json"] + " " + e["most"]);
            }
        }

        [Test]
        public void CleanUrlIsGodotsForEveryInput()
        {
            Golden.NeedRuntime();
            foreach (object c in Golden.List("clean.json", "clean_url"))
            {
                var e = Golden.Obj(c);
                object v = Golden.Input(Golden.Str(e["json"]), false);
                Assert.That(ServerApi.CleanUrl(v), Is.EqualTo(Golden.Str(e["out"])), "clean_url " + e["json"]);
            }
        }
    }
}
