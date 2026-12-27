#!/usr/bin/env bash
set -euo pipefail
: "${RUNTIME_HOST:?Set RUNTIME_HOST to an x64 dotnet or Mono executable}"
: "${CURRENT_HARMONY:?Set CURRENT_HARMONY to the matching Release DLL}"
dir="$(cd "$(dirname "$0")" && pwd)"
export CURRENT_HARMONY="$(cd "$(dirname "$CURRENT_HARMONY")" && pwd)/$(basename "$CURRENT_HARMONY")"
case "$FRAMEWORK" in
	net10.0) extension=dll ;;
	net472) extension=exe ;;
	*) echo "Select FRAMEWORK=net10.0 or net472" >&2; exit 2 ;;
esac
out="$dir/../artifacts/bench-$FRAMEWORK"
mkdir -p "$out"
log="$out/benchmark.log"
trap 'echo "Delegate benchmark failed at line $LINENO. See $log" >&2; tail -7 "$log" >&2' ERR
export DelegateSource="$out/AccessTools2.Delegate.Shared.cs"
revision=81aef991086241a5fce28efb7a6b9bc037784ae0
if [[ ! -f "$DelegateSource" ]]; then
	curl --silent --show-error --fail --max-time 30 "https://raw.githubusercontent.com/BUTR/Harmony.Extensions/$revision/src/Harmony.Extensions/AccessTools2.Delegate.Shared.cs" -o "$DelegateSource" 2>"$log"
fi
echo "de57cac0266918bf73ef84bd418844f1ce9d9dcf389dce1b41b4b8b2d296c2a2  $DelegateSource" | shasum -a 256 -c - >"$log" 2>&1
"${HARMONY_DOTNET:-dotnet}" build "$dir/DelegateBench.csproj" -c Release -p:CompatibilityTargetFramework="$FRAMEWORK" -o "$out/bin" >>"$log" 2>&1
DOTNET_ROLL_FORWARD=LatestPatch DOTNET_TieredCompilation=0 "$RUNTIME_HOST" "$out/bin/DelegateBench.$extension" >"$out/results.txt" 2>>"$log"
grep -q '^verified checksum=' "$out/results.txt"
echo ok
