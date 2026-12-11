WA-QA: THE QA DOWNLOAD LINK (Worker "wa-qa", LoneWolfArena/server/qa/)

A private link for test builds on the QA cloud phones (their installer fetches an address itself),
apart from the players' download site (wa-dl): a Worker, a KV namespace and a secret of its own.
The phones install test APKs from it without the site's token, and a QA link that leaks opens
nothing of the players' site. It is the download site's test slot (dl/src/test.js; ../README.txt
DOWNLOAD SITE, THE TEST LINK) and nothing else:

  https://wa-qa.wolfarena.workers.dev/<TOKEN>/t/<key>/<name>
                 the test build (GET, HEAD) while there is one and its time is not up: the very
                 answers wa-dl gives at that address (the same code: Content-Type
                 application/vnd.android.package-archive, Content-Length, ranges and resumes,
                 ETag, If-Match, If-Range, Cache-Control no-store), from the keys that
                 dl/tools/pack.sh --test writes ("t" and its parts "t:<id>:000", ...)
  anything else  404 "Not found", the same answer for every path and method: no page, no build,
                 no page files, no redirect

  src/index.js       the main module (only the fetch handler)
  src/app.js         the router: the secret first path segment (dl/src/http.js), then t/ alone
  tools/deploy.sh    deploys it (or sets TOKEN) with a config written outside the repository: the
                     namespace id is never in a file here
  test/qa.test.mjs   its tests (npm test in LoneWolfArena/server runs them)

It binds only KV, its own namespace (deploy.sh refuses wa-dl's). No D1: a test download is never
counted. No cron, no route, no variable, no other Worker. Its log lines about the test say "wa-dl:"
(the code is the download site's).

THE SECRETS: TOKEN (the first path segment: 32 to 128 of A-Z a-z 0-9 _ -, never wa-dl's TOKEN) and
the link pack.sh prints (it carries TOKEN and the test's own key). Neither is ever written in the
repository, an issue, a note or a chat; they live in one file outside the repository that only
you can read (umask 077 first), for example:
    WA_QA_TOKEN=<the token>
    WA_QA_KV=<the id of wa-qa's namespace>
    WA_DL_URL=https://wa-qa.wolfarena.workers.dev/<the token>
    CLOUDFLARE_ACCOUNT_ID=<the account id>   (wrangler and pack.sh both read it)
  A new token (43 characters):
    node -e "console.log(require('crypto').randomBytes(32).toString('base64url'))"

SET UP (once)
  1. A KV namespace of its own (e.g. "wa-qa-files": the dashboard's Workers KV, or the API); its
     id is WA_QA_KV.
  2. The file above, then deploy and set the token (piped: never on a command line or on screen):
       cd LoneWolfArena/server
       set -a; . <that file>; set +a
       qa/tools/deploy.sh
       printf '%s' "$WA_QA_TOKEN" | qa/tools/deploy.sh --token
     Until TOKEN is set every path answers 404. A deploy keeps it. A new token (the link leaked):
     the new value in the file, then the printf line again; every old link answers 404 at once.

A TEST LINK (pack.sh --test with wa-qa's namespace: WA_DL_KV="$WA_QA_KV", never wa-dl's)
  cd LoneWolfArena/server
  set -a; . <that file>; set +a
  LINK="$(WA_DL_KV="$WA_QA_KV" dl/tools/pack.sh --test <the APK> [hours])"
    stores the APK (its parts checked) with a new key, for those hours (6 when not given, at most
    48), replacing the test before it; its stdout is the whole link (WA_DL_URL is wa-qa's address
    with its token), taken unseen into LINK, to hand straight to the phones' installer. KV can
    take a minute to show a change: a new link may answer 404 in its first minute.
  WA_DL_KV="$WA_QA_KV" dl/tools/pack.sh --test-clear
    the link ends now (within a minute) and its APK is deleted.

CHECK (nothing here changes anything; only status codes and sizes on screen)
  curl -s -o /dev/null -w '%{http_code} %{size_download}\n' "$LINK"   200 and the APK's size
  curl -s "$LINK" | sha256sum                                          the APK's own SHA-256
  https://wa-qa.wolfarena.workers.dev/ and any other path: 404
