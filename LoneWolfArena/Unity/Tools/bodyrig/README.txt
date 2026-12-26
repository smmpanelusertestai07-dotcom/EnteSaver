THE BODY RIG: the fighter's model moved and measured without the Editor, on a small stand-in for the engine (rig/UnityStub.cs:
transforms, quaternions, clips, written by hand; nothing of the engine's own). Needs dotnet 8 and python3 (Pillow for sheet.py).

rigt/run.sh '<filter>'   the model's own editor tests (WeightTests, GunHoldTests, GunClearOfBodyTests, PoseChangesTests, FallTests, JumpTests,
                         ReloadTests, BodyFrameTests) in minutes: VERB=normal ./run.sh 'FullyQualifiedName~WeightTests'. The Editor's word counts.
rigk/mk.sh, rigk/go.sh   a sweep of numbers: mk.sh once after a change of the code, then go.sh sets.txt: a line of answers for each set
                         (the trunk's lean and when, the hips, how far the head is off its zone); TABLE=1 prints every picture.
strips.sh, sheet.py      strips of pictures before and after: BEFORE=<commit> ./strips.sh "mvdive:ar mvpace:ar", then
                         python3 sheet.py out strip.jpg 0.9 mvdive mvpace
The clips' own numbers and the skin come from Resources/Art/character. What the stand-in cannot show: light, shaders, physics.
