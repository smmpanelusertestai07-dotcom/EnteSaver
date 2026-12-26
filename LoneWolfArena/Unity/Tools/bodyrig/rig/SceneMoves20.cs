using System; using System.Collections.Generic; using System.IO; using System.Linq; using UnityEngine; using WolfArena.Core; using WolfArena.Game; using WolfArena.Core.Rules.Character; using WolfArena.Core.Rules.Motion;
public static partial class Program {
  public static float ReloadTime(string g)=>g switch{"weapon_ar"=>2.5f,"weapon_smg"=>2.5f,"weapon_lever"=>2.6f,"weapon_sg"=>3.1f,"weapon_pistol"=>2.3f,"weapon_sniper"=>3.2f,"weapon_ak"=>2.7f,"weapon_groza"=>2.5f,"weapon_bizon"=>2.7f,"weapon_m1917"=>3.05f,"weapon_sks"=>2.95f,"weapon_kar98k"=>3.35f,_=>1.8f};
  // a reload (or the bolt after a shot) in close pictures at given shares of its time
  static void Rel(string nm,string gun,bool bolt){
    var sh=(Environment.GetEnvironmentVariable("SHARES")??(bolt?".05,.2,.35,.43,.5,.55,.6,.65,.7,.75,.8,.9":"0,.07,.14,.2,.26,.33,.45,.57,.65,.7,.76,.82,.86,.91,.97")).Split(',').Select(x=>float.Parse(x,System.Globalization.CultureInfo.InvariantCulture)).ToArray();
    string st=Environment.GetEnvironmentVariable("ST")??"stand"; var W=(Environment.GetEnvironmentVariable("CV")??"q,ql").Split(','); float dist=float.Parse(Environment.GetEnvironmentVariable("DIST")??"1.75",System.Globalization.CultureInfo.InvariantCulture);
    var m=new Sim(gun); if(st=="crouch")m.St=Stance.Crouch; if(st=="prone")m.St=Stance.Prone; if(st=="run")m.Want=new Vector3(0,0,4.6f); if(st=="ads"||bolt)m.Ads=true;
    double T0=2; m.RunTo(T0); float secs=bolt?1.16f:ReloadTime(gun); if(bolt)m.M.OnFire();else m.M.PlayReload(secs);
    float h=st=="crouch"?0.85f:st=="prone"?0.30f:1.18f; int k=0; foreach(var x in sh){m.RunTo(T0+x*secs+1/60.0);var snap=m.Snap();foreach(var v in W){var R=new Raster(520,600);View.Draw(R,snap,m.Pos,m.AimYaw,v,dist,34,h);R.Save($"{Out}/{nm}~{V}~{v}~{k:00}.ppm");}k++;}
  }
  // a jump in pictures at given times (s) after the tap
  static void JumpTimes(string nm,string gun){
    var at=(Environment.GetEnvironmentVariable("AT")??"-0.017,0.017,0.05,0.083,0.133,0.2,0.35,0.55,0.65,0.7,0.733,0.767,0.8,0.85,0.95").Split(',').Select(x=>double.Parse(x,System.Globalization.CultureInfo.InvariantCulture)).ToArray();
    string st=Environment.GetEnvironmentVariable("ST")??"stand"; var W=(Environment.GetEnvironmentVariable("CV")??"side").Split(','); var m=new Sim(gun); if(st=="run")m.Want=new Vector3(0,0,4.6f); if(st=="ads"){m.Ads=true;}
    m.RunTo(2.0-1/60.0); double T0=2.0; int k=0; bool done=false;
    foreach(var x in at){ while(m.T<T0+x-1e-6){ if(!done&&m.T>=T0-1e-6){m.Jump();done=true;} m.Step(); } if(!done&&x>0){m.Jump();done=true;m.Step();}
      var snap=m.Snap();foreach(var v in W){var R=new Raster(420,600);View.Draw(R,snap,new Vector3(m.Pos.x,0,m.Pos.z),m.AimYaw,v,4.6f,34,1.35f);R.Save($"{Out}/{nm}{st}~{V}~{v}~{k}.ppm");} k++; } }
  // the jump in numbers: from the tap to half a second after the touch-down
  static void JumpNum(string gun){
    string st=Environment.GetEnvironmentVariable("ST")??"stand"; float every=float.Parse(Environment.GetEnvironmentVariable("EVERY")??"2",System.Globalization.CultureInfo.InvariantCulture);
    var m=new Sim(gun); if(st=="run")m.Want=new Vector3(0,0,4.6f); m.RunTo(2.0); Vector3[] was=null; string[] bones={"pelvis","head","hand_l","hand_r","calf_l","calf_r","foot_l","foot_r"};
    m.Jump(); double T0=m.T;
    for(int k=0;k<75;k++){m.Step();var r=m.Root.transform;Vector3 L(string b)=>Quaternion.Inverse(r.rotation)*(m.M.Bone(b).position-r.position);
      var p=bones.Select(L).ToArray(); double K(string h,string kn,string f){var a=L(h)-L(kn);var b=L(f)-L(kn);return 180-Vector3.Angle(a,b);}
      float worst=0;string who="";if(was!=null)for(int i=0;i<p.Length;i++){float d=(p[i]-was[i]).magnitude;if(d>worst){worst=d;who=bones[i];}} was=p;
      float low=Math.Min(m.M.Bone("ball_l").position.y,m.M.Bone("ball_r").position.y);
      if(k%(int)every==0||worst>0.10f)Console.WriteLine(FormattableString.Invariant($"{m.T-T0,6:0.000} root {r.position.y,5:0.00} | hips {p[0].y,5:0.00} head {p[1].y,5:0.00} | knees {K("thigh_l","calf_l","foot_l"),4:0} {K("thigh_r","calf_r","foot_r"),4:0} | toes over the floor {low,5:0.00} | most in a picture {100*worst,4:0.0} {who}"));}
  }
#if !BEFORE
  // the top of the held gun as Unity's Renderer.bounds has it (the turned box round the mesh), each picture
  static void HeroTop(string gun){
    var m=new Sim(gun); for(int k=0;k<60;k++){m.Step();m.Step(); float top=-9,real=-9; foreach(var mf in m.M.Weapon.gameObject.GetComponentsInChildren<MeshFilter>(false)){var v=mf.sharedMesh.v;Vector3 lo=v[0],hi=v[0];foreach(var p in v){lo=new Vector3(Math.Min(lo.x,p.x),Math.Min(lo.y,p.y),Math.Min(lo.z,p.z));hi=new Vector3(Math.Max(hi.x,p.x),Math.Max(hi.y,p.y),Math.Max(hi.z,p.z));real=Math.Max(real,(mf.transform.position+mf.transform.rotation*p).y);} for(int c=0;c<8;c++){var q=new Vector3((c&1)==0?lo.x:hi.x,(c&2)==0?lo.y:hi.y,(c&4)==0?lo.z:hi.z);top=Math.Max(top,(mf.transform.position+mf.transform.rotation*q).y);}}
      if(k%4==0||k<14)Console.WriteLine(FormattableString.Invariant($"{k,3} box top {top:0.0000} real {real:0.0000} stow {m.M.Locomotion.Work.Stow:0.00}")); } }
  static void RelPath(string gun){
    string st=Environment.GetEnvironmentVariable("ST")??"stand"; var m=new Sim(gun); if(st=="crouch")m.St=Stance.Crouch; if(st=="prone")m.St=Stance.Prone;
    float a=float.Parse(Environment.GetEnvironmentVariable("FROM")??"0",System.Globalization.CultureInfo.InvariantCulture),b=float.Parse(Environment.GetEnvironmentVariable("TO")??"1",System.Globalization.CultureInfo.InvariantCulture);
    double T0=2.5;m.RunTo(T0);float secs=ReloadTime(gun);m.M.PlayReload(secs);Vector3 we=default,wh=default,wg=default;
    Console.WriteLine($"{gun} {st} {secs} s");
    for(int k=0;k<secs*60+12;k++){m.Step();var r=m.Root.transform;Vector3 L(Vector3 p)=>Quaternion.Inverse(r.rotation)*(p-r.position);var s=L(m.M.Bone("upperarm_l").position);var e=L(m.M.Bone("lowerarm_l").position);var h=L(m.M.Bone("hand_l").position);var g=L(m.M.Weapon.position);
      double t=(k+1)/60.0;if(t>=a&&t<=b){var mv=m.M.Locomotion.Loading.Left(m.T);Console.WriteLine(FormattableString.Invariant($"{t,5:0.000} {t/secs,5:0.000} {mv.From,8}>{mv.To,-8} {mv.Share,4:0.00} | sh {s.x,6:0.00} {s.y,5:0.00} {s.z,5:0.00} | el {e.x,6:0.00} {e.y,5:0.00} {e.z,5:0.00} d {100*(e-we).magnitude,5:0.0} | hand {h.x,6:0.00} {h.y,5:0.00} {h.z,5:0.00} d {100*(h-wh).magnitude,5:0.0} | gun d {100*(g-wg).magnitude,5:0.0} errL {100*m.M.HoldErrorLeft:0.0}"));}
      we=e;wh=h;wg=g;}
  }
  static void HipsAt(string gun){
    foreach(var (n,go) in new (string,Action<Sim>)[]{("stand",m=>{}),("run",m=>m.Want=new Vector3(0,0,4.6f)),("crouch",m=>m.St=Stance.Crouch),("crwalk",m=>{m.St=Stance.Crouch;m.Want=new Vector3(0,0,1.6f);}),("prone",m=>m.St=Stance.Prone)}){
      var rest=new Sim(gun);var pr=rest.M.Bone("pelvis").rotation; // (posed already; the yaw off the root is what is wanted)
      var m=new Sim(gun);go(m);m.RunTo(2);var r=m.Root.transform;Vector3 L(string b)=>Quaternion.Inverse(r.rotation)*(m.M.Bone(b).position-r.position);
      var p=L("pelvis");var tl=L("thigh_l");var cl=L("calf_l");var tr=L("thigh_r");var ul=L("upperarm_l");var s2=L("spine_02");
      Console.WriteLine(FormattableString.Invariant($"{n,-7} pelvis {p.x:0.00} {p.y:0.00} {p.z:0.00} | thigh_l {tl.x:0.00} {tl.y:0.00} {tl.z:0.00} | knee_l {cl.x:0.00} {cl.y:0.00} {cl.z:0.00} | thigh_r {tr.x:0.00} {tr.y:0.00} {tr.z:0.00} | shoulder_l {ul.x:0.00} {ul.y:0.00} {ul.z:0.00} | hips' line turned to his right {Math.Atan2(-(tr.z-tl.z),tr.x-tl.x)*57.3:0}"));
    } }
#endif
}
