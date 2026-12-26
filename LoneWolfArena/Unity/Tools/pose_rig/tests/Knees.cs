// private: how long a knee bends the wrong way in many falls
using System; using System.Collections.Generic; using System.Linq; using NUnit.Framework; using WolfArena.Core; using WolfArena.Core.Rules.Character; using B=WolfArena.Core.Rules.Character.FallingBody;
public sealed class Knees {
  static readonly float[] Stand =
        {
            -0.109f, 0.936f, 0.021f, 0.106f, 0.936f, -0.033f, -0.006f, 1.030f, -0.023f, -0.002f, 1.155f, -0.008f, -0.140f, 1.379f, 0.215f, 0.240f, 1.394f, -0.034f,
            0.038f, 1.495f, 0.078f, 0.056f, 1.690f, 0.117f, -0.261f, 1.146f, 0.202f, 0.287f, 1.145f, 0.036f, -0.105f, 1.024f, 0.388f, 0.118f, 1.195f, 0.243f,
            -0.156f, 0.516f, 0.168f, 0.195f, 0.504f, 0.044f, -0.202f, 0.073f, 0.088f, 0.124f, 0.073f, -0.072f, -0.179f, 0.008f, 0.216f, 0.196f, 0.008f, 0.036f,
        };
        static readonly float[] Run =
        {
            -0.092f, 0.952f, -0.073f, 0.130f, 0.959f, -0.062f, 0.017f, 1.051f, -0.077f, 0.012f, 1.173f, -0.049f, -0.185f, 1.358f, 0.167f, 0.241f, 1.416f, 0.020f,
            0.014f, 1.497f, 0.094f, 0.021f, 1.686f, 0.142f, -0.278f, 1.115f, 0.201f, 0.290f, 1.166f, 0.081f, -0.128f, 1.064f, 0.422f, 0.117f, 1.211f, 0.287f,
            -0.128f, 0.514f, 0.011f, 0.139f, 0.635f, 0.246f, -0.084f, 0.398f, -0.424f, 0.124f, 0.190f, 0.168f, -0.082f, 0.271f, -0.352f, 0.119f, 0.139f, 0.304f,
        };
        static readonly float[] Crouch =
        {
            -0.109f, 0.522f, -0.028f, 0.104f, 0.522f, -0.089f, -0.004f, 0.617f, -0.063f, 0.006f, 0.739f, -0.031f, -0.133f, 0.949f, 0.205f, 0.247f, 0.980f, -0.041f,
            0.045f, 1.074f, 0.076f, 0.058f, 1.268f, 0.101f, -0.242f, 0.714f, 0.249f, 0.280f, 0.749f, 0.080f, -0.114f, 0.776f, 0.482f, 0.118f, 0.843f, 0.278f,
            -0.110f, 0.481f, 0.418f, 0.307f, 0.229f, 0.182f, -0.168f, 0.073f, 0.231f, 0.114f, 0.140f, -0.216f, -0.149f, 0.008f, 0.360f, 0.141f, 0.008f, -0.160f,
        };
        static readonly float[] Prone =
        {
            -0.109f, 0.172f, -0.236f, 0.105f, 0.172f, -0.297f, 0.023f, 0.203f, -0.180f, 0.055f, 0.235f, -0.064f, -0.064f, 0.224f, 0.301f, 0.346f, 0.260f, 0.123f,
            0.148f, 0.329f, 0.264f, 0.179f, 0.472f, 0.378f, 0.041f, 0.233f, 0.542f, 0.521f, 0.179f, 0.300f, 0.217f, 0.287f, 0.742f, 0.310f, 0.249f, 0.457f,
            -0.163f, 0.072f, -0.669f, 0.161f, 0.072f, -0.730f, -0.200f, 0.155f, -1.111f, 0.200f, 0.155f, -1.172f, -0.202f, 0.010f, -1.119f, 0.202f, 0.010f, -1.180f,
        };
        static readonly float[] Air =
        {
            -0.107f, 0.992f, 0.026f, 0.112f, 0.992f, -0.013f, -0.000f, 1.086f, -0.009f, 0.002f, 1.211f, 0.005f, -0.141f, 1.438f, 0.222f, 0.238f, 1.455f, -0.027f,
            0.034f, 1.555f, 0.082f, 0.049f, 1.750f, 0.117f, -0.279f, 1.220f, 0.173f, 0.261f, 1.219f, 0.086f, -0.174f, 1.232f, 0.424f, 0.092f, 1.317f, 0.275f,
            -0.124f, 0.710f, 0.372f, 0.221f, 0.603f, 0.180f, -0.125f, 0.362f, 0.084f, 0.105f, 0.325f, -0.157f, -0.116f, 0.254f, 0.180f, 0.124f, 0.201f, -0.083f,
        };

