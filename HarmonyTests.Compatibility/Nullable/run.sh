#!/usr/bin/env bash
set -euo pipefail
: "${CURRENT_HARMONY:?Set CURRENT_HARMONY to a built Harmony DLL}"
dir="$(cd "$(dirname "$0")" && pwd)"
export CURRENT_HARMONY="$(cd "$(dirname "$CURRENT_HARMONY")" && pwd)/$(basename "$CURRENT_HARMONY")"
mkdir -p "$dir/../artifacts"
work="$(mktemp -d "$dir/../artifacts/nullable-XXXXXXXX")"
build=("${HARMONY_DOTNET:-dotnet}" build "$dir/Nullable.csproj" -p:CompatibilityTargetFramework=net10.0 --nologo -v:q)
if ! "${build[@]}" >"$work/valid.log" 2>&1; then
	echo "Valid nullable calls failed. See $work/valid.log" >&2
	tail -8 "$work/valid.log" >&2
	exit 1
fi
if "${build[@]}" --no-restore -p:CheckWarnings=true >"$work/warnings.log" 2>&1 ||
	! python3 - "$dir/Consumer.cs" "$work/warnings.log" <<'PYTEST'
import pathlib, re, sys
source, log = (pathlib.Path(p).read_text() for p in sys.argv[1:])
lines = source.splitlines()
expected = set(map(str, range(lines.index('#if CHECK_WARNINGS') + 2, lines.index('#endif') + 1)))
actual = set(re.findall(r'Consumer\.cs\((\d+),\d+\): error CS8602:', log))
if not expected or actual != expected or re.search(r': error (?!CS8602:)', log):
    sys.exit(f"Expected dereference errors on lines {sorted(expected)}, got {sorted(actual)}")
PYTEST
then
	echo "Nullable warning check failed. See $work/warnings.log" >&2
	exit 1
fi
if "${build[@]}" --no-restore -p:DefineConstants=CHECK_BINDING >"$work/binding.log" 2>&1 ||
	! grep -q 'error CS0619: .*GetPropertyInfoFor' "$work/binding.log" ||
	grep 'error ' "$work/binding.log" | grep -v 'error CS0619:' >/dev/null
then
	echo "Expected a compiler error for the rc.12 property overload. See $work/binding.log" >&2
	exit 1
fi
echo ok
