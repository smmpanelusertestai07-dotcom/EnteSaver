using NUnit.Framework;

namespace WolfArena.Game.Tests
{
    public class GameAssemblyTests
    {
        [Test]
        public void TheGameAssemblyLoads()
        {
            Assert.That(typeof(WolfArena.Game.GodotSpace).Assembly.GetName().Name, Is.EqualTo("WolfArena.Game"));
        }
    }
}
