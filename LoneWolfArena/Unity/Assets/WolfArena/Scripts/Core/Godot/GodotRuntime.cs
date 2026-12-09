// CONTRACT (foundation lane): Assets/WolfArena/Scripts/Core/Godot/GodotRuntime.cs
// The Godot behaviour the port leans on, in plain C#. Every part of this contract is done: each lives in a file of
// its own beside this one, Godot-exact, with golden tests made by Godot 4.7.2 (Tests/Core, Goldens/Core).
//
// GDict, GV, GodotJson, GStr, GMath and Pcg32: GDict.cs, GV.cs, GodotJson.cs, GStr.cs with GStrFormat.cs,
// GMath.cs, Pcg32.cs, with the signatures this contract gave them (GStr adds Lpad, Rpad, HexToInt, UriEncode,
// CEscape, JsonEscape, Chr and UnicodeAt; GMath adds CMP_EPSILON, INF, NAN (GDScript's NAN: never double.NaN,
// whose sign bit differs), Absf, Absi, Maxf, Minf, Maxi, Mini, Snappedi, LinearToDb and DbToLinear; Pcg32 adds
// DEFAULT_SEED, DEFAULT_INC, the constructor Pcg32(seed), PickRandom and RandFromSeed; GV adds Sort and
// SortCustom); GodotNumbers.cs and Grisu2.cs hold the number spelling they share, GodotCaseTable.cs GStr's upper /
// lower case tables.
// GVec2, GVec3 and GColor: GVec2.cs, GVec3.cs and GColor.cs (Godot's Vector2, Vector3 and Color: float32
// components and float32 maths, GodotReal.cs), with the signatures this contract gave them and more of Godot's
// members (ZERO, ONE, UP and the other constants; the operators, == as Godot's, the indexer; LengthSquared,
// IsNormalized, LimitLength, DirectionTo, AngleTo, MoveToward, IsEqualApprox and more; GVec3's SignedAngleTo and
// Slide; GColor's HtmlIsValid, WHITE, BLACK, TRANSPARENT and IsEqualApprox). GRect2: GRect2.cs (Godot's Rect2,
// added with Core.Rules' RoundRules: position, size, HasArea and == as Godot's, so far; a new member comes with
// Godot-made golden rows, as has_area's are Goldens/Rules/round_rules.json's zone_start_for). Engine-free code
// keeps Godot's coordinates (right-handed, -Z forward; 2D y down); only WolfArena.Game.GodotSpace converts.
// FLOAT32 (GodotReal.cs): every float step is cast back to float, as Unity's Mono (the Editor) keeps float
// intermediates in double where Godot, .NET and IL2CPP round each one; code that ports Godot's float32 maths, or
// feeds these, casts its own steps.
// SORTING: GodotSort.cs is Godot's own sort (an introsort, NOT stable past 16 elements); a ported sort() is
// GV.Sort(list) and a ported sort_custom(less) is GV.SortCustom(list, less). Never List.Sort, Array.Sort or
// LINQ's OrderBy for them: those leave equal elements in another order than Godot (cloud.gd's matchmaking
// sorts send that order; Goldens/Core/sort.json).
// LICENCES: GodotNotices.cs lists the third-party parts of this runtime with their copyright lines (and
// Licences.txt names each); a ported file that brings in a new one adds it to both (LicencesTests).
// TEST FAKES for every lane's tests (Tests/Core, the assembly WolfArena.Core.Tests): RecordingLog (an ILog),
// FakeClock (an IClock) and MemoryFileStore (an IFileStore keeping its contract, Godot's user:// rules:
// Goldens/Core/files.json); FileStoreContract is that contract as tests any IFileStore can run.
