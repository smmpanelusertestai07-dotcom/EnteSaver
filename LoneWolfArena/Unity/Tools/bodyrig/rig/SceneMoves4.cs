using System; using System.Collections.Generic; using System.IO; using System.Linq; using UnityEngine; using WolfArena.Core; using WolfArena.Game; using WolfArena.Core.Rules.Character; using WolfArena.Core.Rules.Motion;
public static partial class Program {
  static partial void SceneMoves4(string kind,string nm,string gun,Sim s,string[] views){ double T0=2; var W=Environment.GetEnvironmentVariable("VIEWS")?.Split(',')??new[]{"behind","side","front"};
    switch(kind){
    case "start":s.RunTo(T0);s.Want=new Vector3(0,0,4.6f);Strip(nm,s,T0+1/60.0,3/60.0,12,W);break;
    case "stop":s.Want=new Vector3(0,0,4.6f);s.RunTo(T0);s.Want=Vector3.zero;Strip(nm,s,T0+1/60.0,3/60.0,12,W);break;
    case "flip":s.Want=new Vector3(-4.6f,0,0);s.RunTo(T0);s.Want=new Vector3(4.6f,0,0);Strip(nm,s,T0+1/60.0,3/60.0,12,W);break;
    case "flipA":s.Ads=true;s.Want=new Vector3(-3.9f,0,0);s.RunTo(T0);s.Want=new Vector3(3.9f,0,0);Strip(nm,s,T0+1/60.0,3/60.0,12,W);break;
    case "turn90":s.RunTo(T0);s.Script=z=>{if(z.T<=T0+0.5){z.BodyYaw+=3;z.AimYaw=z.BodyYaw;}};Strip(nm,s,T0+1/60.0,5/60.0,12,W,camYaw:_=>0);break;
    case "turn180":s.RunTo(T0);s.Script=z=>{if(z.T<=T0+0.5){z.BodyYaw+=6;z.AimYaw=z.BodyYaw;}};Strip(nm,s,T0+1/60.0,5/60.0,12,W,camYaw:_=>0);break;
    case "half":s.Want=new Vector3(0,0,4.6f);s.RunTo(T0);s.Script=z=>{if(z.T<=T0+0.3){z.BodyYaw+=10;z.AimYaw=z.BodyYaw;}z.Want=Quaternion.Euler(0,z.BodyYaw,0)*new Vector3(0,0,4.6f);};Strip(nm,s,T0+1/60.0,3/60.0,12,W);break;
    case "curve":s.Want=new Vector3(0,0,4.6f);s.RunTo(T0);s.Script=z=>{if(z.T<=T0+0.8){z.BodyYaw+=2.5f;z.AimYaw=z.BodyYaw;}z.Want=Quaternion.Euler(0,z.BodyYaw,0)*new Vector3(0,0,4.6f);};Strip(nm,s,T0+1/60.0,6/60.0,12,W);break;
    case "jumprun":s.Want=new Vector3(0,0,4.6f);s.RunTo(T0);s.Jump();Strip(nm,s,T0+1/60.0,6/60.0,12,W);break;
    case "jumpst":s.RunTo(T0);s.Jump();Strip(nm,s,T0+1/60.0,6/60.0,12,W);break;
    case "crouchdown":s.RunTo(T0);s.St=Stance.Crouch;Strip(nm,s,T0+1/60.0,2/60.0,12,W);break;
    case "pronedown":s.RunTo(T0);s.St=Stance.Prone;Strip(nm,s,T0+1/60.0,3/60.0,12,W);break;
    case "proneup":s.St=Stance.Prone;s.RunTo(T0+1);s.St=Stance.Stand;Strip(nm,s,T0+1+1/60.0,5/60.0,14,W);break;
    default: SceneMoves5(kind,nm,gun,s,views); break; } }
  static partial void SceneMoves5(string kind,string nm,string gun,Sim s,string[] views);
}
