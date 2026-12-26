using System; using System.Collections.Generic; using System.IO; using System.Linq; using UnityEngine; using WolfArena.Core; using WolfArena.Game; using WolfArena.Core.Rules.Character; using WolfArena.Core.Rules.Motion;
public static partial class Program {
  // the lane's strips: small pictures from the side, the height over the floor and the head's middle on each line of text
  static float Top(Sim s,out float low){float hi=-9;low=9;foreach(var (v,t,c) in s.Snap().Take(Wear.Count))foreach(var p in v){hi=Mathf.Max(hi,p.y);low=Mathf.Min(low,p.y);}return hi;}
  static void Mv(string name,Sim s,double t0,double dt,int n,string view="side",int w=150,int h=200,float dist=3.4f,float hh=0.85f){
    var tops=new List<string>();
    for(int k=0;k<n;k++){s.RunTo(t0+k*dt);var R=new Raster(w*2,h*2);View.Draw(R,s.Snap(),new Vector3(s.Pos.x,0,s.Pos.z),0f,view,dist,36,hh);R.Save($"{Out}/{name}~{V}~{view}~{k:D2}.ppm");tops.Add((Top(s,out _)*100).ToString("0"));}
    Console.WriteLine($"{V} {name}: top cm "+string.Join(" ",tops)); }
  static partial void SceneMove(string kind,string nm,string gun,Sim s,ref bool done){ double T0=2; done=true;
    switch(kind){
      case "mvcrouch":s.RunTo(T0);s.St=Stance.Crouch;Mv(nm,s,T0+2/60.0,2/60.0,10);break;
      case "mvup":s.St=Stance.Crouch;s.RunTo(T0);s.St=Stance.Stand;Mv(nm,s,T0+2/60.0,2/60.0,10);break;
      case "mvcrfire":s.St=Stance.Crouch;s.Ads=true;s.RunTo(T0);Mv(nm,s,T0,2/60.0,2);Mv(nm+"q",s,T0+.1,2/60.0,2,"ql");Mv(nm+"f",s,T0+.2,2/60.0,2,"front");break;
      case "mvcrwalk":s.St=Stance.Crouch;s.RunTo(T0);s.Want=new Vector3(0,0,1.6f);Mv(nm,s,T0+4/60.0,6/60.0,10);break;
      case "mvrun":s.Want=new Vector3(0,0,4.6f);s.RunTo(T0);Mv(nm,s,T0,4/60.0,10);break;
      case "mvsprint":s.Want=new Vector3(0,0,5.5f);s.Sprint=true;s.RunTo(T0);Mv(nm,s,T0,4/60.0,10);break;
      case "mvstart":s.RunTo(T0);s.Want=new Vector3(0,0,4.6f);Mv(nm,s,T0+2/60.0,4/60.0,10);break;
      case "mvdive":s.RunTo(T0);s.Want=new Vector3(0,0,4.05f);Mv(nm,s,T0+2/60.0,2/60.0,14);break;
      case "mvdash":s.RunTo(T0);s.Want=new Vector3(0,0,5.65f);s.Sprint=true;Mv(nm,s,T0+2/60.0,2/60.0,14);break;
      case "mvpace":s.Want=new Vector3(0,0,4.05f);s.RunTo(T0);Mv(nm,s,T0,3/60.0,14);break;
      case "mvrace":s.Want=new Vector3(0,0,5.65f);s.Sprint=true;s.RunTo(T0);Mv(nm,s,T0,3/60.0,14);break;
      case "mvpacef":s.Want=new Vector3(0,0,4.05f);s.RunTo(T0);Mv(nm,s,T0,3/60.0,14,"front");break;
      case "mvracef":s.Want=new Vector3(0,0,5.65f);s.Sprint=true;s.RunTo(T0);Mv(nm,s,T0,3/60.0,14,"front");break;
      case "mvstop":s.Want=new Vector3(0,0,4.6f);s.RunTo(T0);s.Want=Vector3.zero;Mv(nm,s,T0+2/60.0,4/60.0,10);break;
      case "mvjump":s.RunTo(T0);s.Jump();Mv(nm,s,T0+4/60.0,5/60.0,12,h:260,hh:1.2f);break;
      case "mvlie":s.RunTo(T0);s.St=Stance.Prone;Mv(nm,s,T0+3/60.0,3/60.0,12);break;
      case "mvget":s.St=Stance.Prone;s.RunTo(T0+1);s.St=Stance.Stand;Mv(nm,s,T0+1+4/60.0,4/60.0,13);break;
      case "mvlower":s.RunTo(T0);s.M.OnFire();Mv(nm,s,T0+6/60.0,3/60.0,12);break;
      case "mvswap":s.RunTo(T0);s.M.PlaySwap("weapon_sidearm",System.Environment.GetEnvironmentVariable("V")=="before"?0.5f:0.3f);Mv(nm,s,T0+2/60.0,3/60.0,10);break;
      case "mvswak":s.RunTo(T0);s.M.PlaySwap("weapon_ak",System.Environment.GetEnvironmentVariable("V")=="before"?0.75f:0.45f);Mv(nm,s,T0+3/60.0,5/60.0,10);break;
      case "mvtall":{foreach(var g in new[]{"weapon_ar","weapon_smg"})foreach(var (n2,set) in new (string,Action<Sim>)[]{("stands",m=>{}),("aims",m=>m.Ads=true),("crouches",m=>m.St=Stance.Crouch),("crouches aiming",m=>{m.St=Stance.Crouch;m.Ads=true;}),("crouch walk",m=>{m.St=Stance.Crouch;m.Want=new Vector3(0,0,1.6f);}),("runs",m=>m.Want=new Vector3(0,0,4.6f)),("sprints",m=>{m.Want=new Vector3(0,0,5.5f);m.Sprint=true;})}){var m=new Sim(g);set(m);m.RunTo(3);float a=0,b=0;Vector3 hd=Vector3.zero,hp=Vector3.zero;int k=30;for(int i=0;i<k;i++){m.Step();a+=Top(m,out float lo);b+=lo;var q=m.M.BonePosition("head")-m.Pos;hd+=q;hp+=m.M.BonePosition("pelvis")-m.Pos;}Vector3 d=(hd-hp)/k;Console.WriteLine($"{V} {g} {n2}: top {a/k*100:0} cm, lowest {b/k*100:0.0}, head bone {hd.y/k*100:0.0} up {hd.z/k*100:0.0} ahead {hd.x/k*100:0.0} right, hips {hp.y/k*100:0.0} up {hp.z/k*100:0.0} ahead, hip to head leans {Math.Atan2(d.z,d.y)*57.3:0.0} degrees");}break;}
      case "mvlieL":s.RunTo(T0);s.St=Stance.Prone;Mv(nm,s,T0+3/60.0,3/60.0,10,"ql",220,220,3.0f,0.6f);break;
      case "mvgetL":s.St=Stance.Prone;s.RunTo(T0+1);s.St=Stance.Stand;Mv(nm,s,T0+1+3/60.0,3/60.0,11,"ql",220,220,3.0f,0.6f);break;
      case "mvaway":case "mvaside":{ bool side=kind=="mvaside"; float goal=side?90f:180f; s.M.OnFire(); s.RunTo(T0); s.Want=side?new Vector3(4.6f,0,0):new Vector3(0,0,-4.6f);
        if(V=="after"){ s.Script=q=>{ if(q.Vel.magnitude>0.3f){ float d=Mathf.DeltaAngle(q.BodyYaw,goal); float r=Mathf.Clamp(d*14f,-802f,802f)/60f; q.BodyYaw+=r; q.AimYaw=q.BodyYaw; } }; }
        Mv(nm,s,T0+2/60.0,4/60.0,10,side?"front":"side"); break; }
      default:done=false;break; } }
}
