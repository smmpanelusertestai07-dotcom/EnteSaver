HelpRounds.cs.txt   a measurement, not a test: rounds of 4 against 4 with bots, by script, in both halls: how often is the knocked player helped up
        by a bot of the team, and why not. Copy it without ".txt" to Assets/WolfArena/Tests/App/Arena, run it in PLAY mode
        (Tools/uwarm.py test <folder> playmode WolfArena.App.Tests.ZzHelpRounds), read the lines "WolfArena test: HELP" in the Editor's log,
        and take it out again. The goal is one knock of four or more; the numbers to turn stand in Core.Rules/BotRules.cs (HUMAN_SEEK_M,
        HUMAN_QUIET_S, HELP_LEFT_S and their neighbours). Not run yet.
