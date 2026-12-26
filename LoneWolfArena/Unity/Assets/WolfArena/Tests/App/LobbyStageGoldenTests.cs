// sp-fixnow (S18, the lobby's goldens): the lobby stage's half of Goldens/UI/lobby.json (Goldens/UI/make_lobby.gd: the
// constants of scripts/lobby.gd at the pin 45b75c41 as Godot 4.7.2 evaluates them), held to LobbyStage and LobbyEntry
// (the App assembly; the UI's and the coins' half is Tests/UI/LobbyGoldenTests', which also checks that every constant
// of the golden is held by one of the two or named as not in the port yet). Where Godot keeps [alone, in the line-up]
// (KEY_ANGLE, FILL_POS, FILL_RANGE) the stage has the first (the line-up is TODO(lineup)); where it keeps
// [3D scale, MSAA] per graphics level (STAGE_QUALITY) the stage has the scales (its MSAA steps are not ported:
// LobbyEntry.ApplyQuality says why). A float is held as the float the port keeps: (float) of Godot's double, exactly,
// but MODEL_YAW, which the port works out in float maths (Mathf.PI - 0.12f) and Godot in double (PI - 0.12): one float
// step apart (3e-7 rad). The stage's colours are the game's own (Tools/ported_from/look.txt, THE LOBBY'S YARD), so the three the
// golden has are held to that.
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    public class LobbyStageGoldenTests
    {
        const string LOBBY = "scripts/lobby.gd";

        static GDict constants;

        /// <summary>lobby.json's scripts/lobby.gd constants (Goldens/ found by walking up from the working folder, the
        /// project folder in Unity; Godot's own JSON reader: every number a double).</summary>
        static GDict LobbyGd
        {
            get
            {
                if (constants != null)
                    return constants;
                string dir = Directory.GetCurrentDirectory();
                while (dir != null && !Directory.Exists(Path.Combine(dir, "Goldens")))
                    dir = Path.GetDirectoryName(dir);
                Assert.That(dir, Is.Not.Null, "no Goldens folder above " + Directory.GetCurrentDirectory());
                string path = Path.Combine(dir, "Goldens", "UI", "lobby.json");
                Assert.That(File.Exists(path), Is.True, "missing golden Goldens/UI/lobby.json");
                bool ok = GodotJson.TryParse(File.ReadAllText(path, Encoding.UTF8), out object data, out int line, out string why);
                Assert.That(ok, Is.True, "Goldens/UI/lobby.json, line " + line + ": " + why);
                Assert.That(((GDict)data).Get("pin"), Is.EqualTo("45b75c41"));
                constants = (GDict)((GDict)((GDict)data).Get("constants")).Get(LOBBY);
                return constants;
            }
        }

        static object Value(string name)
        {
            Assert.That(LobbyGd.Has(name), Is.True, LOBBY + " has no " + name + " in the golden");
            return LobbyGd.Get(name);
        }

        static float F(object o) => (float)(double)o;

        static List<object> L(object o) => (List<object>)o;

        static Color C(object o) => new Color(F(L(o)[0]), F(L(o)[1]), F(L(o)[2]), F(L(o)[3]));

        static Vector3 V(object o) => new Vector3(F(L(o)[0]), F(L(o)[1]), F(L(o)[2]));

        [Test]
        public void ThePodiumTheCameraAndTheModelAreLobbyGds()
        {
            Assert.That(LobbyStage.PODIUM_TOP, Is.EqualTo(F(Value("PODIUM_TOP"))), "PODIUM_TOP");
            Assert.That(LobbyStage.PODIUM_BACK, Is.EqualTo(F(Value("PODIUM_BACK"))), "PODIUM_BACK");
            Color.RGBToHSV(LobbyStage.PODIUM_EDGE, out _, out float loud, out _);
            Assert.That(loud, Is.LessThan(0.2f), "PODIUM_EDGE: ours, worn slate");
            Assert.That(LobbyStage.PODIUM_POOL.a, Is.LessThan(C(Value("PODIUM_POOL")).a * 0.5f), "PODIUM_POOL: ours, less than half as strong");
            Assert.That(LobbyStage.CAM_DIST, Is.EqualTo(F(Value("CAM_DIST"))), "CAM_DIST");
            Assert.That(LobbyStage.CAM_Y, Is.EqualTo(F(Value("CAM_Y"))), "CAM_Y");
            Assert.That(LobbyStage.CAM_LOOK_Y, Is.EqualTo(F(Value("CAM_LOOK_Y"))), "CAM_LOOK_Y");
            Assert.That(LobbyStage.CAM_FOV, Is.EqualTo(F(Value("CAM_FOV"))), "CAM_FOV");
            Assert.That(LobbyStage.CAM_WARD_DIST, Is.EqualTo(F(Value("CAM_WARD_DIST"))), "CAM_WARD_DIST");
            Assert.That(LobbyStage.CAM_WARD_Y, Is.EqualTo(F(Value("CAM_WARD_Y"))), "CAM_WARD_Y");
            Assert.That(LobbyStage.CAM_WARD_LOOK_Y, Is.EqualTo(F(Value("CAM_WARD_LOOK_Y"))), "CAM_WARD_LOOK_Y");
            Assert.That(LobbyStage.MODEL_YAW, Is.EqualTo(F(Value("MODEL_YAW"))).Within(1e-6f), "MODEL_YAW (PI - 0.12)");
            Assert.That(Path.GetFileNameWithoutExtension((string)Value("SKYLINE")), Is.EqualTo(Path.GetFileName(LobbyStage.SKYLINE)),
                "SKYLINE: the same picture (assets/ui/lobby_skyline.png; Resources " + LobbyStage.SKYLINE + ")");
        }

        [Test]
        public void TheLightsAreLobbyGdsAlone()
        {
            Color.RGBToHSV(LobbyStage.RIM2_COLOR, out float hue, out float strong, out _);
            Color.RGBToHSV(C(Value("RIM2_COLOR")), out _, out float his, out _);
            Assert.That(hue * 360f, Is.InRange(20f, 40f), "RIM2_COLOR: ours, the low sun's");
            Assert.That(strong, Is.LessThan(his), "RIM2_COLOR: ... and paler");
            Assert.That(LobbyStage.KEY_ANGLE, Is.EqualTo(F(L(Value("KEY_ANGLE"))[0])), "KEY_ANGLE[0]: the key's cone alone");
            Assert.That(LobbyStage.FILL_POS, Is.EqualTo(V(L(Value("FILL_POS"))[0])), "FILL_POS[0]: the fill alone");
            Assert.That(LobbyStage.FILL_RANGE, Is.EqualTo(F(L(Value("FILL_RANGE"))[0])), "FILL_RANGE[0]: the fill alone");
            Assert.That(LobbyStage.FACE_LIGHT_POS, Is.EqualTo(V(Value("FACE_LIGHT_POS"))), "FACE_LIGHT_POS");
            Assert.That(LobbyStage.FACE_LIGHT_AT, Is.EqualTo(V(Value("FACE_LIGHT_AT"))), "FACE_LIGHT_AT (PODIUM_TOP + 1.63 up)");
            Assert.That(LobbyStage.FACE_LIGHT_ANGLE, Is.EqualTo(F(Value("FACE_LIGHT_ANGLE"))), "FACE_LIGHT_ANGLE");
            Assert.That(LobbyStage.FACE_LIGHT_ENERGY, Is.EqualTo(F(Value("FACE_LIGHT_ENERGY"))), "FACE_LIGHT_ENERGY");
        }

        [Test]
        public void TheStagesScalesAreStageQualitys()
        {
            List<object> levels = L(Value("STAGE_QUALITY"));
            Assert.That(LobbyEntry.STAGE_SCALE_3D.Count, Is.EqualTo(levels.Count), "one 3D scale per graphics level");
            for (int g = 0; g < levels.Count; g++)
                Assert.That(LobbyEntry.STAGE_SCALE_3D[g], Is.EqualTo(F(L(levels[g])[0])), "STAGE_QUALITY[" + g + "]'s 3D scale");
        }
    }
}
