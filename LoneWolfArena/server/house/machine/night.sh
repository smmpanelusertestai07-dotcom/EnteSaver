#!/bin/bash
# EVERY FIVE MINUTES BETWEEN 03:50 AND 05:30 IN INDIA (house/HOUSE.txt): the machine starts again when an update asks for
# it and no match runs. When one runs, five minutes later; and when one always runs, the next night.
. "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
[ -e "$R/run/reboot-required" ] || exit 0
case $(date -u +%H) in 22 | 23) ;; *) exit 0 ;; esac # (a timer that comes late does not do it by day)
[ -z "$(val HOURS)" ] || exit 0 # (a machine with a clock of its own goes off by it, and a restart would wind it up again)
exec 9>"$R/run/house.lock"
flock -n 9 || exit 0 # (not while something is changed here)
quiet || exit 0
step 'a restart for an update'
systemctl reboot
