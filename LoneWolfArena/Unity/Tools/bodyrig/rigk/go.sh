#!/bin/bash
# rigk/go.sh <file with one set of numbers a line>: each set tried, a line of answers for each
export PATH=/opt/dotnet:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 SETS=$(realpath "$1")
cd "$(dirname "$0")" && export BODYRIG_GAME=$(cd ../../../.. && pwd) && dotnet bin/rigk.dll
