using System; using System.Collections.Generic; using System.IO; using System.Linq; using UnityEngine; using WolfArena.Core; using WolfArena.Game; using WolfArena.Core.Rules.Character; using WolfArena.Core.Rules.Motion;
public static partial class Program {
  static readonly string[] RN=CharacterModel.RoleNames;
  static partial void SceneMore(string kind,string nm,string gun,Sim s,string[] views){ switch(kind){
    case "measure": {
      void Dump(string n,Sim m){Console.WriteLine("== "+n);for(int r=0;r<20;r++)Console.WriteLine($"  {RN[r],-11} pose {m.M.RigPos(r)-m.Pos} now {m.M.RigNow(r)-m.Pos}");var hr=m.M.RigRot(11);var hl=m.M.RigRot(8);Console.WriteLine($"  GripR {hr} GripL {hl} weapon {m.M.Weapon.position-m.Pos} {m.M.Weapon.rotation} muzzle {m.M.MuzzlePosition()-m.Pos}");}
      s.Ads=true;s.RunTo(3);Dump("aim idle",s);
      var a=s.M;float l1=Vector3.Distance(a.RigPos(9),a.RigPos(10)),l2=Vector3.Distance(a.RigPos(10),a.RigPos(11));Console.WriteLine($"arm {l1} {l2} clav {Vector3.Distance(a.Bone("clavicle_r").position,a.RigPos(9))}");
      foreach(var (n,v,sp) in new[]{("run",4.6f,false),("sprint",5.5f,true),("walk",1.85f,false)}){var m=new Sim(gun);m.Want=new Vector3(0,0,v);m.Sprint=sp;m.RunTo(3);Vector3 hs=Vector3.zero,cs=Vector3.zero,ps=Vector3.zero;float x0=9,x1=-9;for(int i=0;i<36;i++){m.Step();var h=m.M.RigPos(5)-m.Pos;hs+=h;cs+=(m.M.RigPos(2)+m.M.RigPos(3))*0.5f-m.Pos;ps+=m.M.RigPos(0)-m.Pos;var sh=m.M.RigPos(9)-m.M.RigPos(6);float ya=(float)(Math.Atan2(-sh.z,sh.x)*180/Math.PI);x0=Math.Min(x0,ya);x1=Math.Max(x1,ya);}Console.WriteLine($"{n}: head {hs/36} chest {cs/36} pelvis {ps/36} shoulder line yaw {x0:F1}..{x1:F1}");}
      } break;
    default: SceneMoves(kind,nm,gun,s,views); break; } }
  static partial void SceneMoves(string kind,string nm,string gun,Sim s,string[] views);
}
