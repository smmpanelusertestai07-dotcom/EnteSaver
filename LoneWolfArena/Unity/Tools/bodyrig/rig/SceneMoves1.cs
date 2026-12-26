using System; using System.Collections.Generic; using System.IO; using System.Linq; using UnityEngine; using WolfArena.Core; using WolfArena.Game; using WolfArena.Core.Rules.Character; using WolfArena.Core.Rules.Motion;
public static partial class Program {
  static void Close(string nm,Sim m,string[] vs,float dist=1.9f,float h=1.2f,int w=360,int hh=380,float fov=36){var snap=m.Snap();foreach(var v in vs){var R=new Raster(w*2,hh*2);View.Draw(R,snap,m.Pos,m.AimYaw,v,dist,fov,h);R.Save($"{Out}/{nm}~{V}~{v}~00.ppm");}}
  static Sim Posed(string gun,string pose){var m=new Sim(gun=="weapon_fists"?null:gun);float t=3;switch(pose){case "walk":m.Want=new Vector3(0,0,1.85f);break;case "run":m.Want=new Vector3(0,0,4.6f);break;case "run2":m.Want=new Vector3(0,0,4.6f);t=3.3f;break;case "sprint":m.Want=new Vector3(0,0,5.5f);m.Sprint=true;break;case "sprint2":m.Want=new Vector3(0,0,5.5f);m.Sprint=true;t=3.3f;break;case "crouch":m.St=Stance.Crouch;break;case "runr":m.Want=new Vector3(4.6f,0,0);break;case "runr2":m.Want=new Vector3(4.6f,0,0);t=3.3f;break;case "runl":m.Want=new Vector3(-4.6f,0,0);break;case "runl2":m.Want=new Vector3(-4.6f,0,0);t=3.3f;break;case "runb":m.Want=new Vector3(0,0,-4.6f);break;case "runfr":m.Want=new Vector3(3.25f,0,3.25f);break;case "crwalk":m.St=Stance.Crouch;m.Want=new Vector3(0,0,1.6f);break;case "crwalk2":m.St=Stance.Crouch;m.Want=new Vector3(0,0,1.6f);t=3.35f;break;case "heal":m.RunTo(2);m.M.PlayHeal(true);break;case "thrown":m.RunTo(2.5);m.M.PlayThrow();break;case "aim":m.Ads=true;break;case "craim":m.St=Stance.Crouch;m.Ads=true;break;case "prone":m.St=Stance.Prone;break;case "air":m.Want=new Vector3(0,0,4.6f);break;case "strafe":m.Want=new Vector3(4.0f,0,0);m.Ads=true;break;}m.RunTo(t);if(pose=="air"){m.Jump();m.RunTo(t+0.3f);}return m;}
  static partial void SceneMoves(string kind,string nm,string gun,Sim s,string[] views){ switch(kind){
    case "closeup": foreach(var p in (Environment.GetEnvironmentVariable("POSES")??"ready,run,sprint,crouch,aim").Split(',')){var m=Posed(gun,p);float h=p.StartsWith("cr")?0.85f:p=="prone"?0.35f:p=="air"?1.2f:1.15f;Close(nm+"-"+p,m,(Environment.GetEnvironmentVariable("CV")??"front,q,ql,side").Split(','),2.0f,h);} break;
#if !BEFORE
    case "herotop": HeroTop(gun); break;
    case "relpath": RelPath(gun); break;
    case "hipsat": HipsAt(gun); break;
#endif
    case "jumpnum": JumpNum(gun); break;
    case "clipsnow": ClipsNow(gun); break;
    case "jumpat": JumpTimes(nm,gun); break;
    case "rel": Rel(nm,gun,false); break;
    case "bolt": Rel(nm,gun,true); break;
    default: SceneMoves2(kind,nm,gun,s,views); break; } }
  static partial void SceneMoves2(string kind,string nm,string gun,Sim s,string[] views);
}
