// the pose rig: the parts of CharacterModel that need the engine's Animator, done by hand (the tree's weights and times are the app's own)
using System; using System.Collections.Generic; using UnityEngine; using WolfArena.Core; using WolfArena.Core.Rules.Character; using MotionStance=WolfArena.Core.Rules.Motion.Stance;
namespace WolfArena.Game {
  public sealed partial class CharacterModel : MonoBehaviour {
    public readonly CharacterLocomotion Locomotion=new CharacterLocomotion(); public readonly CharacterClips Playback=new CharacterClips();
    public string Bundle="default"; public bool Visible=true; Transform rootScene; public Transform RootScene=>rootScene; Animator animator;
        public float ShouldersIn=>0f; void PagePose(){}
    readonly Dictionary<string,Transform> bones=new Dictionary<string,Transform>(StringComparer.Ordinal); Transform footL,footR,ballL,ballR; Quaternion ballLRest,ballRRest; object bodyLook=null; void FitBody(float d){}
    static readonly int[] FlippedToes={CharacterAnimTree.Idle,CharacterAnimTree.RunFwd,CharacterAnimTree.RunBack,CharacterAnimTree.RunLeft,CharacterAnimTree.RunRight,CharacterAnimTree.CrouchIdle,CharacterAnimTree.CrouchMove};
#if BEFORE
    bool GunShownNow(double now)=>Locomotion.GunShown(now);
    static string Pl(int c)=>CharacterAnimTree.ClipNames[c];
#else
#if S13
    bool GunShownNow(double now)=>Locomotion.GunShown(now);
#else
    bool GunShownNow(double now)=>Locomotion.GunShown();
#endif
    static string Pl(int c)=>CharacterAnimTree.Played(c);
    public static bool DetailEnabled=true; static Vector3 eyeAt; static bool OpenEye()=>false;
#endif
    const double EndGap=1e-4; 
#if RIGT
    internal static double Now()=>FighterBase.Clock(); public static double Clock;
    public static CharacterModel Create(Transform at,string bundle){Program.Ready();return Make(at,Program.Body.root);} public void ReleaseGraph(){}
#else
    public static double Clock; internal static double Now()=>Clock;
#endif
     public static Dictionary<string,Clip> AllClips; public Transform Bone(string n)=>bones.TryGetValue(n,out var t)?t:null; public static Clip Clip(string n)=>AllClips.TryGetValue(n,out var c)?c:null;
    static Material CharacterMaterial(Material s,string m)=>s; public static void OwnMaterials(Renderer r){}
    public event Action Posed; public Transform[] skel; public string[] skelNames; Vector3[] restP; Quaternion[] restR;
    public static CharacterModel Make(Transform parent,GameObject src){var go=new GameObject("Model");go.transform.SetParent(parent,false);var m=go.AddComponent<CharacterModel>();m.Build(src);return m;}
    void Build(GameObject src){var inst=Instantiate(src,transform,false);rootScene=inst.transform;foreach(var t in inst.GetComponentsInChildren<Transform>(true))if(!bones.ContainsKey(t.name))bones.Add(t.name,t);
      footL=Bone("foot_l");footR=Bone("foot_r");ballL=Bone("ball_l");ballR=Bone("ball_r");ballLRest=ballL.localRotation;ballRRest=ballR.localRotation;
      skelNames=Program.JointNames;skel=new Transform[skelNames.Length];restP=new Vector3[skel.Length];restR=new Quaternion[skel.Length];for(int i=0;i<skel.Length;i++){skel[i]=Bone(skelNames[i]);restP[i]=skel[i].localPosition;restR[i]=skel[i].localRotation;}
      MapRoles();SetupHands();
      for(int c=0;c<CharacterAnimTree.ClipCount;c++){var k=Clip(Pl(c))??Clip("idle");Locomotion.Tree.SetClipLength(c,k.length);}
      for(int c=0;c<CharacterClips.ClipCount;c++){var k=Clip(CharacterClips.ClipNames[c]);Playback.SetHas(c,k!=null);if(k!=null)Playback.SetClipLength(c,k.length);}
      RigBuilt(); Locomotion.Setup(Now());
      masks=new bool[CharacterAnimTree.LayerCount][];for(int l=1;l<masks.Length;l++){var on=new HashSet<string>(CharacterAnimTree.LayerBones(l));masks[l]=new bool[skel.Length];for(int i=0;i<skel.Length;i++)masks[l][i]=on.Contains(skelNames[i]);}
      pp=new Vector3[skel.Length];pr=new Quaternion[skel.Length];lp=new Vector3[skel.Length];lr=new Quaternion[skel.Length]; }
    public Vector3 RigPos(int r)=>poseRot==null?Vector3.zero:rootScene.position+rootScene.rotation*posePos[r]; public Quaternion RigRot(int r)=>rootScene.rotation*poseRot[r]; public Vector3 RigNow(int r)=>roleBone[r].position; public Quaternion RigNowRot(int r)=>roleBone[r].rotation;
    partial void RigBuilt(); bool[][] masks; Vector3[] pp,lp; Quaternion[] pr,lr;
#if BEFORE
    public void Tick(GVec2 v,MotionStance stance,bool onFloor,bool sprint,bool aiming,double delta){double now=Now();if(Locomotion.TakeDueEquip(now,out string due))EquipWeapon(due);Locomotion.Sprint=sprint;Locomotion.Aiming=aiming;Locomotion.StridePhase=StridePhase();Locomotion.UpdateLocomotion(v,stance,onFloor,delta,now,GodotYaw());if(!Locomotion.Dead&&weapon!=null&&Locomotion.HasWeapon)weaponShown=GunShownNow(now);}
#endif
    public void OnJump()=>Locomotion.OnJump(); 
#if BEFORE || S13
    public void OnFire()=>Locomotion.OnFire(Now());
#else
    public void OnFire(){Locomotion.OnFire(firedAt=Now());wallWait=0;StartKick();TellShot(false);}
#endif
 public void RaiseGun()=>Locomotion.RaiseGun(Now());
#if BEFORE
    double StridePhase(){float d=Vector3.Dot(footL.position-footR.position,transform.forward);return Math.Min(Math.Max(0.5+d/1.1,0.0),1.0);} double GodotYaw()=>-transform.eulerAngles.y*Mathf.Deg2Rad;
#else
    double GodotYaw()=>-transform.eulerAngles.y*Mathf.Deg2Rad;
#endif
    void Mix(IEnumerable<(Clip c,double t,float w)> list,Vector3[] op,Quaternion[] oq){int n=skel.Length;for(int i=0;i<n;i++){op[i]=Vector3.zero;oq[i]=new Quaternion(0,0,0,0);}float sum=0;foreach(var (c,t,w) in list){if(w<=0)continue;sum+=w;for(int i=0;i<n;i++){c.Sample(i,(float)t,restP[i],restR[i],out var p,out var q);op[i]+=p*w;if(Quaternion.Dot(oq[i],q)<0)q=new Quaternion(-q.x,-q.y,-q.z,-q.w);oq[i]=new Quaternion(oq[i].x+q.x*w,oq[i].y+q.y*w,oq[i].z+q.z*w,oq[i].w+q.w*w);}}
      if(sum<=0){for(int i=0;i<n;i++){op[i]=restP[i];oq[i]=restR[i];}return;}for(int i=0;i<n;i++){op[i]=op[i]/sum;oq[i]=oq[i].normalized;}}
    readonly List<(Clip,double,float)> buf=new List<(Clip,double,float)>();

#if BEFORE
    static int CarryTime(int c)=>c;
#else
    static int CarryTime(int c)=>c;
#endif
    public static long OwnBytes; public void EvaluateGraph(){} public void Animate(float delta){long own0=System.GC.GetAllocatedBytesForCurrentThread();
#if !BEFORE
      skeletonDelta+=delta;
#endif
      var tree=Locomotion.Tree;if(Locomotion.TreeActive)tree.Process(delta);
      for(int l=0;l<CharacterAnimTree.LayerCount;l++){float lw=l==0?1:RigLayer.Weight(tree,l);
#if !BEFORE
      if(l==CharacterAnimTree.LayerCarry&&tree.ClipWeight(CharacterAnimTree.Idle)>0.9999f)lw=0;
#endif
      if(lw<=0)continue;buf.Clear();for(int c=0;c<CharacterAnimTree.ClipCount;c++)if(CharacterAnimTree.ClipLayer[c]==l&&tree.ClipWeight(c)>0)buf.Add((Clip(Pl(c))??Clip("idle"),tree.ClipTime(CarryTime(c)),tree.ClipWeight(c)));
        if(l==0)Mix(buf,pp,pr);else{Mix(buf,lp,lr);for(int i=0;i<skel.Length;i++)if(masks[l][i]){pp[i]=Vector3.Lerp(pp[i],lp[i],lw);pr[i]=Quaternion.Slerp(pr[i],lr[i],lw);}}}
      Playback.Process(delta);if(Playback.Enabled){buf.Clear();for(int c=0;c<CharacterClips.ClipCount;c++)if(Playback.Weight(c)>0)buf.Add((Clip(CharacterClips.ClipNames[c]),Playback.Time(c),Playback.Weight(c)));Mix(buf,pp,pr);}
      for(int i=0;i<skel.Length;i++)skel[i].SetLocalPositionAndRotation(pp[i],pr[i]);OwnBytes+=System.GC.GetAllocatedBytesForCurrentThread()-own0;}
    public void FixToes(){float share=0;if(Playback.Enabled)share=Playback.Weight(CharacterClips.Death)+Playback.Weight(CharacterClips.Victory)+Playback.Weight(CharacterClips.LobbyIdle)+Playback.Weight(CharacterClips.Idle);else foreach(int c in FlippedToes)share+=Locomotion.Tree.ClipWeight(c);if(share<=0)return;share=Math.Min(share,1);FlipToe(ballL,ballLRest,share);FlipToe(ballR,ballRRest,share);}
    static void FlipToe(Transform ball,Quaternion rest,float share){Quaternion q=ball.localRotation;Quaternion d=Quaternion.Inverse(rest)*q;Quaternion f=rest*new Quaternion(-d.x,d.y,d.z,d.w);ball.localRotation=share>=1?f:Quaternion.Slerp(q,f,share);} 
  }
}

static class RigLayer { public static float Weight(WolfArena.Core.Rules.Character.CharacterAnimTree t,int l)=>
#if BEFORE
  t.LayerWeight(l);
#else
  l==WolfArena.Core.Rules.Character.CharacterAnimTree.LayerReload?0f:t.LayerWeight(l);
#endif
}
