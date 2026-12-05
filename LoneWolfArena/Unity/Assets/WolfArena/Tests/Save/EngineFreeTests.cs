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
            var assembly = typeof(WolfArena.Save.GameState).Assembly;
            var references = assembly.GetReferencedAssemblies().Select(a => a.Name).ToArray();
            Assert.That(references.Where(n => n.StartsWith("UnityEngine") || n.StartsWith("UnityEditor")), Is.Empty);
            Assert.That(assembly.GetName().Name, Is.EqualTo("WolfArena.Save"));
        }
    }
}
