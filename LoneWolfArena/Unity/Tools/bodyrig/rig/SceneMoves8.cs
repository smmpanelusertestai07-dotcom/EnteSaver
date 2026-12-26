using System; using System.Collections.Generic; using System.IO; using System.Linq; using UnityEngine; using WolfArena.Core; using WolfArena.Game; using WolfArena.Core.Rules.Character; using WolfArena.Core.Rules.Motion;
public static partial class Program {
  static partial void SceneMoves8(string kind,string nm,string gun,Sim s,string[] views){ switch(kind){
    case "legh":{ foreach(var (n,from,to) in new[]{("down",Stance.Stand,Stance.Prone),("up",Stance.Prone,Stance.Stand),("crouch to prone",Stance.Crouch,Stance.Prone),("prone to crouch",Stance.Prone,Stance.Crouch)}){ var m=new Sim(gun); m.St=from; m.RunTo(2); m.St=to; Console.WriteLine($"{V} {n}: ms | pelvis y | knee L y,z  R y,z | ankle L y,z R y,z | ball L y R y | head y,z | chest y");
        for(int i=0;i<=36;i++){ var o=m.Root.transform.position; Vector3 P(int r)=>(m.M.RigNow(r)-o)*100; if(i%2==0||i<4)Console.WriteLine(FormattableString.Invariant($"  {i*1000/60,4} | {P(0).y,5:F0} | {P(13).y,5:F0} {P(13).z,5:F0}  {P(16).y,5:F0} {P(16).z,5:F0} | {P(14).y,5:F0} {P(14).z,5:F0}  {P(17).y,5:F0} {P(17).z,5:F0} | {P(18).y,5:F1} {P(19).y,5:F1} | {P(5).y,5:F0} {P(5).z,5:F0} | {P(3).y,5:F0}")); m.Step(); } } break; }
    default: SceneMoves9(kind,nm,gun,s,views); break; } }
  static partial void SceneMoves9(string kind,string nm,string gun,Sim s,string[] views);
}
