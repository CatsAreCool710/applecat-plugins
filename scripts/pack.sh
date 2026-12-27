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

rm -rf artifacts
tool=applecat.core/tools/AppleCat.Pack
# shellcheck disable=SC2086 # Several options.
dotnet build $tool --configuration Release $quiet
for plugin in plugins/*/*.csproj; do
    name=$(basename "$plugin" .csproj)
    # shellcheck disable=SC2086
    dotnet publish "$plugin" --configuration Release --output "artifacts/plugins/$name" -p:DebugType=none $quiet
    # What AppleCat has already, which is what the tool has too.
    find "artifacts/plugins/$name" -type f -name '*.dll' | while read -r file; do
        [ ! -e "$tool/bin/Release/net11.0/$(basename "$file")" ] || rm "$file"
    done
    rm -f "artifacts/plugins/$name/Microsoft.Windows.SDK.NET.dll" "artifacts/plugins/$name/WinRT.Runtime.dll"
done
dotnet run --project $tool --configuration Release --no-build -- artifacts/packages artifacts/plugins/*
rm -r artifacts/plugins
