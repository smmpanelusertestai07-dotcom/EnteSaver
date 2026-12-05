namespace WolfArena.Net.Protocol
{
    /// <summary>
    /// WolfArena.Net.Protocol (engine-free): the match protocols' messages, their encoding and the
    /// end-to-end encryption (scripts/cloud.gd, lan.gd, net_*.gd), with no engine and no socket in it,
    /// so the rules are tested with dotnet test in seconds. The transports are WolfArena.Net's.
    /// </summary>
    public static class ProtocolAssembly
    {
        public const string Name = "WolfArena.Net.Protocol";
    }
}
