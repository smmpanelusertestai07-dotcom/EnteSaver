THE GAME'S TWO TEXTS FOR ITS PLAYERS

  privacy_en.txt   the PRIVACY POLICY: what the game knows of a player, why, how long, who sees it, how it goes away
  terms_en.txt     the TERMS OF USE
  site/            what only the website says beside them: *_more.txt under the whole text, *_note.txt instead of it
                   while the text is a draft

These two files are the one source. Three places show them, and no hand writes there: server/tools/legal.mjs does.
  the game         Unity/Assets/WolfArena/Scripts/UI/Screens/Login/LegalTexts.cs: on the first page and in SETTINGS, ACCOUNT
  the website      server/site/legal/privacy.txt and terms.txt: /privacy and /terms
  the old link     server/dl/src/legal_texts.js: /privacy and /terms of the download page, as long as that page lives

THE RULES
  True to the code: every sentence says what the game and its servers do now. Whoever changes what is kept, for how long,
  or who sees it, changes the sentence too. A number of a text is a constant of the code, and a test holds the two together.
  Short enough to be read: the policy at most 768 words in 8 parts, the terms at most 500 words in 9 parts.
  Its maker reads a changed text and says yes before players see it.

THE FORM
  The first line is "status: draft" or "status: final <day>", the day from which the text applies. Then parts with one
  empty line between them. A part's first line is its heading, every other line a paragraph. The first part is the title
  and the line with the date, which is the day of the status.
  {NAME} {DOMAIN} {CONTACT} {MATCH_HOST} are filled in from server/site/brand.json. While one of them is not known, its
  sentence is said in other words, or left out (WITHOUT in server/tools/legal.mjs): no page shows a hole.
  {OFFICER} is the name of a person. It stands in no file of this repository, which is public: only in
  server/site/private.json, which git does not take (server/SITE.txt). Every made file keeps the bracket. The website
  puts the name in when it is built, a release of the game when it is built, any other build says "(the name follows with
  the launch)".

A DRAFT is shown in test builds of the game only. The website shows its short notes instead, the old link nothing. A
release of the game and the website in state "live" are not built from a draft: they stop and say so.

TO CHANGE A TEXT, OR TO SAY YES TO IT
  1. the source: the words, the day in its date line, and the status ("status: final 2026-12-27")
  2. cd LoneWolfArena/server && node tools/legal.mjs          (the same with --check only looks, and says what differs)
  3. the tests: node --test test/legal.test.mjs site/test/*.test.mjs dl/test/*.test.mjs, and Unity's LegalTextsTests
  4. one commit; then a new build of the game, the website, and a line in NOTICE (the panel), so that players know
  The game shows the text it was built with: the website must not run ahead of the newest build.
