#!/bin/sh
# Needs dotnet and mono, and a display (or xvfb-run). Builds the app, then runs the checks against it.
set -e
cd "$(dirname "$0")/.."
dotnet build src -c Release -v q --nologo
T=$(mktemp -d); python3 tests/make_captures.py "$T"
cp src/bin/Release/net48/Mill55.exe "$T/"
mcs -out:"$T/Tests.exe" -r:"$T/Mill55.exe" -r:System.Drawing.dll -r:System.Windows.Forms.dll tests/Tests.cs
X=; [ -n "$DISPLAY" ] || X="xvfb-run -a"
$X mono "$T/Tests.exe" "$T"
