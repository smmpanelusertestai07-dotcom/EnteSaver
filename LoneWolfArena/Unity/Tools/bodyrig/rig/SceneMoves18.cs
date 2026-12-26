#if !BEFORE
using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Reflection; using UnityEngine; using WolfArena.Core; using WolfArena.Game; using WolfArena.Core.Rules.Character; using WolfArena.Core.Rules.Motion; using WolfArena.Core.Rules.Combat;
public static partial class Program {
  // the body's sections in the bind pose, in height slices: half width, front, back
  static void Sections(){
    var inv=Body.inv;int nj=JointNames.Length;var pos=new Vector3[nj];for(int i=0;i<nj;i++){var m=inv[i]; // bind position of the joint: the point the inverse bind matrix sends to 0
        // solve R p + t = 0 -> p = -R^T t
        var t=m.Mul(Vector3.zero);var ex=m.Mul(new Vector3(1,0,0))-t;var ey=m.Mul(new Vector3(0,1,0))-t;var ez=m.Mul(new Vector3(0,0,1))-t;pos[i]=new Vector3(-Vector3.Dot(ex,t),-Vector3.Dot(ey,t),-Vector3.Dot(ez,t));}
    foreach(var n in new[]{"pelvis","spine_01","spine_02","spine_03","neck_01","head","clavicle_r","upperarm_r","lowerarm_r","hand_r","thigh_r","calf_r","foot_r"}){int i=Array.IndexOf(JointNames,n);if(i>=0)Console.WriteLine(FormattableString.Invariant($"{n,-12} ({pos[i].x:0.000},{pos[i].y:0.000},{pos[i].z:0.000})"));}
    foreach(var (nm,test) in new (string,Func<string,bool>)[]{("trunk",b=>PartOf(b)==0),("head",b=>PartOf(b)==1),("thigh_r",b=>b=="thigh_r"||b.StartsWith("thigh")&&b.EndsWith("_r")),("calf_r",b=>b.StartsWith("calf")&&b.EndsWith("_r"))}){Console.WriteLine(nm);
      var vs=new List<Vector3>();foreach(var w in Wear){var m=w.mesh;for(int k=0;k<m.v.Length;k++){int best=0;for(int c=1;c<4;c++)if(m.w[k*4+c]>m.w[k*4+best])best=c;if(test(JointNames[m.j[k*4+best]].ToLowerInvariant()))vs.Add(m.v[k]);}}
      float lo=vs.Min(v=>v.y),hi=vs.Max(v=>v.y);for(float y=lo;y<hi;y+=0.04f){var s=vs.Where(v=>v.y>=y&&v.y<y+0.04f).ToList();if(s.Count<4)continue;float cx=(s.Min(v=>v.x)+s.Max(v=>v.x))/2;var mid=s.Where(v=>Math.Abs(v.x-cx)<0.05f).ToList();var side=s.Where(v=>Math.Abs(v.x-cx)>0.08f&&Math.Abs(v.x-cx)<0.14f).ToList();Console.WriteLine(FormattableString.Invariant($"  y {y:0.00}: x {s.Min(v=>v.x):0.000} .. {s.Max(v=>v.x):0.000}  z {(mid.Count>0?mid.Min(v=>v.z):0):0.000} .. {(mid.Count>0?mid.Max(v=>v.z):0):0.000}")+(side.Count>0?FormattableString.Invariant($"   10 cm to a side z {side.Min(v=>v.z):0.000} .. {side.Max(v=>v.z):0.000}"):""));}}}
}

#endif
