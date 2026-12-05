using System.Runtime.CompilerServices;

// The server's tests set what an answer would (Coins, WinKnown) and call the answers' own steps (ClosedNow).
[assembly: InternalsVisibleTo("WolfArena.Server.Tests")]
