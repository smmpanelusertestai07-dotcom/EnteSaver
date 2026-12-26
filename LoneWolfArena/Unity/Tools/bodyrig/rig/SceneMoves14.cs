using System; using System.Collections.Generic; using System.IO; using System.Linq; using UnityEngine; using WolfArena.Core; using WolfArena.Game; using WolfArena.Core.Rules.Character; using WolfArena.Core.Rules.Motion; using WolfArena.Core.Rules.Combat;
public static partial class Program {
  static void Shoulders(string gun){
    void One(string n,Action<Sim> setup){var m=new Sim(gun);setup(m);m.RunTo(2);double lo=999,hi=-999,sum=0,clo=999,chi=-999,csum=0;int k=60;for(int i=0;i<k;i++){m.Step();var a=Quaternion.Inverse(m.Root.transform.rotation)*(m.M.RigNow(9)-m.M.RigNow(6));double y=Math.Atan2(-a.z,a.x)*180/Math.PI;lo=Math.Min(lo,y);hi=Math.Max(hi,y);sum+=y;
        var c=Quaternion.Inverse(m.Root.transform.rotation)*(m.M.RigNow(15)-m.M.RigNow(12));double z=Math.Atan2(-c.z,c.x)*180/Math.PI;clo=Math.Min(clo,z);chi=Math.Max(chi,z);csum+=z;}
      Console.WriteLine(FormattableString.Invariant($"{n,-22} shoulders' line to his right {sum/k,6:0.0} ({lo,6:0.0} .. {hi,6:0.0})   hips {csum/k,6:0.0} ({clo,6:0.0} .. {chi,6:0.0})"));}
    foreach(var ads in new[]{false,true}){Console.WriteLine(ads?"aimed":"low");
    One("stand",m=>m.Ads=ads);One("walk",m=>{m.Ads=ads;m.Want=new Vector3(0,0,1.85f);});One("run",m=>{m.Ads=ads;m.Want=new Vector3(0,0,ads?3.9f:4.6f);});if(!ads)One("sprint",m=>{m.Sprint=true;m.Want=new Vector3(0,0,5.5f);});
    float v=ads?3.9f:4.6f,d=v*0.7071f;One("right",m=>{m.Ads=ads;m.Want=new Vector3(v,0,0);});One("left",m=>{m.Ads=ads;m.Want=new Vector3(-v,0,0);});One("back",m=>{m.Ads=ads;m.Want=new Vector3(0,0,-v);});One("ahead right",m=>{m.Ads=ads;m.Want=new Vector3(d,0,d);});One("ahead left",m=>{m.Ads=ads;m.Want=new Vector3(-d,0,d);});One("back right",m=>{m.Ads=ads;m.Want=new Vector3(d,0,-d);});One("back left",m=>{m.Ads=ads;m.Want=new Vector3(-d,0,-d);});
    One("crouch",m=>{m.Ads=ads;m.St=Stance.Crouch;});One("crouch walk",m=>{m.Ads=ads;m.St=Stance.Crouch;m.Want=new Vector3(0,0,1.6f);});One("crouch right",m=>{m.Ads=ads;m.St=Stance.Crouch;m.Want=new Vector3(1.6f,0,0);});One("crouch left",m=>{m.Ads=ads;m.St=Stance.Crouch;m.Want=new Vector3(-1.6f,0,0);});One("prone",m=>{m.Ads=ads;m.St=Stance.Prone;});} }
}
