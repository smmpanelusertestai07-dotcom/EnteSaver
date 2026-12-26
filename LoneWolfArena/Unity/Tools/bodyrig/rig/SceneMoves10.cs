using System; using System.Collections.Generic; using System.IO; using System.Linq; using UnityEngine; using WolfArena.Core; using WolfArena.Game; using WolfArena.Core.Rules.Character; using WolfArena.Core.Rules.Motion;
public static partial class Program {
  // falls: fall-<from>-<state>: from f(ront) b(ack) l(eft) r(ight) fl.. n(one); state stand run runb runr crouch prone sprint air aim; wall: a wall 0.6 m behind
  // fallnum-<from>-<state>: the numbers of it
  static partial void SceneMoves10(string kind,string nm,string gun,Sim s,string[] views){
#if !BEFORE
 if(kind=="through"){Through(gun);return;} if(kind=="optlow"){OptLow();return;} if(kind=="shapecheck"){ShapeCheck(gun);return;} if(kind=="sections"){Sections();return;} if(kind=="optback"){OptBack();return;} if(kind=="optthrow"){OptThrow();return;} if(kind=="optaim"){OptAim();return;} if(kind=="pelvis"){PelvisCheck(gun);return;} if(kind=="shoulders"){Shoulders(gun);return;} if(kind=="legph"){LegPhases(gun);return;} if(kind=="legtr"){LegTrace(gun);return;} if(kind=="heads"){HeadStart(gun);return;} if(kind=="falltest"){FallTest();return;} if(kind=="falloff"){FallOff();return;} if(!kind.StartsWith("fall")){Console.WriteLine("unknown scene "+kind);return;}
#endif
#if !BEFORE
    if(kind=="fallstat"){FallStat();return;} if(kind=="fallwall"){FallWall();return;} if(kind=="legph"){LegPhases(gun);return;}
#endif
    var W=Environment.GetEnvironmentVariable("VIEWS")?.Split(',')??new[]{"side","front"}; int N=int.Parse(Environment.GetEnvironmentVariable("N")??"12"); int E=int.Parse(Environment.GetEnvironmentVariable("EVERY")??"5");
    var p=kind.Split('-'); if(p.Length>3)Seed=int.Parse(p[3]); else Seed=0; Fell(s,p[1],p[2]);
    if(p[0]=="fallend"){ // the lying shape, from above and from two sides
      s.RunTo(s.T+1.5);var sn=s.Snap();Vector3 c=(s.M.RigNow(0)+s.M.RigNow(3))*0.5f;c.y=0.15f;int j=0;foreach(var (dir,up) in new[]{(new Vector3(0,1,0.001f),"top"),(new Vector3(.8f,.45f,.5f).normalized,"a"),(new Vector3(-.7f,.4f,-.7f).normalized,"b")}){var R=new Raster(600,600);ViewAt(R,sn,c,dir,3.3f);R.Save($"{Out}/{nm}~{V}~{up}~00.ppm");j++;}Physics.Walls.Clear();return;}
    if(p[0]=="fallpose"){
#if !BEFORE
      Console.WriteLine($"// {p[2]}\n"+string.Join(" ",Enumerable.Range(0,18).Select(i=>{var a=s.M.Fall.At[i];return $"{a.x:0.000}f, {a.y:0.000}f, {a.z:0.000}f,";})));
#endif
      Physics.Walls.Clear();return;}
    if(p[0]=="fallnum"){Numbers(s,kind);Physics.Walls.Clear();return;}
    for(int k=0;k<N;k++){s.RunTo(s.T+(k==0?1:E)/60.0-1e-7);var snap=s.Snap();Vector3 at=s.M.RigNow(0);at.y=0;foreach(var v in W){int w=360,h=300;var R=new Raster(w*2,h*2);View.Draw(R,snap,at,s.AimYaw,v,3.9f,36,0.72f);R.Save($"{Out}/{nm}~{V}~{v}~{k:D2}.ppm");}}
    Physics.Walls.Clear(); }
  static int Seed;
  static void ViewAt(Raster R,List<(Vector3[] v,int[] t,Color c)> snap,Vector3 at,Vector3 dir,float dist){R.Begin(at+dir*dist,at,36,new Color(.80f,.84f,.86f));float x0=(float)Math.Floor(at.x)-3,z0=(float)Math.Floor(at.z)-3;var g1=new Color(.62f,.66f,.62f);var g2=new Color(.70f,.73f,.69f);
    for(int i=0;i<24;i++)for(int j=0;j<24;j++){float x=x0+i*.25f,z=z0+j*.25f;var c=((i+j)&1)==0?g1:g2;var a=new Vector3(x,0,z);var b=new Vector3(x+.25f,0,z);var d=new Vector3(x+.25f,0,z+.25f);var e=new Vector3(x,0,z+.25f);R.Tri(a,e,d,c);R.Tri(a,d,b,c);}
    foreach(var (v,t,c2) in snap)for(int i=0;i<t.Length;i+=3)R.Tri(v[t[i]],v[t[i+1]],v[t[i+2]],c2);}
  static void Fell(Sim s,string from,string state,double chance=-1,Action before=null){ s.NoTurn=true;
    switch(state){case "run":s.Want=new Vector3(0,0,4.6f);break;case "sprint":s.Want=new Vector3(0,0,5.5f);s.Sprint=true;break;case "runb":s.Want=new Vector3(0,0,-4.6f);break;case "runr":s.Want=new Vector3(4.6f,0,0);break;case "crouch":s.St=Stance.Crouch;break;case "prone":s.St=Stance.Prone;break;case "aim":s.Ads=true;break;case "wall":Physics.Walls.Add((new Vector3(0,0,-0.6f),new Vector3(0,0,1)));break;case "wallf":Physics.Walls.Add((new Vector3(0,0,0.7f),new Vector3(0,0,-1)));break;case "corner":Physics.Walls.Add((new Vector3(0,0,-0.6f),new Vector3(0,0,1)));Physics.Walls.Add((new Vector3(0.6f,0,0),new Vector3(-1,0,0)));break;}
    s.RunTo(2.3+Seed*0.137); if(state=="air"){s.Jump();for(int i=0;i<14;i++)s.Step();}
    Vector3 d=from switch{"f"=>new Vector3(0,0,-1),"b"=>new Vector3(0,0,1),"l"=>new Vector3(1,0,0),"r"=>new Vector3(-1,0,0),"fl"=>new Vector3(.7f,0,-.7f),"fr"=>new Vector3(-.7f,0,-.7f),"bl"=>new Vector3(.7f,0,.7f),_=>Vector3.zero};
    if(d!=Vector3.zero){var o=new GameObject("shooter");o.transform.localPosition=s.Root.transform.position-d*10;var m=CharacterModel.Make(o.transform,Body.root);m.SetAim(0,d);m.OnFire();}
    s.Want=Vector3.zero;s.Vel=Vector3.zero;
#if !BEFORE
    s.M.FallChance=chance>=0?chance:(Seed*0.61803398875+0.2)%1.0;before?.Invoke();
#endif
    s.M.PlayDeath(); }
  static readonly string[] JN={"hipL","hipR","waist","chest","shL","shR","neck","head","elL","elR","haL","haR","knL","knR","anL","anR","toL","toR"};
  static void Numbers(Sim s,string kind){
#if !BEFORE
    var f=s.M.Fall;Console.WriteLine($"{kind} way {f.Way}");string[] cols=(Environment.GetEnvironmentVariable("COLS")??"hipL,hipR,neck,head,knL,anL,haL,haR").Split(',');Console.WriteLine("  t     "+string.Join("",cols.Select(c=>c.PadRight(20))));
    for(int k=0;k<=60&&!f.Still;k++){ if(k%int.Parse(Environment.GetEnvironmentVariable("EACH")??"6")==0)Console.WriteLine($" {f.Time:0.00}  "+string.Join("",cols.Select(c=>{var a=f.At[Array.IndexOf(JN,c)];return $"{a.x,5:0.00} {a.y,5:0.00} {a.z,5:0.00}   ";}))); s.Step(); }
    Console.WriteLine($" still at {f.Time:0.00}");
#endif
  }
}
