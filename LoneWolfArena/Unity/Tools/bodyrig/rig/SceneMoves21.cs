using System; using System.Linq; using UnityEngine; using WolfArena.Core; using WolfArena.Game; using WolfArena.Core.Rules.Character; using WolfArena.Core.Rules.Motion;
public static partial class Program {
  static void ClipsNow(string gun){ foreach(var (n,v,sp,ads) in new[]{("stand",Vector3.zero,false,false),("run",new Vector3(0,0,4.6f),false,false),("sprint",new Vector3(0,0,5.5f),true,false),("aim",Vector3.zero,false,true)}){ var m=new Sim(gun); m.Want=v; m.Sprint=sp; m.Ads=ads; m.RunTo(3); var t=m.M.Locomotion.Tree;
      Console.WriteLine($"{n}: "+string.Join(", ",Enumerable.Range(0,CharacterAnimTree.ClipCount).Where(c=>t.ClipWeight(c)>0).Select(c=>$"{CharacterAnimTree.ClipNames[c]}(layer {CharacterAnimTree.ClipLayer[c]}) {t.ClipWeight(c):0.00}"))+"  layers "+string.Join(" ",Enumerable.Range(1,CharacterAnimTree.LayerCount-1).Select(l=>t.LayerWeight(l).ToString("0.00")))); } }
}
