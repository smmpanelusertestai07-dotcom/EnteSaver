THE BIG MAP FOR FORTY-EIGHT PEOPLE: ready in the generator, not yet in the game's data (26 December 2026)

make_bay.py holds two blocks that run only when they are asked for. Without them it writes the map of today: 20 landings, 231 places for things.
  python3 make_bay.py <folder> 48         48 landings (0..19 as they were, 28 small ones between them: a pier of planks, a trodden path with
                                          log steps, no board) and 512 places for things (the first 231 keep their numbers)
  python3 make_bay.py <folder> gardens    gardens and goods on the bank beside the twenty stairs; its last form was never looked at, and
                                          with it the light level comes close to its limit
WHAT WAS SEEN AND COUNTED with 48 (the drawing program in view/, not the app): the piers, paths and boards read well from the water; on the
light level at most 47 draws and 75,775 triangles for the map alone from all 48 landings and the walls above them (limit 70 and 90,000); on
high, from eight such places only, at most 85 and 126,606; 30,197 shapes, 4,829 solid ones (less than today's 4,847); every landing lies in the bots' ways and at least
14.5 m from the next; something lies within 25 m of each.
TO BRING IT INTO THE GAME, in this order (M = Unity/Assets/WolfArena/Resources/Art/map/bay):
  1. python3 make_bay.py M 48 ; python3 props/place.py M ; python3 faces.py M      (2 to 8 minutes; props/places.json is written by the first)
  2. node tools/match/bay_map.mjs                                                  (the match server's copy: server/match/src/core/gen/map_bay.js)
  3. WA_WRITE_FROM_UNITY=1 Unity/Tools/dotnet_test.sh "FullyQualifiedName~BayWalks"      (Unity/Goldens/Match/bay_walks.json)
  4. python3 tools/map/bay/wip/tests48.py                                          (the tests learn the new rule; once only, then delete this file)
  5. Unity/Tools/dotnet_test.sh "FullyQualifiedName~Bay" ; in server/match: node --test test/bay_map.test.mjs test/bay_room.test.mjs
     test/bay_load.test.mjs test/bay_water.test.mjs test/bay_line.test.mjs ; in the Editor the classes of Tests/App/Bay
  How many things lie at the places and how many people a match takes is not decided here (Core.Rules/Bay/BayLoot.cs, the match, its server).
NOT TRIED since the helpers were moved here (their paths were made relative): hang.py, cmp48.py, lviews.py, tests48.py, view/view.sh.
HELPERS: view/view.sh pictures of the map in seconds without the Editor; lviews.py cameras for every landing; sheet.py several pictures on one;
cmp48.py what of the old order stayed; hang.py what hangs over nothing (bulbs on wires, floats and lotus on the water are right as they are).
