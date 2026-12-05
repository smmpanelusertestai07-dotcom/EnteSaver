using System.Linq;
using NUnit.Framework;

namespace WolfArena.Save.Tests
{
    public class EngineFreeTests
    {
        [Test]
        public void TheAssemblyUsesNoEngine()
        {
            // WolfArena.Save is engine-free (noEngineReferences in its asmdef; a netstandard2.1 library under dotnet).
            var references = typeof(WolfArena.Save.SaveAssembly).Assembly.GetReferencedAssemblies().Select(a => a.Name).ToArray();
            Assert.That(references.Where(n => n.StartsWith("UnityEngine") || n.StartsWith("UnityEditor")), Is.Empty);
            Assert.That(WolfArena.Save.SaveAssembly.Name, Is.EqualTo("WolfArena.Save"));
        }
    }
}