        static readonly (string Name, float[] At, GVec3 Run)[] Poses =
        {
            ("standing", Stand, GVec3.ZERO), ("running", Run, new GVec3(0f, 0f, 4.6f)), ("running back", Stand, new GVec3(0f, 0f, -4.6f)),
            ("running right", Stand, new GVec3(4.6f, 0f, 0f)), ("crouched", Crouch, GVec3.ZERO), ("lying", Prone, GVec3.ZERO), ("in the air", Air, new GVec3(0f, 0f, 3f)),
        };

        static readonly (string Name, GVec3 Way)[] Shots =
        {
            ("from the front", new GVec3(0f, 0f, -1f)), ("from behind", new GVec3(0f, 0f, 1f)), ("from his right", new GVec3(-1f, 0f, 0f)),
            ("from his left", new GVec3(1f, 0f, 0f)), ("from the front left", new GVec3(0.7071f, 0f, -0.7071f)), ("from nowhere", GVec3.ZERO),
        };

        
  static float Knee(B b,int side){ GVec3 thigh=b.At[B.KneeL+side]-b.At[B.HipL+side],right=(b.At[B.HipR]-b.At[B.HipL]).Normalized(); GVec3 front=thigh.Cross(right); return front.Length()<0.35f*thigh.Length()?0f:(b.At[B.KneeL+side]-b.At[B.AnkleL+side]).Dot(front.Normalized()); }
  [Test] public void Scan(){ int NC=int.Parse(Environment.GetEnvironmentVariable("NC")??"24"),NP=int.Parse(Environment.GetEnvironmentVariable("NP")??"3"); string only=Environment.GetEnvironmentVariable("ONLY"); double lim=double.Parse(Environment.GetEnvironmentVariable("DEEP")??"0.15",System.Globalization.CultureInfo.InvariantCulture);
    var r=new Random(7); foreach(var (pose,at,run) in Poses){ if(only!=null&&!pose.StartsWith(only))continue; var l=new List<(double t,double deep,string say)>(); var downs=new List<double>(); int still=0; foreach(var (from,shot) in Shots)for(int n=0;n<NC;n++)for(int q=0;q<NP;q++){ var b=new B(); for(int i=0;i<B.Points;i++)b.At[i]=new GVec3(at[i*3]+(q==0?0f:(float)(r.NextDouble()-.5)*.002f),at[i*3+1]+(q==0?0f:(float)(r.NextDouble()-.5)*.002f),at[i*3+2]+(q==0?0f:(float)(r.NextDouble()-.5)*.002f)); b.Clear(shot,run); float fl=at==Air?-0.9f:0f; for(int c=0;c<B.Cells*B.Cells;c++)b.SetFloor(c,fl); double ch=(n+.24)/NC; b.Start(shot,run,ch);
        var wr=new double[2]; double most=0,deep=0,when=0,dn=-1; int sd=0; while(!b.Still){ b.Step(1/60.0); for(int s=0;s<2;s++){ float k=Knee(b,s); wr[s]=k<-lim?wr[s]+1/60.0:0; if(wr[s]>most){most=wr[s];when=b.Time;sd=s;} deep=Math.Min(deep,k);} float hi=0; for(int i=0;i<=B.Head;i++)if(i!=B.ShoulderL&&i!=B.ShoulderR)hi=Math.Max(hi,b.At[i].y-fl); if(hi<.42f&&dn<0)dn=b.Time; else if(hi>.5f)dn=-1; }
        float end=Math.Min(Knee(b,0),Knee(b,1)); downs.Add(dn<0?9:dn); if(dn<0||dn>1.02+(at==Air?.4:0))Console.WriteLine(FormattableString.Invariant($"KNEE   NEVER down {pose} {from} ch {ch:0.000} q{q} {b.Way} dn {dn:0.00} head {b.At[B.Head].y-fl:0.00} chest {b.At[B.Chest].y-fl:0.00} hips {b.At[0].y-fl:0.00}")); if(end<-lim)still++; l.Add((most,deep,FormattableString.Invariant($"{from} ch {ch:0.000} q{q} side {sd} until {when:0.00} end {end:0.00} of {b.Time:0.00} {b.Way}"))); }
      l.Sort((x,y)=>y.t.CompareTo(x.t)); downs.Sort(); foreach(var g in l.GroupBy(x=>x.say.Split(' ')[^1]))Console.WriteLine(FormattableString.Invariant($"KNEE   way {g.Key,-8} {g.Count()} falls, over .14: {g.Count(x=>x.t>.14)}, over .3: {g.Count(x=>x.t>.3)}")); Console.WriteLine(FormattableString.Invariant($"KNEE {pose}: {l.Count} falls, over .14 s: {l.Count(x=>x.t>.14)}, over .3 s: {l.Count(x=>x.t>.3)}, wrong at the end: {still}; down median {downs[downs.Count/2]:0.00} 90% {downs[downs.Count*9/10]:0.00} last {downs[^1]:0.00}")); if(Environment.GetEnvironmentVariable("ENDS")!=null)foreach(var x in l.Where(x=>x.say.Contains("end -0.")&&!x.say.Contains("end -0.0")).Take(14))Console.WriteLine(FormattableString.Invariant($"KNEE  E  {x.t:0.00} s, deepest {x.deep:0.00}  {x.say}")); foreach(var x in l.Take(5))Console.WriteLine(FormattableString.Invariant($"KNEE     {x.t:0.00} s, deepest {x.deep:0.00}  {x.say}")); } }
  [Test] public void One(){ foreach(var c in (Environment.GetEnvironmentVariable("CASE")??"crouched|from the front left|0.552|1").Split(';')){ var a=c.Split('|'); var ps=Poses.First(x=>x.Name==a[0]); var sh=Shots.First(x=>x.Name==a[1]).Way; double ch=double.Parse(a[2],System.Globalization.CultureInfo.InvariantCulture); int sd=int.Parse(a[3]); var b=new B(); for(int i=0;i<B.Points;i++)b.At[i]=new GVec3(ps.At[i*3],ps.At[i*3+1],ps.At[i*3+2]); b.Clear(sh,ps.Run); for(int k=0;k<B.Cells*B.Cells;k++)b.SetFloor(k,ps.Name=="in the air"?-0.9f:0f); b.Start(sh,ps.Run,ch); Console.WriteLine("ONE "+c+" "+b.Way);
      int f=0; while(!b.Still){ if(f%4==0){ var h=(b.At[B.HipL]+b.At[B.HipR])*0.5f; string P(int i)=>FormattableString.Invariant($"{b.At[i].x,5:0.00} {b.At[i].y,5:0.00} {b.At[i].z,5:0.00}"); Console.WriteLine(FormattableString.Invariant($"ONE {b.Time:0.00} knee {Knee(b,sd),5:0.00} other {Knee(b,1-sd),5:0.00} | hipL {P(0)} hipR {P(1)} knee {P(B.KneeL+sd)} ankle {P(B.AnkleL+sd)} toe {P(B.ToeL+sd)} chest {P(B.Chest)} head {P(B.Head)}")); } b.Step(1/60.0); f++; } } }
}
