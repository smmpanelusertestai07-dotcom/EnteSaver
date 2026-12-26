#if !BEFORE
using System; using System.Collections.Generic; using System.IO; using System.Linq; using UnityEngine; using WolfArena.Core; using WolfArena.Game; using WolfArena.Core.Rules.Character; using WolfArena.Core.Rules.Motion; using WolfArena.Core.Rules.Combat;
public static partial class Program {
  // how deep a gun is in the drawn body (the posed meshes themselves): the gun's vertices against the nearest vertex of trunk, head, legs, upper arms
  sealed class Flesh { public int[] mesh,vert; public int part; }
  static List<(int mesh,int[] vs,int[] part)> fleshOf;static int[][] fleshTri;static float flip=1;
  static readonly string[] Parts={"trunk","head","legs","arms"};
  static int PartOf(string b){b=b.ToLowerInvariant();if(b.Contains("spine")||b.Contains("pelvis")||b.Contains("neck")||b.Contains("clavicle"))return 0;if(b.Contains("head"))return 1;if(b.Contains("thigh")||b.Contains("calf"))return 2;if(b.Contains("upperarm"))return 3;return -1;}
  static void FleshInit(){fleshOf=new();for(int mi=0;mi<Wear.Count;mi++){var m=Wear[mi].mesh;int n=m.v.Length;var p=new int[n];for(int k=0;k<n;k++){int best=0;for(int c=1;c<4;c++)if(m.w[k*4+c]>m.w[k*4+best])best=c;p[k]=PartOf(JointNames[m.j[k*4+best]]);}fleshOf.Add((mi,Enumerable.Range(0,n).ToArray(),p));}}
  sealed class FleshNow { public Vector3[] v,n; public int[] part; public int count; }
  static FleshNow Posed(Sim s){if(fleshOf==null)FleshInit();int nj=JointNames.Length;var bp=new Vector3[nj];var br=new Quaternion[nj];for(int i=0;i<nj;i++)s.M.skel[i].GetPositionAndRotation(out bp[i],out br[i]);var inv=Body.inv;var V=new List<Vector3>();var N=new List<Vector3>();var P=new List<int>();
    for(int mi=0;mi<Wear.Count;mi++){var mesh=Wear[mi].mesh;var o=new Vector3[mesh.v.Length];for(int k=0;k<o.Length;k++){Vector3 q=Vector3.zero;for(int c=0;c<4;c++){float w=mesh.w[k*4+c];if(w<=0)continue;int j=mesh.j[k*4+c];q+=(bp[j]+br[j]*inv[j].Mul(mesh.v[k]))*w;}o[k]=q;}
      var nn=new Vector3[o.Length];for(int i=0;i<mesh.t.Length;i+=3){var c=Vector3.Cross(o[mesh.t[i+1]]-o[mesh.t[i]],o[mesh.t[i+2]]-o[mesh.t[i]]);nn[mesh.t[i]]+=c;nn[mesh.t[i+1]]+=c;nn[mesh.t[i+2]]+=c;}
      var pa=fleshOf[mi].part;for(int k=0;k<o.Length;k++)if(pa[k]>=0){V.Add(o[k]);N.Add(nn[k].normalized*flip);P.Add(pa[k]);}}
    return new FleshNow{v=V.ToArray(),n=N.ToArray(),part=P.ToArray(),count=V.Count};}
  static bool fleshChecked;
  static void CheckFlip(Sim s){if(fleshChecked)return;fleshChecked=true;var f=Posed(s);var a=s.M.RigNow(1);var b=s.M.RigNow(4);float sum=0;for(int i=0;i<f.count;i++)if(f.part[i]==0){var ax=(b-a).normalized;var d=f.v[i]-a;d-=ax*Vector3.Dot(d,ax);sum+=Vector3.Dot(d.normalized,f.n[i]);}if(sum<0)flip=-1;}
  // the gun's own points: its vertices, thinned to about 260 but with its ends kept, in the weapon's frame
  static Vector3[] GunPoints(Transform w){var l=new List<Vector3>();var inv=Quaternion.Inverse(w.rotation);foreach(var mf in w.gameObject.GetComponentsInChildren<MeshFilter>(false)){mf.transform.GetPositionAndRotation(out var p,out var r);foreach(var v in mf.sharedMesh.v)l.Add(inv*(p+r*v-w.position));}
    var cell=new Dictionary<(int,int,int),Vector3>();foreach(var v in l){var k=((int)Math.Floor(v.x/0.03f),(int)Math.Floor(v.y/0.03f),(int)Math.Floor(v.z/0.03f));if(!cell.TryGetValue(k,out var o)||Math.Abs(v.z)>Math.Abs(o.z))cell[k]=v;}return cell.Values.ToArray();}
  static string GunPart(Vector3 p,GunShape sh){if(p.z<-0.03f)return p.z<-(sh.ButtBack-0.06f)?"butt":"stock";if(sh.MagZ!=0&&Math.Abs(p.z-sh.MagZ)<0.06f&&p.y<sh.BoreY-0.05f)return "mag";if(p.y<-0.03f&&p.z<0.06f)return "grip";return p.z>0.25f?"barrel":"body";}
  // the deepest point (m) and where, against each of the four parts
  static void Deep(FleshNow f,Vector3[] pts,Vector3 wp,Quaternion wr,float[] deep,Vector3[] at){for(int i=0;i<4;i++)deep[i]=0;Vector3 lo=new Vector3(9e9f,9e9f,9e9f),hi=-lo;foreach(var p in pts){var q=wp+wr*p;lo=new Vector3(Math.Min(lo.x,q.x),Math.Min(lo.y,q.y),Math.Min(lo.z,q.z));hi=new Vector3(Math.Max(hi.x,q.x),Math.Max(hi.y,q.y),Math.Max(hi.z,q.z));}
    var near=new List<int>();for(int i=0;i<f.count;i++){var v=f.v[i];if(v.x>lo.x-.12f&&v.x<hi.x+.12f&&v.y>lo.y-.12f&&v.y<hi.y+.12f&&v.z>lo.z-.12f&&v.z<hi.z+.12f)near.Add(i);}
    foreach(var p in pts){var q=wp+wr*p;for(int part=0;part<4;part++){}
      var bd=new float[]{9,9,9,9};var bi=new int[]{-1,-1,-1,-1};foreach(int i in near){float dx=f.v[i].x-q.x,dy=f.v[i].y-q.y,dz=f.v[i].z-q.z,d=dx*dx+dy*dy+dz*dz;int a=f.part[i];if(d<bd[a]){bd[a]=d;bi[a]=i;}}
      for(int a=0;a<4;a++)if(bi[a]>=0&&bd[a]<0.0225f){float sd=Vector3.Dot(q-f.v[bi[a]],f.n[bi[a]]);if(sd<0){float dd=Math.Min(-sd,(float)Math.Sqrt(bd[a]));if(dd>deep[a]){deep[a]=dd;at[a]=p;}}}}}
  static void Through(string only){
    string[] guns=Environment.GetEnvironmentVariable("GUNS")=="all"?new[]{"weapon_ar","weapon_smg","weapon_sg","weapon_lever","weapon_ak","weapon_groza","weapon_bizon","weapon_sks","weapon_kar98k","weapon_sniper","weapon_pistol","weapon_m1917","weapon_sidearm"}:only.Split('+');
    bool brief=Environment.GetEnvironmentVariable("BRIEF")!=null;
    foreach(var g in guns){float all=0;string where="";
      void One(string n,Action<Sim> setup,Action<Sim> act,double pre=1.5,double len=1.0){var m=new Sim(g);setup?.Invoke(m);m.RunTo(pre);act?.Invoke(m);var worst=new float[4];var wa=new Vector3[4];var wt=new double[4];int bad=0,k=0;var sh=m.M.Shape;Transform had=null;Vector3[] pts=null;
        var deep=new float[4];var at=new Vector3[4];int every=len>1.3?3:2;for(int i=0;i<(int)(len*60);i++){m.Step();if(i%every!=0)continue;k++;var w=m.M.Weapon;if(w==null||!w.gameObject.activeSelf)continue;if(w!=had){had=w;pts=GunPoints(w);sh=m.M.Shape;}var f=new Shape(m);w.GetPositionAndRotation(out var wp,out var wr);for(int a=0;a<4;a++)deep[a]=0;foreach(var p in pts){var q=wp+wr*p;for(int a=0;a<4;a++){float d=f.Deep(a,q);if(d>deep[a]){deep[a]=d;at[a]=p;}}}bool b=false;for(int a=0;a<3;a++){if(deep[a]>0.015f)b=true;}if(b)bad++;for(int a=0;a<4;a++)if(deep[a]>worst[a]){worst[a]=deep[a];wa[a]=at[a];wt[a]=m.T-pre;}}
        int top=0;for(int a=1;a<3;a++)if(worst[a]>worst[top])top=a;if(worst[top]>all){all=worst[top];where=n+" "+Parts[top];}
        if(!brief||worst[top]>0.02f)Console.WriteLine(FormattableString.Invariant($"  {n,-22} {100.0*bad/k,4:0}% of pictures over 1.5 cm | ")+string.Join(" | ",Enumerable.Range(0,4).Select(a=>FormattableString.Invariant($"{Parts[a]} {worst[a]*100,4:0.0}")+(worst[a]>0.015f?FormattableString.Invariant($" {GunPart(wa[a],sh)} ({wa[a].x*100:0},{wa[a].y*100:0},{wa[a].z*100:0}) at {wt[a]:0.00}"):""))));}
      Console.WriteLine($"{V} {g}");
      One("stand low",null,null); One("stand aimed",m=>m.Ads=true,null); One("aim up 50",m=>{m.Ads=true;m.AimPitch=50;},null); One("aim down 50",m=>{m.Ads=true;m.AimPitch=-50;},null);
      One("walk",m=>m.Want=new Vector3(0,0,1.85f),null); One("run",m=>m.Want=new Vector3(0,0,4.6f),null); One("sprint",m=>{m.Want=new Vector3(0,0,5.5f);m.Sprint=true;},null); One("run aimed",m=>{m.Want=new Vector3(0,0,3.9f);m.Ads=true;},null); One("run right aimed",m=>{m.Want=new Vector3(3.9f,0,0);m.Ads=true;},null); One("run left aimed",m=>{m.Want=new Vector3(-3.9f,0,0);m.Ads=true;},null);One("run right",m=>{m.Want=new Vector3(4.6f,0,0);},null); One("run left",m=>{m.Want=new Vector3(-4.6f,0,0);},null); One("run back",m=>{m.Want=new Vector3(0,0,-4.6f);},null);
      One("crouch low",m=>m.St=Stance.Crouch,null); One("crouch aimed",m=>{m.St=Stance.Crouch;m.Ads=true;},null); One("crouch walk",m=>{m.St=Stance.Crouch;m.Want=new Vector3(0,0,1.6f);},null); One("crouch aim down 40",m=>{m.St=Stance.Crouch;m.Ads=true;m.AimPitch=-40;},null); One("prone low",m=>m.St=Stance.Prone,null); One("prone aimed",m=>{m.St=Stance.Prone;m.Ads=true;},null); One("crawl",m=>{m.St=Stance.Prone;m.Want=new Vector3(0,0,0.7f);},null);
      One("raise",null,m=>m.M.OnFire(),1.5,0.4); One("lower",m=>{},m=>{m.M.OnFire();},1.5,2.4); One("crouch down",null,m=>m.St=Stance.Crouch,1.5,0.6); One("lie down",null,m=>m.St=Stance.Prone,1.5,0.7); One("get up",m=>m.St=Stance.Prone,m=>m.St=Stance.Stand,1.5,0.8);
      One("jump",null,m=>m.Jump(),1.5,1.3); One("jump running",m=>m.Want=new Vector3(0,0,4.6f),m=>m.Jump(),1.5,1.3); One("hit",null,m=>m.M.PlayHit(),1.5,0.6); One("throw",null,m=>m.M.PlayThrow(),1.5,1.2); One("throw crouched",m=>m.St=Stance.Crouch,m=>m.M.PlayThrow(),1.5,1.2); One("heal begins",null,m=>m.M.PlayHeal(true),1.5,1.2); One("heal ends",m=>m.M.PlayHeal(true),m=>m.M.PlayHeal(false),1.5,1.0); One("heal crouched",m=>m.St=Stance.Crouch,m=>m.M.PlayHeal(true),1.5,1.2);
      string other=g=="weapon_ar"?"weapon_ak":"weapon_ar";One("to another long gun",null,m=>m.M.PlaySwap(other,0.4f),1.5,1.0); One("from the sidearm",m=>m.M.SetLoadout("weapon_sidearm"),m=>m.M.PlaySwap(g,0.4f),1.5,1.0); One("from the fists",m=>m.M.PlaySwap("",0.2f),m=>m.M.PlaySwap(g,0.4f),1.5,1.0);
      One("reload",null,m=>m.M.PlayReload(2.4f),1.5,2.8); One("reload running",m=>m.Want=new Vector3(0,0,4.6f),m=>m.M.PlayReload(2.4f),1.5,2.8); One("reload crouched",m=>m.St=Stance.Crouch,m=>m.M.PlayReload(2.4f),1.5,2.8); One("reload prone",m=>m.St=Stance.Prone,m=>m.M.PlayReload(2.4f),1.5,2.8);
      Console.WriteLine(FormattableString.Invariant($"  WORST {all*100:0.0} cm: {where}"));} }
}

#endif
