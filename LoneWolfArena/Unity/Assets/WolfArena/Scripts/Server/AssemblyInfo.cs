using System.Runtime.CompilerServices;

// The server's tests set what an answer would (Coins, WinKnown) and call the answers' own steps (ClosedNow).
[assembly: InternalsVisibleTo("WolfArena.Server.Tests")]
// Net/Http's tests read what the app's messages set (Focused, from ServerHost's ServerAppEvents).
[assembly: InternalsVisibleTo("WolfArena.Net.Tests")]
