namespace WolfArena.Save
{
    /// <summary>
    /// WolfArena.Save (engine-free): the local save formats, read and written exactly as the Godot game
    /// does (scripts/server_api.gd, autoload/guard.gd, autoload/game.gd and friends), so a player who
    /// updates keeps the account, coins, diamonds, outfits and settings. No engine in it.
    /// </summary>
    public static class SaveAssembly
    {
        public const string Name = "WolfArena.Save";
    }
}
