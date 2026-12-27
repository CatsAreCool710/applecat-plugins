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
quiet="-maxcpucount:4 -p:UseSharedCompilation=false -verbosity:quiet -nologo"

rm -rf artifacts/plugins artifacts/packages artifacts/pack
# shellcheck disable=SC2086 # Several options.
dotnet publish applecat.core/tools/AppleCat.Pack --configuration Release --output artifacts/pack $quiet
for plugin in plugins/*/*.csproj; do
    name=$(basename "$plugin" .csproj)
    # shellcheck disable=SC2086
    dotnet publish "$plugin" --configuration Release --output "artifacts/plugins/$name" $quiet
    (
        cd "artifacts/plugins/$name"
        # What AppleCat has already, and what only helps while writing a plugin.
        find . -type f | while read -r file; do
            [ ! -e "../../pack/$file" ] || rm "$file"
        done
        rm -f Microsoft.Windows.SDK.NET.dll WinRT.Runtime.dll ./*.pdb ./*.xml
        find . -type d -empty -delete
    )
done
dotnet artifacts/pack/AppleCat.Pack.dll artifacts/packages artifacts/plugins/*
