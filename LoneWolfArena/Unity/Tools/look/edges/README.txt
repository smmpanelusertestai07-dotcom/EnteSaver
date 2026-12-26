CLEANER EDGES, NOT SWITCHED ON: cleaner_edges.patch (git apply from the repository's root; made on 25 December, applies to 7070055f)
What it does: LOW draws its hall with up to 600 lines in place of 540 (share 0.84 in place of 0.7), MEDIUM smooths edges with two samples.
Only after a measurement on a cheap phone: LOW under 12 ms a picture, MEDIUM at most 1 ms more than now. Then these tests: PerfGovernorTests,
PictureBudgetTests, PhoneSamplesTests, GlowPassTests, ShaderWarmupTests (edit mode), MatchSetupTests, LobbySceneTests (play mode).
