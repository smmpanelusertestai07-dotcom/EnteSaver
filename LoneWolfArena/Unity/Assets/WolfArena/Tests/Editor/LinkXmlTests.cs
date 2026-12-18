using System;
using System.Linq;
using System.Reflection;
using System.Xml;
using NUnit.Framework;
using UnityEngine;

namespace WolfArena.EditorTools.Tests
{
    /// <summary>
    /// Assets/WolfArena/link.xml, the game's own assemblies' part (the sp-secure lane): every assembly and class it names is
    /// there (the linker keeps nothing for a name that is not, and a release build strips at the level High), and the
    /// classes it keeps for JsonUtility still read their JSON. Whether a stripped player keeps them: the integrator's
    /// hardened test APK (WA_HARDEN=1) on a phone.
    /// </summary>
    public class LinkXmlTests
    {
        const string LinkXml = "Assets/WolfArena/link.xml";

        static XmlDocument Load()
        {
            var doc = new XmlDocument();
            doc.Load(LinkXml);
            Assert.That(doc.DocumentElement?.Name, Is.EqualTo("linker"));
            return doc;
        }

        static Assembly Loaded(string name) =>
            AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == name);

        /// <summary>A link.xml type name ("Ns.Outer/Inner") as reflection writes it ("Ns.Outer+Inner").</summary>
        static Type TypeOf(string assembly, string fullname)
        {
            var found = Loaded(assembly);
            Assert.That(found, Is.Not.Null, "link.xml names the assembly " + assembly + ", which is not in the project");
            var type = found.GetType(fullname.Replace('/', '+'), false);
            Assert.That(type, Is.Not.Null, "link.xml names " + fullname + ", which " + assembly + " does not have");
            return type;
        }

        [Test]
        public void EveryClassOfTheGamesAssembliesItNamesIsThere()
        {
            int count = 0;
            foreach (XmlElement assembly in Load().DocumentElement.ChildNodes.OfType<XmlElement>().Where(e => e.Name == "assembly"))
            {
                string name = assembly.GetAttribute("fullname");
                if (!name.StartsWith("WolfArena.", StringComparison.Ordinal))
                    continue;   // (the class libraries' lines: the relay lane's, checked on a phone by the goldens APK)
                Assert.That(assembly.GetAttribute("ignoreIfMissing"), Is.Empty, name + ": the game's own assembly is never missing");
                foreach (XmlElement type in assembly.ChildNodes.OfType<XmlElement>().Where(e => e.Name == "type"))
                {
                    TypeOf(name, type.GetAttribute("fullname"));
                    Assert.That(type.GetAttribute("preserve"), Is.EqualTo("all"), type.GetAttribute("fullname") + ": kept whole");
                    count++;
                }
            }
            Assert.That(count, Is.GreaterThanOrEqualTo(3));
        }

        [Test]
        public void TheStatusAnswerStillReadsTheServersJson()
        {
            var answer = TypeOf("WolfArena.Net", "WolfArena.Net.StatusResult/Answer");
            object read = JsonUtility.FromJson("{\"ok\":true,\"err\":\"maintenance\"}", answer);
            Assert.That(read, Is.Not.Null);
            Assert.That(Field<bool>(read, "ok"), Is.True);
            Assert.That(Field<string>(read, "err"), Is.EqualTo("maintenance"));
        }

        [Test]
        public void TheContainersCollidersStillReadTheirFile()
        {
            var boxes = TypeOf("WolfArena.Game", "WolfArena.Game.World.MapBuilder/CollisionBoxes");
            TypeOf("WolfArena.Game", "WolfArena.Game.World.MapBuilder/CollisionBox");
            object read = JsonUtility.FromJson(
                "{\"collision_boxes\":[{\"center\":[0,1.2955,-1.1845],\"size\":[6.058,2.591,0.069]}]}", boxes);
            var list = Field<Array>(read, "collision_boxes");
            Assert.That(list.Length, Is.EqualTo(1));
            var center = Field<float[]>(list.GetValue(0), "center");
            Assert.That(center, Is.EqualTo(new[] { 0f, 1.2955f, -1.1845f }));
            Assert.That(Field<float[]>(list.GetValue(0), "size"), Is.EqualTo(new[] { 6.058f, 2.591f, 0.069f }));
        }

        static T Field<T>(object target, string name)
        {
            var field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, target.GetType().Name + "." + name);
            return (T)field.GetValue(target);
        }
    }
}
