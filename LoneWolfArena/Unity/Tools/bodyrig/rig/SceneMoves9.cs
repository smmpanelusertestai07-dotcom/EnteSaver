using System; using System.Collections.Generic; using System.IO; using System.Linq; using UnityEngine; using WolfArena.Core; using WolfArena.Game; using WolfArena.Core.Rules.Character; using WolfArena.Core.Rules.Motion;
public static partial class Program {
  static partial void SceneMoves9(string kind,string nm,string gun,Sim s,string[] views){ switch(kind){
    case "handpath":{ void One(string n,Action<Sim> go,Action<Sim> before){ var m=new Sim(gun); before?.Invoke(m); m.RunTo(2); go(m); Console.WriteLine($"{n}: ms | hand L x y z | hand R x y z | elbow L | elbow R");
        for(int i=0;i<=26;i++){ var o=m.Root.transform.position; string P(int r){var p=(m.M.RigNow(r)-o)*100; return FormattableString.Invariant($"{p.x,5:F0} {p.y,5:F0} {p.z,5:F0}");} Console.WriteLine($"  {i*1000/60,4} | {P(8)} | {P(11)} | {P(7)} | {P(10)} "); m.Step(); } }
      One("from the fists",m=>m.M.PlaySwap(gun,0.35f),m=>m.M.PlaySwap("",0.2f)); One("heal ends",m=>m.M.PlayHeal(false),m=>m.M.PlayHeal(true)); break; }
    default: SceneMoves10(kind,nm,gun,s,views); break; } }
  static partial void SceneMoves10(string kind,string nm,string gun,Sim s,string[] views);
}
