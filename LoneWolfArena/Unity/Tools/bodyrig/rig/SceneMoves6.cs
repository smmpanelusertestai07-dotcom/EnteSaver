using System; using System.Collections.Generic; using System.IO; using System.Linq; using UnityEngine; using WolfArena.Core; using WolfArena.Game; using WolfArena.Core.Rules.Character; using WolfArena.Core.Rules.Motion;
public static partial class Program {
  // the actions: what is seen of a hit, a gun change, a throw, a heal
  static partial void SceneMoves6(string kind,string nm,string gun,Sim s,string[] views){ double T0=2; var W=Environment.GetEnvironmentVariable("VIEWS")?.Split(',')??new[]{"behind","side","front"}; int N=int.Parse(Environment.GetEnvironmentVariable("N")??"12"); int E=int.Parse(Environment.GetEnvironmentVariable("EVERY")??"3");
    bool run=kind.EndsWith("R"); string k=run?kind.Substring(0,kind.Length-1):kind; if(run)s.Want=new Vector3(0,0,4.6f);
    void Go(int every,int n){Strip(nm,s,T0+1/60.0,every/60.0,n,W);}
    switch(k){
    case "hit": s.RunTo(T0);s.M.PlayHit();Go(E,N);break;
    case "hitA": s.Ads=true;s.RunTo(T0);s.M.PlayHit();Go(E,N);break;
    case "throw": s.RunTo(T0);s.M.PlayThrow();Go(E+2,N);break;
    case "heal": s.RunTo(T0);s.M.PlayHeal(true);Go(E+1,N);break;
    case "healend": s.M.PlayHeal(true);s.RunTo(T0+1);T0+=1;s.M.PlayHeal(false);Go(E,N);break;
    case "swap": s.RunTo(T0);s.M.PlaySwap("weapon_sidearm",0.45f);Go(E,N);break;
    case "swapback": s.M.PlaySwap("weapon_sidearm",0.45f);s.RunTo(T0);s.M.PlaySwap(gun,0.45f);Go(E,N);break;
    case "tofists": s.RunTo(T0);s.M.PlaySwap("",0.45f);Go(E,N);break;
    case "fromfists": s.M.PlaySwap("",0.45f);s.RunTo(T0);s.M.PlaySwap(gun,0.45f);Go(E,N);break;
    case "reload": s.RunTo(T0);s.M.PlayReload(2.4f);Go(13,N);break;
    case "die": s.RunTo(T0);s.M.PlayDeath();Go(5,N);break;
    default: SceneMoves7(kind,nm,gun,s,views); break; } }
  static partial void SceneMoves7(string kind,string nm,string gun,Sim s,string[] views);
}
