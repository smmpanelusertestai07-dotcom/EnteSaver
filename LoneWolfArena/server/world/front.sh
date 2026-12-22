#!/bin/sh
# Starts the front with one of the two Caddyfiles of this folder:
#
#   HOST=<the machine's name> GATE=<the secret path part> sh world/front.sh Caddyfile
#   HOST=<the machine's name> sh world/front.sh Caddyfile.match_only
#
# It does not start with a name or a gate of another form: an empty gate would open the API to
# everybody. It never prints either of them.
set -eu
file="${1:?front.sh: which Caddyfile?}"
case "${HOST:-}" in
	'' | *[!a-z0-9.-]* | .* | -* | *. | *..*) echo "front: HOST is not a machine's name (a-z 0-9 . -)" >&2; exit 2 ;;
	*.*) ;;
	*) echo "front: HOST has no dot: not a public name" >&2; exit 2 ;;
esac
if [ "$file" = Caddyfile ]; then
	case "${GATE:-}" in
		'' | *[!a-z0-9]*) echo "front: GATE is not made of a-z 0-9" >&2; exit 2 ;;
	esac
	if [ "${#GATE}" -lt 24 ] || [ "${#GATE}" -gt 40 ]; then
		echo "front: GATE has not 24 to 40 characters" >&2
		exit 2
	fi
fi
exec caddy run --adapter caddyfile --config "${0%/*}/$file"
