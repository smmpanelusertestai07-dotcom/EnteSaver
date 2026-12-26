A tour that takes pictures of the lobby, WARDROBE and both halls in one run of the Editor, at any graphics level, with the values changed live.
It is no part of the game: copy LookTour.cs.txt and LookTour.asmdef.txt without ".txt" into Assets/ZzCol of a COPY of the project, then run
  LW_COL_PLAN=<plan> LW_LOOK_OUT=<folder> uwrun shot <copy> Lobby <folder>/last.png 1600 720
plan_after.txt: the lobby, WARDROBE, the portraits and the halls at every level, and at its end both halls by daylight (set row1.<field> ...),
with and without the roof's sheets. plan_day.txt: the lobby by day. The words of a plan are in LookTour.cs.txt, method Do.
measure.py: how bright and how colourful the pictures are, with one ruler for all.
