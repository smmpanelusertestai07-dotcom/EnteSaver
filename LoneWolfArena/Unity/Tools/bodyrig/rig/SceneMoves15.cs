using System; using System.Collections.Generic; using System.IO; using System.Linq; using UnityEngine; using WolfArena.Core; using WolfArena.Game; using WolfArena.Core.Rules.Character; using WolfArena.Core.Rules.Motion; using WolfArena.Core.Rules.Combat;
public static partial class Program {
  static void PelvisCheck(string gun){
    foreach(int n in new[]{12,24,36,48,60,120}){var m=new Sim(gun);m.RunTo(1);m.Want=new Vector3(0,0,4.6f);for(int i=0;i<n;i++)m.Step();var t=m.M.Locomotion.Tree;Console.Write(FormattableString.Invariant($"{n} frames: speed {m.M.Locomotion.Speed:0.0000} run weight {t.ClipWeight(CharacterAnimTree.RunFwd):0.000000} time {t.ClipTime(CharacterAnimTree.RunFwd):0.0000}; others:"));for(int c=0;c<CharacterAnimTree.ClipNames.Length;c++)if(t.ClipWeight(c)>1e-5)Console.Write(FormattableString.Invariant($" {CharacterAnimTree.ClipNames[c]} {t.ClipWeight(c):0.00000}"));Console.WriteLine();}
  }
}
