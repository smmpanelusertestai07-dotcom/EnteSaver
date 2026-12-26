#if !BEFORE
using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Reflection; using UnityEngine; using WolfArena.Core; using WolfArena.Game; using WolfArena.Core.Rules.Character; using WolfArena.Core.Rules.Motion; using WolfArena.Core.Rules.Combat;
public static partial class Program {
  // the drawn body as simple shapes on its bones: sections of the trunk by height (bind pose), an egg for the head, tapered capsules for the legs
  static readonly float[,] Trunk={ // y, half width, back, front, exponent
    {.88f,.085f,-.116f,.110f,2.5f},{.92f,.135f,-.122f,.135f,3f},{.96f,.165f,-.115f,.145f,3.5f},{1.02f,.168f,-.097f,.144f,4f},{1.10f,.158f,-.081f,.138f,4f},{1.18f,.157f,-.078f,.137f,4f},{1.26f,.172f,-.085f,.141f,4f},{1.34f,.180f,-.090f,.142f,4f},{1.40f,.195f,-.088f,.118f,3.5f},{1.46f,.190f,-.070f,.092f,3f},{1.51f,.105f,-.045f,.070f,2.5f},{1.54f,.055f,-.030f,.045f,2f}};
  static int[] trunkBone={-1,-1,-1,-1};static Vector3[] bindPos;static Quaternion[] bindRot;
  static void BindInit(){if(bindPos!=null)return;int nj=JointNames.Length;bindPos=new Vector3[nj];bindRot=new Quaternion[nj];for(int i=0;i<nj;i++){var m=Body.inv[i];var t=m.Mul(Vector3.zero);var ex=m.Mul(new Vector3(1,0,0))-t;var ey=m.Mul(new Vector3(0,1,0))-t;var ez=m.Mul(new Vector3(0,0,1))-t;bindPos[i]=new Vector3(-Vector3.Dot(ex,t),-Vector3.Dot(ey,t),-Vector3.Dot(ez,t));bindRot[i]=Quaternion.Inverse(Quaternion.LookRotation(ez,ey));}
    trunkBone=new[]{"pelvis","spine_01","spine_02","spine_03"}.Select(n=>Array.IndexOf(JointNames,n)).ToArray();}
  sealed class Shape { Vector3[] bp;Quaternion[] br;public Vector3 lo,hi;
    public Shape(Sim s){BindInit();int nj=JointNames.Length;bp=new Vector3[nj];br=new Quaternion[nj];for(int i=0;i<nj;i++)s.M.skel[i].GetPositionAndRotation(out bp[i],out br[i]);lo=new Vector3(9e9f,9e9f,9e9f);hi=-lo;foreach(var n in new[]{"pelvis","spine_03","head","thigh_l","thigh_r","calf_l","calf_r","foot_l","foot_r","upperarm_l","upperarm_r"}){var v=bp[Array.IndexOf(JointNames,n)];lo=new Vector3(Math.Min(lo.x,v.x),Math.Min(lo.y,v.y),Math.Min(lo.z,v.z));hi=new Vector3(Math.Max(hi.x,v.x),Math.Max(hi.y,v.y),Math.Max(hi.z,v.z));}lo-=new Vector3(.25f,.25f,.25f);hi+=new Vector3(.25f,.28f,.25f);}
    static readonly float[] Bottom={-9f,1.060f,1.123f,1.185f},Top={1.060f,1.123f,1.185f,9f};
    static int J(string n)=>Array.IndexOf(JointNames,n);static readonly int H=J("head"),TL=J("thigh_l"),TR=J("thigh_r"),CL=J("calf_l"),CR=J("calf_r"),FL=J("foot_l"),FR=J("foot_r"),UL=J("upperarm_l"),UR=J("upperarm_r"),LL=J("lowerarm_l"),LR=J("lowerarm_r");
    Vector3 Bind(int b,Vector3 p)=>bindPos[b]+bindRot[b]*(Quaternion.Inverse(br[b])*(p-bp[b]));
    static float Sec(float x,float z,float a,float back,float front,float n){float c=(back+front)/2,h=(front-back)/2;float r=(float)Math.Pow(Math.Pow(Math.Abs(x)/a,n)+Math.Pow(Math.Abs(z-c)/h,n),1/n);return (1-r)*Math.Min(a,h);}
    public float TrunkDeep(Vector3 p){float best=-.2f;for(int i=0;i<4;i++){int b=trunkBone[i];var q=Bind(b,p);if(q.y<Bottom[i]||q.y>=Top[i])continue;int n=Trunk.GetLength(0);if(q.y<=Trunk[0,0]||q.y>=Trunk[n-1,0])continue;int k=0;while(k<n-2&&q.y>=Trunk[k+1,0])k++;float f=(q.y-Trunk[k,0])/(Trunk[k+1,0]-Trunk[k,0]);float L(int c)=>Trunk[k,c]+(Trunk[k+1,c]-Trunk[k,c])*f;best=Math.Max(best,Sec(q.x,q.z,L(1),L(2),L(3),L(4)));}return best;}
    public float HeadDeep(Vector3 p){var q=Bind(H,p);float x=q.x/.088f,y=(q.y-1.69f)/.135f,z=(q.z-.055f)/.108f;return (1-(float)Math.Sqrt(x*x+y*y+z*z))*.088f;}
    static float Cap(Vector3 p,Vector3 a,Vector3 b,float ra,float rb){var d=b-a;float t=Mathf.Clamp01(Vector3.Dot(p-a,d)/Vector3.Dot(d,d));return ra+(rb-ra)*t-(p-(a+d*t)).magnitude;}
    public float LegDeep(Vector3 p){float r=-.2f;for(int s=0;s<2;s++){int t=s==0?TL:TR,c=s==0?CL:CR,f=s==0?FL:FR;Vector3 ah=br[t]*(Quaternion.Inverse(bindRot[t])*new Vector3(0,0,.018f));r=Math.Max(r,Cap(p,bp[t]+ah,bp[c]+ah*.6f,.090f,.066f));r=Math.Max(r,Cap(p,bp[c],bp[f],.060f,.042f));}return r;}
    public float ArmDeep(Vector3 p)=>Math.Max(Cap(p,bp[UL],bp[LL],.058f,.045f),Cap(p,bp[UR],bp[LR],.058f,.045f));
    public float Deep(int part,Vector3 p)=>part switch{0=>TrunkDeep(p),1=>HeadDeep(p),2=>LegDeep(p),_=>ArmDeep(p)}; }
  // how the simple shapes fit the drawn mesh: the mesh's vertices' depth in them (0 = on the surface)
  static void ShapeCheck(string gun){foreach(var (n,setup) in new (string,Action<Sim>)[]{("stand",m=>{}),("run",m=>m.Want=new Vector3(0,0,4.6f)),("crouch",m=>m.St=Stance.Crouch),("right",m=>m.Want=new Vector3(4.6f,0,0)),("prone",m=>m.St=Stance.Prone)}){var m=new Sim(gun);setup(m);m.RunTo(2);var f=Posed(m);var sh=new Shape(m);for(int part=0;part<3;part++){var l=new List<float>();for(int i=0;i<f.count;i++)if(f.part[i]==part)l.Add(sh.Deep(part,f.v[i]));l.Sort();Console.WriteLine(FormattableString.Invariant($"{n,-8}{Parts[part],-7} vertices' depth cm: 5% {l[l.Count/20]*100:0.0} 25% {l[l.Count/4]*100:0.0} median {l[l.Count/2]*100:0.0} 75% {l[l.Count*3/4]*100:0.0} 95% {l[l.Count*19/20]*100:0.0}"));}}}
}

#endif
