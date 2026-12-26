THE POSE RIG: the tests of a fighter's body without the Editor

rig/    a stand-in for the few engine types the body's code uses (UnityStub.cs, written from the engine's public documentation), the
        Animator's part done by hand (ModelRig.cs), a reader for the models (Glb.cs), the rest (Program.cs, EmoteStub.cs).
tests/  a dotnet project over the app's own files: CharacterModel.*.cs, Core, Core.Rules and the edit-mode tests PoseChangesTests,
        GunHoldTests, GunClearOfBodyTests, WeightTests, FallTests, ReloadTests, JumpTests, BodyFrameTests and the Character tests.

HOW   cd LoneWolfArena/Unity/Tools/pose_rig/tests
      VERB=normal ./run.sh 'FullyQualifiedName~PoseChangesTests' [the folder of another checkout] > out.txt ; ./sum.sh < out.txt
      python3 -I wall_sweep.py ; ./run.sh 'Name~EveryGun'          (every gun before a wall at every angle)
      Needs dotnet 8 with the test packages. The last line of a run is "end". About 25 s on a free machine.
HOW TRUE   On 26 December it gave the Editor's numbers of the gun before a wall to 0.1 mm. The Editor's run stays the proof; the rig
      is for finding and measuring. What it has no part for (the Animator's own blending of a new clip, a new engine type) has to be
      added by hand in ModelRig.cs and UnityStub.cs. Physics there knows boxes and floors, turned any way, and nothing else.
THE SWEEP OF 26 DECEMBER (wall_sweep.py)   Twelve guns were swept just before the last change of CharacterModel.Wall.cs (ToHisArm): 0 of 2,880
      places bad. The longest one, weapon_sniper, had 11 bad places of 240 before that change and 0 after it. All thirteen in one go after
      it: not run yet. Sweep them all after any change there.
