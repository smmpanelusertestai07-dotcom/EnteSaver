using NUnit.Framework;

namespace WolfArena.Game.Tests
{
    public class GameAssemblyTests
    {
        [Test]
        public void TheGameAssemblyLoads()
        {
            Assert.That(typeof(WolfArena.Game.GameAssembly).Assembly.GetName().Name, Is.EqualTo(WolfArena.Game.GameAssembly.Name));
        }
    }
}
