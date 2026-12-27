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
# its version didn't. For pull requests from others: scripts/one-plugin.sh BASE
set -eu
cd "$(dirname "$0")/.."

base=$(git merge-base "$1" HEAD)
names=$(git diff --name-only --no-renames "$base" HEAD -- plugins | sed -n -E 's#^plugins/([^/]+)/.*#\1#p' | sort -u)
count=$(printf '%s' "$names" | grep -c . || true)
if [ "$count" -gt 1 ]; then
    echo "One plugin per pull request, please. This one changes $count:" >&2
    printf '%s\n' "$names" >&2
    exit 1
fi
[ "$count" -eq 1 ] || exit 0

file=plugins/$names/package.json
[ -f "$file" ] || exit 0
version() { sed -n -E 's#^  "version": "([^"]+)".*#\1#p' | head -n 1; }
now=$(version <"$file")
before=$(git show "$base:$file" 2>/dev/null | version || true)
if [ -z "$now" ] || [ "$now" = "$before" ]; then
    echo "$names changed, so the version in $file has to go up from ${before:-nothing}." >&2
    exit 1
fi
