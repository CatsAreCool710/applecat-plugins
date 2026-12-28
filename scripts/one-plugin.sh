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
#
# Fails when what changed since a commit is about more than one plugin, or when a plugin changed and
# its version didn't go up. Some plugins share files, so a change to one can need a new version of
# another too. For pull requests from others: scripts/one-plugin.sh BASE
set -eu
cd "$(dirname "$0")/.."

base=$(git merge-base "$1" HEAD)
changed=$(git diff --name-only --no-renames "$base" HEAD -- plugins)

# The version and what is written about a plugin may change along with another.
names=$(printf '%s\n' "$changed" | grep -v -E '/(package\.json|README\.md|CHANGELOG\.md)$' | sed -n -E 's#^plugins/([^/]+)/.*#\1#p' | sort -u)
count=$(printf '%s' "$names" | grep -c . || true)
if [ "$count" -gt 1 ]; then
    echo "One plugin per pull request, please. This one changes $count:" >&2
    printf '%s\n' "$names" >&2
    exit 1
fi

# Whoever has a changed file in its project.
sharing=$(printf '%s\n' "$changed" | sed -n -E 's#^plugins/([^/]+/[^/]+\.cs)$#\1#p' | while read -r file; do
    grep -l -F "../$file" plugins/*/*.csproj || true
done | sed -E 's#^plugins/([^/]+)/.*#\1#' | sort -u)

version() { sed -n -E 's#^  "version": "([^"]+)".*#\1#p' | head -n 1; }
isWrong=0
for name in $names $sharing; do
    file=plugins/$name/package.json
    [ -f "$file" ] || continue
    now=$(version <"$file")
    before=$(git show "$base:$file" 2>/dev/null | version || true)
    if ! printf '%s' "$now" | grep -q -E '^[0-9]+\.[0-9]+\.[0-9]+$'; then
        echo "The version in $file has to be three numbers, such as 1.2.0." >&2
        isWrong=1
    elif [ "$now" = "$before" ] || [ "$(printf '%s\n' "$before" "$now" | sort -V | tail -n 1)" != "$now" ]; then
        echo "$name changed, so the version in $file has to go up from ${before:-nothing}." >&2
        isWrong=1
    fi
done
exit "$isWrong"
