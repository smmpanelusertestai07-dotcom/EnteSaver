using System; using System.Collections.Generic; using System.IO; using System.Linq; using UnityEngine; using WolfArena.Core; using WolfArena.Game; using WolfArena.Core.Rules.Character; using WolfArena.Core.Rules.Motion;
#if !BEFORE
using FB=WolfArena.Core.Rules.Character.FallingBody;
#endif
public static partial class Program {
#if !BEFORE
  // the worst of many falls, straight from FallingBody (poses.txt)
  static readonly string Dump=Environment.GetEnvironmentVariable("DUMP");
  static void FallStat(){
    var t=File.ReadAllText("poses.txt").Trim().Split('\n');var poses=new Dictionary<string,float[]>();for(int i=0;i+1<t.Length;i+=2)poses[t[i].Substring(3).Trim()]=t[i+1].Split(',',StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Trim().TrimEnd('f')).Where(x=>x!="").Select(float.Parse).ToArray();
    var runs=new[]{("stand",new GVec3(0,0,0)),("run",new GVec3(0,0,4.6f)),("sprint",new GVec3(0,0,5.5f)),("stand",new GVec3(0,0,-4.6f)),("stand",new GVec3(4.6f,0,0)),("crouch",new GVec3(0,0,0)),("prone",new GVec3(0,0,0)),("air",new GVec3(0,0,3))};
    var shots=new[]{(0f,-1f),(0f,1f),(-1f,0f),(1f,0f),(.7071f,-.7071f),(0f,0f)};
    int[,] bones={{0,1},{2,3},{3,6},{6,7},{4,5},{4,8},{5,9},{8,10},{9,11},{0,12},{1,13},{12,14},{13,15}};
    var worst=new Dictionary<string,List<(double v,string s)>>();void Note(string k,double v,string s){if(!worst.TryGetValue(k,out var l))worst[k]=l=new();l.Add((v,s));}
    var sw=new System.Diagnostics.Stopwatch();int steps=0;
    foreach(var (pn,run) in runs)foreach(var (sx,sz) in shots)for(int n=0;n<16;n++){var b=new FB();var P=poses[pn];for(int i=0;i<18;i++)b.At[i]=new GVec3(P[i*3],P[i*3+1],P[i*3+2]);b.Clear(new GVec3(sx,0,sz),run);float fl=pn=="air"?-0.9f:0f;for(int c=0;c<25;c++)b.SetFloor(c,fl);double ch=n/16.0+0.02;
      var len=new float[13];for(int i=0;i<13;i++)len[i]=b.At[bones[i,0]].DistanceTo(b.At[bones[i,1]]);b.Start(new GVec3(sx,0,sz),run,ch);string say=$"{pn} run({run.x},{run.z}) shot({sx},{sz}) ch {ch:0.00} {b.Way}";
      double step=0,bone=0,floor=9,knee=9,down=-1;string ss="",bs="",fs="",ks="";var was=new GVec3[18];
      while(!b.Still){Array.Copy(b.At,was,18);sw.Start();b.Step(1/60.0);sw.Stop();steps++;if(Dump!=null&&say.StartsWith(Dump)){Console.WriteLine($"{b.Time:0.00} "+string.Join(" | ",(Environment.GetEnvironmentVariable("DJ")??"0,1,12,14,13,15,3,7").Split(',').Select(int.Parse).Select(j=>$"{JN[j]} {b.At[j].x:0.00} {b.At[j].y:0.00} {b.At[j].z:0.00}")));}double hi=0;for(int i=0;i<18;i++){double d=b.At[i].DistanceTo(was[i]);if(d>step){step=d;ss=$"{JN[i]} at {b.Time:0.00}";}if(b.At[i].y-fl<floor){floor=b.At[i].y-fl;fs=$"{JN[i]} at {b.Time:0.00}";}if(i<=7)hi=Math.Max(hi,b.At[i].y-fl);}
        for(int i=0;i<13;i++){double e=Math.Abs(b.At[bones[i,0]].DistanceTo(b.At[bones[i,1]])/len[i]-1);if(e>bone){bone=e;bs=$"{JN[bones[i,0]]}-{JN[bones[i,1]]} at {b.Time:0.00}";}}
        for(int s=0;s<2;s++){var th=b.At[12+s]-b.At[s];var right=(b.At[1]-b.At[0]).Normalized();var ah=th.Cross(right);if(ah.Length()>0.35f*th.Length()){double k=(b.At[12+s]-b.At[14+s]).Dot(ah.Normalized());if(k<knee){knee=k;ks=$"side {s} at {b.Time:0.00}";}}}
        if(hi<0.42&&down<0)down=b.Time;else if(hi>0.5)down=-1;}
      Note("step",step,ss+"  "+say);Note("bone",bone,bs+"  "+say);Note("floor",-floor,fs+"  "+say);Note("knee",-knee,ks+"  "+say);Note("down",down<0?9:down,say);Note("time",b.Time,say);Note("hips",Math.Max(b.At[0].y,b.At[1].y)-fl,say);Note("short",-b.At[7].DistanceTo((b.At[0]+b.At[1])*0.5f),say);Note("headup",b.At[7].y-fl,say);Note("limbup",Enumerable.Range(8,10).Max(i=>b.At[i].y-fl),say);}
    foreach(var (k,l) in worst){l.Sort((a,b)=>b.v.CompareTo(a.v));Console.WriteLine($"{k}: median {l[l.Count/2].v:0.000}, 90% {l[l.Count/10].v:0.000}");foreach(var (v,s) in l.Take(5))Console.WriteLine($"   {v:0.000}  {s}");}
    Console.WriteLine($"{sw.Elapsed.TotalMilliseconds/steps*1000:0.0} us a picture"); }
#endif
}
