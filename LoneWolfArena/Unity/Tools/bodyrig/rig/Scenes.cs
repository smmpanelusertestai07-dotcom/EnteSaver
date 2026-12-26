using System; using System.Collections.Generic; using System.IO; using System.Linq; using UnityEngine; using WolfArena.Core; using WolfArena.Game; using WolfArena.Core.Rules.Character; using WolfArena.Core.Rules.Motion;
public static partial class Program {
  static string Out; static string V=Environment.GetEnvironmentVariable("V")??"after";
  static void Run(string[] a){
#if BEFORE
    V="before";
#endif
    Setup(Environment.GetEnvironmentVariable("BUNDLE")??"default");Out=a[0];Directory.CreateDirectory(Out);for(int i=1;i<a.Length;i++)Scene(a[i]);}
  static void Strip(string name,Sim s,double t0,double dt,int n,string[] views,int w=300,int h=390,float dist=3.4f,float hh=0.95f,float fov=36,Func<Sim,float> camYaw=null){for(int k=0;k<n;k++){s.RunTo(t0+k*dt);var snap=s.Snap();foreach(var v in views){var R=new Raster(w*2,h*2);View.Draw(R,snap,s.Pos,camYaw!=null?camYaw(s):s.AimYaw,v,dist,fov,hh);R.Save($"{Out}/{name}~{V}~{v}~{k:D2}.ppm");}}}
  static partial void SceneMove(string kind,string nm,string gun,Sim s,ref bool done);
  static void Scene(string sc){var p=sc.Split(':');string kind=p[0],gun=p.Length>1&&p[1]!=""?"weapon_"+p[1]:"weapon_ar";var views=new[]{"behind","side","front","ql"};string nm=kind+(p.Length>1?"_"+p[1]:"");
    var s=new Sim(gun=="weapon_fists"?null:gun);
    bool mine=false;SceneMove(kind,nm,gun,s,ref mine);if(mine)return;
    switch(kind){
      case "still":s.RunTo(3.0);Strip(nm,s,3.0,0.5,1,views);break;
      case "poses": // one picture each: ready, walk, run, sprint, crouch, crouch walk, aim, prone, air
        {(string n,Vector3 v,bool sp,Stance st,bool ads,bool air)[] ps={("ready",Vector3.zero,false,Stance.Stand,false,false),("walk",new Vector3(0,0,1.85f),false,Stance.Stand,false,false),("run",new Vector3(0,0,4.6f),false,Stance.Stand,false,false),("sprint",new Vector3(0,0,5.5f),true,Stance.Stand,false,false),("crouch",Vector3.zero,false,Stance.Crouch,false,false),("crwalk",new Vector3(0,0,1.6f),false,Stance.Crouch,false,false),("aim",Vector3.zero,false,Stance.Stand,true,false),("craim",Vector3.zero,false,Stance.Crouch,true,false),("prone",Vector3.zero,false,Stance.Prone,false,false),("air",new Vector3(0,0,4.6f),false,Stance.Stand,false,true)};
         foreach(var q in ps){var m=new Sim(gun=="weapon_fists"?null:gun);m.Want=q.v;m.Sprint=q.sp;m.St=q.st;m.Ads=q.ads;m.RunTo(3.0);if(q.air){m.Jump();m.RunTo(3.0+0.3);}Strip(nm+"-"+q.n,m,m.T,0.1,1,views);}}break;
      case "runcycle":s.Want=new Vector3(0,0,4.6f);s.RunTo(3);Strip(nm,s,3.0,0.05,12,views);break;
      case "sprintcycle":s.Want=new Vector3(0,0,5.5f);s.Sprint=true;s.RunTo(3);Strip(nm,s,3.0,0.055,12,views);break;
      case "walkcycle":s.Want=new Vector3(0,0,1.85f);s.RunTo(3);Strip(nm,s,3.0,0.09,12,views);break;
      case "raise":s.RunTo(3);s.M.OnFire();Strip(nm,s,3.0+1/60.0,1/60.0,12,views);break;
      case "lower":s.RunTo(3);s.M.OnFire();s.RunTo(4.0);Strip(nm,s,4.0,0.12,12,views);break;
      case "aimpitch":{int k=0;foreach(float pit in new[]{-60f,-40,-20,0,20,40,60}){var m=new Sim(gun);m.Ads=true;m.AimPitch=pit;m.RunTo(3);foreach(var v in new[]{"side","ql"}){var R=new Raster(500,780);View.Draw(R,m.Snap(),m.Pos,0,v);R.Save($"{Out}/{nm}~{V}~{v}~{k:D2}.ppm");}k++;}}break;
      default:SceneMore(kind,nm,gun,s,views);break; } }
  static partial void SceneMore(string kind,string nm,string gun,Sim s,string[] views);
}
