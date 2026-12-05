// The errors and warnings Godot's engine prints while it runs GDScript (ERR_PRINT, WARN_PRINT and the
// "SCRIPT ERROR" of a failed call). The port keeps Godot's words and sends them to the game's log (Services'
// ILog) when one is registered; without one (dotnet tests, early start) they are dropped, as a release Godot
// build without a console would.
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("WolfArena.Core.Tests")]

namespace WolfArena.Core
{
    internal static class GodotLog
    {
        internal static void Error(string text)
        {
            if (Services.TryGet<ILog>(out var log)) log.Error(text);
        }

        internal static void Warn(string text)
        {
            if (Services.TryGet<ILog>(out var log)) log.Warn(text);
        }
    }
}
