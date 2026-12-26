using System; using System.Collections.Generic; using System.IO; using System.Linq; using UnityEngine; using WolfArena.Core; using WolfArena.Game; using WolfArena.Core.Rules.Character; using WolfArena.Core.Rules.Motion;
public static partial class Program {
  static partial void SceneMoves5(string kind,string nm,string gun,Sim s,string[] views){ 
    switch(kind){
    case "trunk":{
      void P(string w){ Vector3 a=s.M.RigNow(9),b=s.M.RigNow(6),p=s.M.RigNow(0); var u=((a+b)*0.5f-p); Console.WriteLine($"{w,-10} trunk ({u.x/u.magnitude:0.000},{u.y/u.magnitude:0.000},{u.z/u.magnitude:0.000}) len {u.magnitude:0.000}"); }
      s.RunTo(2);P("stand");s.St=Stance.Crouch;s.RunTo(4);P("crouch");s.St=Stance.Stand;s.Want=new Vector3(0,0,4.6f);s.RunTo(6);P("run");s.Want=new Vector3(0,0,5.5f);s.Sprint=true;s.RunTo(8);P("sprint");
      break; }
#if !BEFORE
    case "feet":{ // how far the held foot is off the clip's in steady gaits, and how high the clip has it when it is held
      foreach(var (w,v,sp,ad,st) in new (string,Vector3,bool,bool,Stance)[]{("walk",new Vector3(0,0,1.85f),false,false,Stance.Stand),("run",new Vector3(0,0,4.6f),false,false,Stance.Stand),("sprint",new Vector3(0,0,5.5f),true,false,Stance.Stand),("right",new Vector3(4.6f,0,0),false,false,Stance.Stand),("left",new Vector3(-4.6f,0,0),false,false,Stance.Stand),("back",new Vector3(0,0,-4.6f),false,false,Stance.Stand),("fwd right",new Vector3(3.25f,0,3.25f),false,false,Stance.Stand),("back left",new Vector3(-3.25f,0,-3.25f),false,false,Stance.Stand),("crouch",new Vector3(0,0,1.6f),false,false,Stance.Crouch),("crouch r",new Vector3(1.6f,0,0),false,false,Stance.Crouch)}){
        var z=new Sim(gun); z.Sprint=sp;z.Ads=ad;z.St=st;z.Want=v;z.RunTo(3);
        double mostOff=0; int stands=0,n=0; double sumOff=0; double lowest=9;
        double[] was={0,0}; var line=new System.Text.StringBuilder();
        for(int i=0;i<90;i++){ z.Step(); for(int k=0;k<2;k++){ double o=Math.Sqrt(z.M.Feet.OffX(k)*z.M.Feet.OffX(k)+z.M.Feet.OffZ(k)*z.M.Feet.OffZ(k)); n++; if(z.M.Feet.Stands(k)){stands++;sumOff+=o;} mostOff=Math.Max(mostOff,o); if(k==0&&i<40)line.Append((z.M.Feet.Stands(k)?"":"-")+(o*100).ToString("0")+" "); } }
        Console.WriteLine($"{w,-10} held off the clip: most {mostOff*100,5:0.0} cm, mean {(stands>0?sumOff/stands*100:0),5:0.0} cm, stands {100.0*stands/n,4:0}% | {line}"); }
      break; }
#endif
    case "wt":{ // the numbers WeightTests asks for
      Vector3 L(Sim z,Vector3 w)=>Quaternion.Inverse(z.Root.transform.rotation)*(w-z.Pos);
      Vector2 Tr(Sim z){var d=L(z,z.M.RigNow(4))-L(z,z.M.RigNow(0));return new Vector2(Mathf.Atan2(d.x,d.y)*57.3f,Mathf.Atan2(d.z,d.y)*57.3f);}
      Vector2 Mean(Sim z,int n){Vector2 a=Vector2.zero;for(int i=0;i<n;i++){z.Step();a+=Tr(z);}return new Vector2(a.x/n,a.y/n);}
      var q=new Sim(gun);q.RunTo(2);var still=Mean(q,36);q.Want=new Vector3(0,0,4.6f);float most=0;for(int i=0;i<24;i++){q.Step();most=Math.Max(most,Tr(q).y);}q.RunTo(q.T+1.5);var run=Mean(q,72);
      q.Want=Vector3.zero;float least=90;for(int i=0;i<24;i++){q.Step();least=Math.Min(least,Tr(q).y);}
      Console.WriteLine($"still {still.y:0.0} run {run.y:0.0} start most {most:0.0} stop least {least:0.0} side still {still.x:0.0} run {run.x:0.0}");
      q.Sprint=true;q.Want=new Vector3(0,0,5.5f);q.RunTo(q.T+2);Console.WriteLine($"sprint {Mean(q,72).y:0.0}");
      q.Sprint=false;q.Script=z=>{z.BodyYaw+=2;z.AimYaw=z.BodyYaw;z.Want=Quaternion.Euler(0,z.BodyYaw,0)*new Vector3(0,0,4.6f);};q.RunTo(q.T+1.5);Console.WriteLine($"curve side {Mean(q,72).x:0.0}");
      foreach(var ads in new[]{false,true}){ var h=new Sim(gun);h.Ads=ads;h.RunTo(2);var hq=Quaternion.Inverse(h.Root.transform.rotation)*h.M.RigNowRot(5);
      foreach(var v in new[]{new Vector3(0,0,4.6f),new Vector3(4.6f,0,0),new Vector3(-4.6f,0,0),new Vector3(0,0,-4.6f),new Vector3(0,0,5.5f)}){ h.Sprint=v.z>5;h.Want=v;h.RunTo(h.T+0.5);float mx=0,sm=0;Vector3 e=Vector3.zero;for(int i=0;i<72;i++){h.Step();var o=Quaternion.Inverse(h.Root.transform.rotation)*h.M.RigNowRot(5);float a=Quaternion.Angle(o,hq);mx=Math.Max(mx,a);sm+=a/72;var dq=o*Quaternion.Inverse(hq);var f=dq*Vector3.forward;var u=dq*Vector3.up;e+=new Vector3(Mathf.Atan2(f.x,f.z)*57.3f,Mathf.Asin(-f.y)*57.3f,Mathf.Atan2(u.x,u.y)*57.3f)/72f;}
        Console.WriteLine($"head off its standing way, {(ads?"aiming ":"gun low")} {v.x:0.0},{v.z:0.0}: mean {sm:0.0} most {mx:0.0} | yaw right {e.x:0.0} pitch down {e.y:0.0} roll right {e.z:0.0}"); } }
      var r=new System.Random(5); var j=new Sim(gun); int[] bn={0,3,5,13,16,14,17}; var was=new Vector3[7]; var mj=new float[7]; j.RunTo(1);for(int i=0;i<7;i++)was[i]=L(j,j.M.RigNow(bn[i]));
      for(int k=0;k<60;k++){ float a=(float)(r.NextDouble()*2*Math.PI);j.Want=r.Next(4)==0?Vector3.zero:new Vector3(Mathf.Sin(a),0,Mathf.Cos(a))*4.6f;float tn=(float)(r.NextDouble()-0.5)*500f;j.Ads=r.Next(2)==0;j.Script=z=>{z.BodyYaw+=tn/60f;z.AimYaw=z.BodyYaw;};
        for(int f=0;f<24;f++){j.Step();for(int i=0;i<7;i++){var at=L(j,j.M.RigNow(bn[i]));mj[i]=Math.Max(mj[i],Vector3.Distance(at,was[i]));was[i]=at;}} }
      Console.WriteLine("most in one picture: pelvis, spine3, head, calves, feet (cm): "+string.Join(" ",mj.Select(x=>(x*100).ToString("0.0"))));
      break; }
    default: SceneMoves6(kind,nm,gun,s,views); break; } }
  static partial void SceneMoves6(string kind,string nm,string gun,Sim s,string[] views);
}
