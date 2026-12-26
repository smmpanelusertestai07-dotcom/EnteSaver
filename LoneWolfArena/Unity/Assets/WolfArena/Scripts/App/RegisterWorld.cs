// The world lane's step of AppRoot.Start() (AppRoot.cs: each lane adds its own App/Register<Lane>.cs).
using WolfArena.Game.World;

namespace WolfArena.App
{
    public static partial class AppRoot
    {
        /// AUTO graphics (game.gd's AUTO graphics block: AutoGraphics, the service PerfGovernor.Attach takes, and
        /// GameState's StartAutoGraphicsHook; with RegisterData's GameState its first run's guess). The shader warm-up
        /// (shader_warmup.gd: World.ShaderWarmup) is no service: it starts once the boot screen's files are in (StartWatch)
        /// (loading.gd _finish_boot; the ui lane's Loading.StartShaderWarmup calls ShaderWarmup.Create when CanRun).
        static partial void RegisterWorld()
        {
            AutoGraphics.Register();
        }
    }
}
