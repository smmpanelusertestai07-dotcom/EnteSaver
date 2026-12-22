#!/bin/sh
# The packages of the test world, on the machine (compose.yaml, the service npm): exactly what the
# committed package-lock.json names, each checked against its hash there (npm ci), and no package's
# own script run. They are kept once for each lock file, so a new commit with the same lock file
# starts without a download.
#
#   sh world/npm.sh <folder the packages are kept in>
set -eu
server=$(cd "${0%/*}/.." && pwd)
lock=$(sha256sum "$server/package-lock.json")
kept="${1:?npm.sh: which folder?}/${lock%% *}"
if [ ! -e "$kept/whole" ]; then
	# (a try that was cut short is started over: npm ci empties node_modules first)
	mkdir -p "$kept"
	cp "$server/package.json" "$server/package-lock.json" "$kept/"
	(cd "$kept" && npm ci --ignore-scripts --no-audit --no-fund --no-update-notifier --loglevel=error)
	touch "$kept/whole"
fi
ln -sfn "$kept/node_modules" "$server/node_modules"
touch "$server/packages.ready"
echo "npm: the packages of the lock file are in place"
