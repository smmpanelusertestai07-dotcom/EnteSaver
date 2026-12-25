// Foundation lane: Assets/WolfArena/Scripts/Core.Rules/AssemblyInfo.cs, assembly WolfArena.Core.Rules (engine-free).
// The tests reach what the Godot tests reach of the rules scripts' private state (run_tests.gd _test_guard writes a
// SecureNum's _enc as a memory editor would).
using System.Runtime.CompilerServices;

// The recorded runs are played at the speeds they were recorded with (FighterMotion.Speeds).
[assembly: InternalsVisibleTo("WolfArena.Core.Rules.Tests")]
[assembly: InternalsVisibleTo("WolfArena.Net.Protocol.Tests")]
[assembly: InternalsVisibleTo("WolfArena.Game.Tests")]
[assembly: InternalsVisibleTo("WolfArena.App.Tests")]
