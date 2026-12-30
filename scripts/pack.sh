#!/bin/sh
#
# Plugins for AppleCat
# Copyright (C) 2026 Jeremiah Ticket
#
# This program is free software: you can redistribute it and/or modify it under
# the terms of the GNU General Public License as published by the Free Software
# Foundation, either version 3 of the License, or (at your option) any later
# version.
#
# This program is distributed in the hope that it will be useful, but WITHOUT ANY
# WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A
# PARTICULAR PURPOSE. See the GNU General Public License for more details.
#
# You should have received a copy of the GNU General Public License along with
# this program. If not, see <https://www.gnu.org/licenses/>.
#
# SPDX-License-Identifier: GPL-3.0-or-later
#
# Builds every plugin and puts each in a package of its own, in artifacts/packages.
set -eu
cd "$(dirname "$0")/.."
export MSBUILDDISABLENODEREUSE=1
jobs=${APPLECAT_JOBS:-$(git config --get applecat.jobs || true)}
quiet="${jobs:+-maxcpucount:$jobs} -p:UseSharedCompilation=false -verbosity:quiet -nologo"
# For a release, only the packages that the lock files name, also in the submodules.
[ -z "${CI:-}" ] || quiet="$quiet -p:RestoreLockedMode=true"

rm -rf artifacts
tool=applecat.core/tools/AppleCat.Pack
# shellcheck disable=SC2086 # Several options.
dotnet build $tool --configuration Release $quiet
for plugin in plugins/*/*.csproj; do
    name=$(basename "$plugin" .csproj)
    # One that is built for each system has its libraries in a folder for each.
    if grep -q '<TargetFrameworks>' "$plugin"; then
        kinds='net11.0-windows10.0.17763.0:windows'
        for system in linux macos; do
            ! grep -q "^    \"$system\"" "plugins/$name/package.json" || kinds="net11.0:$system $kinds"
        done
    elif grep -q '<TargetFramework>net11.0-windows' "$plugin"; then kinds='net11.0-windows10.0.17763.0:windows'
    else kinds='net11.0:.'; fi
    built=''
    for kind in $kinds; do
        to="artifacts/plugins/$name/${kind#*:}"
        # Linux and the Mac have the same, so it is built once for both.
        if [ "${built%%:*}" = "${kind%%:*}" ]; then
            cp -R "artifacts/plugins/$name/${built#*:}" "$to"
            continue
        fi
        # shellcheck disable=SC2086
        dotnet publish "$plugin" --configuration Release --framework "${kind%%:*}" --output "$to" -p:DebugType=none $quiet
        built=$kind
    done
    rm -f "artifacts/plugins/$name"/*/package.json
    cp "plugins/$name/package.json" "artifacts/plugins/$name/"
    # The licenses of the libraries it carries.
    [ ! -f "plugins/$name/LICENSES.txt" ] || cp "plugins/$name/LICENSES.txt" "artifacts/plugins/$name/"
    # What AppleCat has already, which is what the tool has too.
    find "artifacts/plugins/$name" -type f ! -name package.json ! -name LICENSES.txt | while read -r file; do
        [ -z "$(find "$tool/bin/Release/net11.0" -name "$(basename "$file")" -print -quit)" ] || rm "$file"
    done
    find "artifacts/plugins/$name" -type f '(' -name Microsoft.Windows.SDK.NET.dll -o -name WinRT.Runtime.dll -o -name 'AppleCat.*.xml' ')' -delete
    find "artifacts/plugins/$name" -type d -empty -delete
done
dotnet run --project $tool --configuration Release --no-build -- artifacts/packages artifacts/plugins/*
rm -r artifacts/plugins
