using System; using UnityEngine;
namespace WolfArena.Game { public static class FighterBase { public static Func<double> Clock=()=>0.0; } }
public static partial class Program { static bool ready; static readonly object gate=new object(); static void Run(string[] a){} public static void Ready(){lock(gate){if(ready)return;ready=true;Setup("default");}} }
