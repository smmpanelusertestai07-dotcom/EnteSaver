using System; using System.Collections.Generic; using System.IO; using System.Linq; using UnityEngine; using WolfArena.Core; using WolfArena.Game; using WolfArena.Core.Rules.Character; using WolfArena.Core.Rules.Motion;
public static partial class Program {
  // the largest step from one picture (1/60 s) to the next, of the hands, elbows, head, pelvis and the gun, off the body's root; how long the pose takes; the lowest joint
  sealed class Jumps { public float hand,elbow,head,hips,gun,gunTurn,knee,low=9; public double last; public string at=""; }
  static Jumps Track(Sim m,double secs,Action<Sim> each=null){ var j=new Jumps(); var M=m.M; var was=new Vector3[24]; Vector3 g0=default; Quaternion q0=Quaternion.identity; Transform w0=null; bool have=false; double t0=m.T; int n=(int)(secs*60);
    for(int i=0;i<=n;i++){ var inv=Quaternion.Inverse(m.Root.transform.rotation); var o=m.Root.transform.position; var now=new Vector3[24]; for(int r=0;r<24;r++)now[r]=inv*(M.RigNow(r)-o);
      var w=M.Weapon; bool shown=w!=null&&w.gameObject.activeSelf; Vector3 g=shown?inv*(w.position-o):default; Quaternion q=shown?inv*w.rotation:Quaternion.identity;
      if(have){ float D(int r)=>(now[r]-was[r]).magnitude*100; float h=Math.Max(D(8),D(11)); if(h>j.hand){j.hand=h;j.at=(D(8)>D(11)?"L":"R")+((m.T-t0)*1000).ToString("0");} j.elbow=Math.Max(j.elbow,Math.Max(D(7),D(10))); j.head=Math.Max(j.head,D(5)); j.hips=Math.Max(j.hips,D(0)); j.knee=Math.Max(j.knee,Math.Max(D(13),D(16)));
        if(shown&&w0!=null&&w==w0){j.gun=Math.Max(j.gun,(g-g0).magnitude*100);j.gunTurn=Math.Max(j.gunTurn,Quaternion.Angle(q,q0));}
        float all=Math.Max(Math.Max(h,D(5)),D(0)); if(all>0.35f)j.last=m.T-t0; }
      foreach(int r in new[]{8,11,13,14,16,17,18,19})j.low=Math.Min(j.low,now[r].y*100);
      was=now;g0=g;q0=q;w0=shown&&i>0?w:null;have=true; if(i<n){m.Step();each?.Invoke(m);} }
    return j; }
  static partial void SceneMoves7(string kind,string nm,string gun,Sim s,string[] views){ switch(kind){
    case "jumps":{ Console.WriteLine($"{V} {gun}: change | at most in one picture, cm: hand (which, at ms), elbow, head, hips, knee, gun (turn, degrees) | moves for ms | lowest joint cm");
      void One(string n,Action<Sim> go,Action<Sim> before=null,double secs=1.4,double t0=2){ var m=new Sim(gun); before?.Invoke(m); m.RunTo(t0); go(m); var j=Track(m,secs); Console.WriteLine(FormattableString.Invariant($"  {n,-26} hand {j.hand,5:F1} ({j.at,-6}) elbow {j.elbow,5:F1} head {j.head,5:F1} hips {j.hips,5:F1} knee {j.knee,5:F1} gun {j.gun,5:F1} ({j.gunTurn,5:F1}) | {j.last*1000,5:F0} ms | low {j.low,5:F1}")); }
      One("raise (a shot)",m=>m.M.RaiseGun(),null,0.4); One("lower",m=>{},m=>{m.Script=z=>{if(z.T<1.0)z.M.RaiseGun();};},2.5,1.0);
      One("hit",m=>m.M.PlayHit()); One("hit while aiming",m=>m.M.PlayHit(),m=>m.Ads=true);
      One("throw",m=>m.M.PlayThrow()); One("throw while aiming",m=>m.M.PlayThrow(),m=>m.Ads=true); One("heal begins",m=>m.M.PlayHeal(true)); One("heal ends",m=>m.M.PlayHeal(false),m=>m.M.PlayHeal(true));
      One("heal, stopped after 0.1 s",m=>{m.M.PlayHeal(true);double at=m.T+0.1;bool done=false;m.Script=z=>{if(!done&&z.T>=at){done=true;z.M.PlayHeal(false);}};});
      One("heal ends in a shot",m=>{m.M.PlayHeal(false);m.M.RaiseGun();},m=>m.M.PlayHeal(true));
      One("to the sidearm",m=>m.M.PlaySwap("weapon_sidearm",0.15f)); One("to the gun again",m=>m.M.PlaySwap(gun,0.35f),m=>m.M.PlaySwap("weapon_sidearm",0.15f)); One("to the fists",m=>m.M.PlaySwap("",0.2f)); One("from the fists",m=>m.M.PlaySwap(gun,0.35f),m=>m.M.PlaySwap("",0.2f));
      One("reload",m=>m.M.PlayReload(2.4f),null,3.0);
      One("crouch",m=>m.St=Stance.Crouch); One("up from the crouch",m=>m.St=Stance.Stand,m=>m.St=Stance.Crouch); One("lie down",m=>m.St=Stance.Prone); One("get up",m=>m.St=Stance.Stand,m=>m.St=Stance.Prone); One("lying to crouched",m=>m.St=Stance.Crouch,m=>m.St=Stance.Prone); One("crouched to lying",m=>m.St=Stance.Prone,m=>m.St=Stance.Crouch);
      One("lie down at a run",m=>{m.St=Stance.Prone;m.Want=new Vector3(0,0,0.7f);},m=>m.Want=new Vector3(0,0,4.6f)); One("get up running",m=>{m.St=Stance.Stand;m.Want=new Vector3(0,0,4.6f);},m=>m.St=Stance.Prone);
      One("jump standing",m=>m.Jump()); One("jump at a run",m=>m.Jump(),m=>m.Want=new Vector3(0,0,4.6f));
      break; }
    default: SceneMoves8(kind,nm,gun,s,views); break; } }
  static partial void SceneMoves8(string kind,string nm,string gun,Sim s,string[] views);
}
