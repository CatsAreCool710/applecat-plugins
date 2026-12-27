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

rm -rf artifacts/plugins artifacts/packages
for plugin in plugins/*/*.csproj; do
    name=$(basename "$plugin" .csproj)
    # shellcheck disable=SC2086 # Several options.
    dotnet publish "$plugin" --configuration Release --output "artifacts/plugins/$name" $quiet
    # Windows programs have these already, and they are large.
    rm -f "artifacts/plugins/$name/Microsoft.Windows.SDK.NET.dll" "artifacts/plugins/$name/WinRT.Runtime.dll" "artifacts/plugins/$name"/*.pdb
done
# shellcheck disable=SC2086
dotnet run --project applecat.core/tools/AppleCat.Pack --configuration Release $quiet -- artifacts/packages artifacts/plugins/*
