#!/usr/bin/env bash
# Linux, after Godot import and a .NET Debug build. Never open the player's save.
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
project="${1:-$root/godot}"
godot="${GODOT_BIN:-godot48}"
profiles="$(mktemp -d /tmp/sertz-route-XXXXXXXX)"
trap 'rm -rf -- "$profiles"' EXIT

run() {
    local name="$1" marker="$2" log="$profiles/$1.log"
    shift 2
    mkdir "$profiles/$name"
    echo "Running $name"
    if ! XDG_DATA_HOME="$profiles/$name" timeout 240 "$godot" --headless --path "$project" "$@" >"$log" 2>&1 ||
       grep -Eq 'SCRIPT ERROR:|^ERROR:|Unhandled exception' "$log" ||
       ! grep -F "$marker" "$log"; then
        cat "$log" >&2
        exit 1
    fi
}

run WorldRoute SERTZ_WORLD_OK --fixed-fps 60 res://tests/WorldRoute.tscn
run CombatRoute COMBAT_PASS --fixed-fps 60 res://tests/CombatRoute.tscn
run SaveRoute SERTZ_SAVE_OK --fixed-fps 60 res://tests/SaveRoute.tscn
run QuitRoute SERTZ_QUIT_OK --fixed-fps 60 res://tests/QuitRoute.tscn
run StoryRoute 'Story route PASS' --fixed-fps 60 res://tests/StoryRoute.tscn
run Campaign SERTZ_ROUTE_OK --scene res://scenes/TitleScreen.tscn --script "$root/tools/godot/play-smoke.gd" -- --campaign-route
run KeyboardDuels 'SERTZ_DUELS_OK trials=54 touch=false' --fixed-fps 60 --script "$root/tools/godot/play-duels.gd"
run TouchDuels 'SERTZ_DUELS_OK trials=54 touch=true' --fixed-fps 60 --script "$root/tools/godot/play-duels.gd" -- --simulate-mobile

# Compare encounter, mode, HP loss, perfect dodges and counter damage. Input delivery can differ by a tick.
outcomes() { awk '/^DUEL / { print $2, $3, $4, $5, $6 }' "$profiles/$1.log"; }
diff -u <(outcomes KeyboardDuels) <(outcomes TouchDuels)
