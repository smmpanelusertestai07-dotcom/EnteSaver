using WolfArena.Core;

namespace WolfArena.UI
{
    /// <summary>The app-lifetime services of the UI assembly, registered by AppRoot's UI step
    /// (Scripts/App/RegisterUi.cs, which adds the App-side ones).</summary>
    public static class UiServices
    {
        /// <summary>IUiFonts: ui.gd font(), the game's fonts made on first use.</summary>
        public static void Register()
        {
            Services.Register<IUiFonts>(new UiFonts());
        }
    }
}
