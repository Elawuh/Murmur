#!/bin/sh
# Builds the plugin and runs its windows outside the game. Usage: window-tests.sh <picture folder> [chat|stream|typing|panels|docking|overview]
cd "$(dirname "$0")"
for p in Murmur Murmur.WindowTests; do
  out=$(dotnet build $p -v q 2>&1 | grep -E ' error ' | sed 's/\[.*//' | sort -u)
  [ -n "$out" ] && { echo "$out"; exit 1; }
done
exec ./Murmur.WindowTests/bin/Debug/net10.0-windows7.0/Murmur.WindowTests.exe "$@"
