#!/usr/bin/env bash
# The health check of the containers without wget (compose.yaml): whether the program inside answers
#   bash world/alive.sh <port> <path> <status>
# with that status, asked on 127.0.0.1. (Bash's own socket: no Node process started for each look.)
set -eu
exec 3<>"/dev/tcp/127.0.0.1/$1"
printf 'GET %s HTTP/1.0\r\nHost: localhost\r\n\r\n' "$2" >&3
IFS= read -r -t 4 line <&3
[[ $line == HTTP/1.?" $3 "* ]]
