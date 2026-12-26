using System; using System.Collections.Generic; using System.IO; using System.Linq; using UnityEngine; using WolfArena.Core; using WolfArena.Core.Rules.Character;
#if !BEFORE
using FB=WolfArena.Core.Rules.Character.FallingBody;
#endif
public static partial class Program {
#if !BEFORE
  // one fall at a wall, joint by joint: WALL="side n joint"
  static void FallWall(){
    var t=File.ReadAllText("poses.txt").Trim().Split('\n');var poses=new Dictionary<string,float[]>();for(int i=0;i+1<t.Length;i+=2)poses[t[i].Substring(3).Trim()]=t[i+1].Split(new[]{' ',','},StringSplitOptions.RemoveEmptyEntries).Select(x=>float.Parse(x.TrimEnd('f'),System.Globalization.CultureInfo.InvariantCulture)).ToArray();
    var w=Environment.GetEnvironmentVariable("WALL").Split(' ');int side=int.Parse(w[0]);double ch=int.Parse(w[1])/8.0+0.03;int j=int.Parse(w[2]);var P=poses["stand"];
    double a=side*Math.PI/2.0;var into=new GVec3((float)Math.Sin(a),0f,(float)Math.Cos(a));var b=new FB();for(int i=0;i<18;i++)b.At[i]=new GVec3(P[i*3],P[i*3+1],P[i*3+2]);
    b.Clear(into,GVec3.ZERO);for(int k=-1;k<=1;k++)b.AddWall(into*0.5f+new GVec3(into.z,0f,-into.x)*(0.5f*k),into*-1f,9f);b.Start(into,GVec3.ZERO,ch);
    while(!b.Still){b.Step(1/120.0);Console.WriteLine($"{b.Time:0.000} "+string.Join(" | ",new[]{j,3,6,9,11}.Select(i=>$"{i}: {b.At[i].x:0.000} {b.At[i].y:0.000} {b.At[i].z:0.000}")));}
  }
#endif
  // the slide at a change of the way he runs, over the stride's phases
  static void LegPhases(string gun){
    void One(string n,Action<Sim> script,Vector3 want){var l=new List<float>();for(int k=0;k<16;k++){double t0=2+k*0.05;var m=new Sim(gun);m.Want=want;m.RunTo(t0);m.Script=script;var f=Feet(m,0.5);l.Add(f.slide*0.5f);}
      Console.WriteLine(FormattableString.Invariant($"  {n,-34} mean {l.Average():F3} worst {l.Max():F3} | {string.Join(" ",l.Select(x=>x.ToString("F2",System.Globalization.CultureInfo.InvariantCulture)))}"));}
    One("left to right at a run",z=>z.Want=new Vector3(4.6f,0,0),new Vector3(-4.6f,0,0));One("forward to back at a run",z=>z.Want=new Vector3(0,0,-4.6f),new Vector3(0,0,4.6f));
    One("start to a run",z=>z.Want=new Vector3(0,0,4.6f),Vector3.zero);One("stop from a run",z=>z.Want=Vector3.zero,new Vector3(0,0,4.6f));
  }
  // both feet picture by picture at a change (after only): PH="fb 11"
  static void LegTrace(string gun){
#if !BEFORE
    var a=(Environment.GetEnvironmentVariable("PH")??"fb 11").Split(' ');int k=int.Parse(a[1]);bool fb=a[0]=="fb";double t0=2+k*0.05;var m=new Sim(gun);m.Want=fb?new Vector3(0,0,4.6f):new Vector3(-4.6f,0,0);m.RunTo(t0);m.Script=z=>z.Want=fb?new Vector3(0,0,-4.6f):new Vector3(4.6f,0,0);
    var last=new Vector3[2];for(int i=0;i<31;i++){m.Step();var l="";for(int s=0;s<2;s++){var b=m.M.RigNow(18+s);var an=m.M.RigNow(s==0?14:17);float over=Math.Min(b.y-m.Pos.y-0.0f,an.y-m.Pos.y-0.0f);var d=b-last[s];d.y=0;last[s]=b;l+=FormattableString.Invariant($" | {(s==0?"L":"R")} at {(fb?b.z:b.x),6:F2} ball {b.y*100,5:F1} ank {an.y*100,5:F1} moved {(i>0?d.magnitude*100:0),5:F1} {(m.M.Feet.Steps(s)?"step":m.M.Feet.Stands(s)?"stands":"-"),-6} off {m.M.Feet.OffX(s)*100,5:F0} {m.M.Feet.OffZ(s)*100,5:F0} lift {m.M.Feet.Lift(s)*100,4:F1}");}
      Console.WriteLine(FormattableString.Invariant($"{i,2} v {(fb?m.Vel.z:m.Vel.x),5:F1} x {(fb?m.Pos.z:m.Pos.x),5:F2}")+l);}
#endif
  }
  // the drawn head against the server's standing head, picture by picture after a start (Unity's frame, cm)
  static void HeadStart(string gun){
    foreach(var (n,v,sp) in new[]{("sprint",new Vector3(0,0,5.5f),true),("run",new Vector3(0,0,4.6f),false)}){var m=new Sim(gun);m.RunTo(1.5);m.Want=v;m.Sprint=sp;var l="";for(int i=0;i<150;i++){m.Step();var inv=Quaternion.Inverse(m.Root.transform.rotation);var h=inv*(m.M.RigNow(5)+m.M.RigNowRot(5)*Vector3.up*0.025f-m.Pos)-new Vector3(.05518f,1.60650f,.12214f);if(i%6==5||i==69)l+=FormattableString.Invariant($"\n  {i+1,3}: {h.x*100,5:F1} {h.y*100,5:F1} {h.z*100,5:F1} = {h.magnitude*100,4:F1}");}Console.WriteLine($"{V} {gun} {n}{l}");}
  }
  // what FallTests measures: the first picture's step, the later ones', how deep in the floor, the gun's step, where all lies
  static void FallTest(){
#if !BEFORE
    var R=new[]{0,1,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19};
    foreach(var st in new[]{"stand","run","runr","runb","crouch","prone","air","wall","aim"})foreach(var fr in new[]{"f","b","l","n"})foreach(var ch in new[]{0.5}){
      Physics.Walls.Clear();var s=new Sim("weapon_ar");s.NoTurn=true;s.M.FallChance=ch;
      Vector3[] was=null;Fell(s,fr,st,ch,()=>{was=R.Select(i=>s.M.RigNow(i)).ToArray();});var g=s.M.Weapon.position;float g0=s.Root.transform.position.y;
      float first=0,later=0,low=9,gun=0,wall=0;string fs="",ls="",ws="";
      for(int f=0;f<110;f++){s.RunTo(s.T+1/60.0-1e-7);var at=R.Select(i=>s.M.RigNow(i)).ToArray();for(int i=0;i<R.Length;i++){float d=Vector3.Distance(at[i],was[i]);if(f==0){if(d>first){first=d;fs="j"+R[i];}}else if(d>later){later=d;ls="j"+R[i]+"@"+f;}low=Math.Min(low,at[i].y-g0);if(st=="wall"){float z=-0.6f-at[i].z;if(z>wall){wall=z;ws="j"+R[i]+"@"+f;}}}gun=Math.Max(gun,Vector3.Distance(s.M.Weapon.position,g));g=s.M.Weapon.position;was=at;}
      Console.WriteLine(FormattableString.Invariant($"{st,-7}{fr,-3} {s.M.Fall.Way,-8} first {first:F3} {fs,-4} later {later:F3} {ls,-7} low {low:F3} gun {gun:F3} head {s.M.RigNow(5).y-g0:F2} pelvis {s.M.RigNow(0).y-g0:F2} wall {wall:F3} {ws}"));}
    Physics.Walls.Clear();
#endif
  }
  // where the drawn joints are against the rules' (m), at the worst and as he lies: which part of the drawing goes into the floor
  static void FallOff(){
#if !BEFORE
    var J=new (string n,int at,int role)[]{("hipL",0,12),("hipR",1,15),("waist",2,1),("chest",3,3),("shL",4,6),("shR",5,9),("neck",6,4),("elL",8,7),("elR",9,10),("haL",10,8),("haR",11,11),("knL",12,13),("knR",13,16),("anL",14,14),("anR",15,17),("toL",16,18),("toR",17,19)};
    foreach(var (st,fr) in new[]{("stand","b"),("run","b"),("crouch","l"),("stand","n"),("runb","l"),("stand","f"),("runr","n")}){Physics.Walls.Clear();var s=new Sim("weapon_ar");s.NoTurn=true;Fell(s,fr,st,0.5);
      var worst=new float[J.Length];var low=new float[J.Length];var end=new Vector3[J.Length];for(int i=0;i<J.Length;i++)low[i]=9;float hl=9;var o=s.Root.transform.position;var q=s.Root.transform.rotation;
      for(int f=0;f<110;f++){s.RunTo(s.T+1/60.0-1e-7);for(int i=0;i<J.Length;i++){var a=s.M.Fall.At[J[i].at];var w=o+q*new Vector3(a.x,a.y,a.z);var d=s.M.RigNow(J[i].role);worst[i]=Math.Max(worst[i],Vector3.Distance(w,d));low[i]=Math.Min(low[i],d.y-o.y);end[i]=d-w;}hl=Math.Min(hl,s.M.RigNow(5).y-o.y);}
      Console.WriteLine($"{st} {fr}: joint: worst cm off | off at the end x y z | lowest drawn y (head {hl*100:0.0})");Console.WriteLine("  "+string.Join("  ",J.Select((j,i)=>FormattableString.Invariant($"{j.n} {worst[i]*100:0.0} | {end[i].x*100:0.0} {end[i].y*100:0.0} {end[i].z*100:0.0} | {low[i]*100:0.0}")+(i%4==3?"\n":""))));}
#endif
  }
}
