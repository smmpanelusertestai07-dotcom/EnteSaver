// The data lane's first step of AppRoot.Start() (AppRoot.cs: each lane adds its own App/Register<Lane>.cs).
namespace WolfArena.App
{
    public static partial class AppRoot
    {
        /// ILog, IClock, IFileStore (the files folder, its first-run snapshot of the Godot files made before anything
        /// writes: PLAN 2.5a) and IPlatform: App/Platform/PlatformServices.cs. Then the crash reports' log (Unity only:
        /// App/Platform/CrashLog.cs), once the files folder is open.
        static partial void RegisterPlatform()
        {
            PlatformServices.Register();
            CrashLog.Start();
        }
    }
}
