using System; using NUnit.Framework; using NUnit.Framework.Constraints;
namespace UnityEngine.TestTools.Constraints {
  public static class ConstraintExtensions { public static Constraint AllocatingGCMemory(this ConstraintExpression chain){ var c=new AllocC(); chain.Append(c); return c; } }
  public sealed class AllocC : Constraint { public AllocC(){Description="allocates memory";} public override ConstraintResult ApplyTo<T>(T actual){ long n=0; if((object)actual is TestDelegate d){ long o=WolfArena.Game.CharacterModel.OwnBytes,a=GC.GetAllocatedBytesForCurrentThread(); d(); n=GC.GetAllocatedBytesForCurrentThread()-a-(WolfArena.Game.CharacterModel.OwnBytes-o); } return new ConstraintResult(this,n+" bytes",n>0); } }
}
