// Foundation lane: Assets/WolfArena/Scripts/Core.Rules/AssemblyInfo.cs, assembly WolfArena.Core.Rules (engine-free).
// The tests reach what the Godot tests reach of the rules scripts' private state (run_tests.gd _test_guard writes a
// SecureNum's _enc as a memory editor would).
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("WolfArena.Core.Rules.Tests")]
