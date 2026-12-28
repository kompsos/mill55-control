#!/bin/sh
# Needs dotnet and mono. Builds the app, then runs the checks against it.
set -e
cd "$(dirname "$0")/.."
dotnet build src -c Release -v q --nologo
T=$(mktemp -d); python3 tests/make_captures.py "$T"
cp src/bin/Release/net48/Mill55.exe "$T/"
mcs -out:"$T/Tests.exe" -r:"$T/Mill55.exe" tests/Tests.cs
mono "$T/Tests.exe" "$T"
