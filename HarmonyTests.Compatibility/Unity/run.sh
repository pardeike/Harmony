#!/usr/bin/env bash
set -euo pipefail

: "${UNITY_EDITOR:?Set UNITY_EDITOR to the Unity executable}"
: "${CURRENT_HARMONY:?Set CURRENT_HARMONY to a net472 DLL}"
[[ -f "$CURRENT_HARMONY" ]] || { echo "Missing $CURRENT_HARMONY" >&2; exit 1; }
export CURRENT_HARMONY="$(cd "$(dirname "$CURRENT_HARMONY")" && pwd)/$(basename "$CURRENT_HARMONY")"
root="$(cd "$(dirname "$0")" && pwd)"
mkdir -p "$root/../artifacts"
work="$(mktemp -d "$root/../artifacts/unity-XXXXXXXX")"
log="$work/editor.log"
mkdir -p "$work/Assets/Editor" "$work/ProjectSettings" "$work/Packages"
echo '{"dependencies":{}}' >"$work/Packages/manifest.json"
cp "$root/SharedStateProbe.cs" "$work/Assets/Editor/"
if "$UNITY_EDITOR" -batchmode -nographics -quit -projectPath "$work" -executeMethod SharedStateProbe.Run -logFile "$log" >"$work/console.log" 2>&1 &&
	grep -q 'SharedStateProbe: passed' "$log"; then
	echo ok
else
	echo "Unity shared state failed. See $log and $work/console.log" >&2
	grep -Ei 'SharedStateProbe:|Exception:|error CS|aborting batchmode' "$log" | tail -10 >&2 || true
	exit 1
fi
