THE GAME'S TWO TEXTS FOR ITS PLAYERS

  privacy_en.txt   the PRIVACY NOTICE: what the game knows of a player, why, how long, who sees it, how it goes away
  terms_en.txt     the TERMS OF USE

These files are the one source. The game shows the same words (Unity: Login.PrivacySections and TermsSections in
Scripts/UI/Screens/Login/Login.cs, on the first page and under SETTINGS > ACCOUNT), and the download site shows them at
<link>/privacy and <link>/terms (server/dl). A test on each side fails when one word differs.

THE RULES
  True to the code: every line says what the game and its servers do now. Whoever changes what is kept, for how long or who
  sees it changes the line too.
  Short enough to be read: the notice at most 650 words in 8 parts, the Terms at most 350 words, plain English.
  Every number is a constant of the game or of a server, and a test holds it there.
  The maker reads a changed text before players do.

THE FORM
  Parts with one empty line between them. A part's first line is its heading, each other line a paragraph. The first part
  is the title and the line with the date.
  {contact: <words>}   the address to write to: Login.CONTACT, or the words while there is no address yet. A release cannot
                       be built without one (Unity: Scripts/Editor/ReleaseMode.cs).

TO CHANGE A TEXT
  1. the file here, with the new date and what is new in its second line
  2. the same words in Login.cs (the date: TEXTS_DATE), its numbers from the constants
  3. cd LoneWolfArena/server && node dl/tools/legal_texts.mjs     (the site's copy: dl/src/legal_texts.js)
  4. the tests: Unity's LoginTests (EditMode), and node --test dl/test/legal.test.mjs
  5. a new game build, and the download site put online again
