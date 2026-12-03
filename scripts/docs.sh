#!/bin/bash
# Compiles the documentation examples, builds the site and checks its links, anchors and assets.
# Prints "ok" on success. On failure, prints the failed step, the end of the log and the log path.
#
#   ./scripts/docs.sh                  build into artifacts/docs/site/docs and check it
#   ./scripts/docs.sh --out DIR        build into DIR/docs
#   ./scripts/docs.sh --before DIR     also fail on pages, anchors, API members or code examples lost since the build in DIR
#
# Set HARMONY_DOTNET to override the SDK executable. The tracked docs/ folder is not touched.

set -u
cd "$(dirname "$0")/.."

DOCFX_VERSION=2.78.5
out="artifacts/docs/site"
before=""
while [ $# -gt 0 ]; do
	case "$1" in
		--out) out="$2"; shift 2 ;;
		--before) before="$2"; shift 2 ;;
		*) echo "unknown option: $1" >&2; exit 2 ;;
	esac
done

dotnet="${HARMONY_DOTNET:-dotnet}"
if [ -n "${HARMONY_DOTNET:-}" ]; then
	DOTNET_ROOT="$(cd "$(dirname "$HARMONY_DOTNET")" && pwd)"
	export DOTNET_ROOT
fi

tools="artifacts/tools/docfx-$DOCFX_VERSION"
mkdir -p artifacts/docs "$out"
log="$PWD/artifacts/docs/run-$(date +%Y%m%d-%H%M%S).log"
child=""
trap '[ -n "$child" ] && kill "$child" 2>/dev/null; exit 130' INT TERM

step() {
	local name="$1"
	shift
	echo "== $name" >>"$log"
	"$@" >>"$log" 2>&1 &
	child=$!
	wait "$child"
	local code=$?
	child=""
	if [ $code -ne 0 ]; then
		echo "failed: $name"
		grep -v '^[[:space:]]*$' "$log" | tail -n 15
		echo "log: $log"
		exit $code
	fi
}

[ -x "$tools/docfx" ] || step "install docfx" "$dotnet" tool install --tool-path "$tools" docfx --version "$DOCFX_VERSION"
step "build library" "$dotnet" build -c Debug -f net48 ./Lib.Harmony/Lib.Harmony.csproj
# CI compiles the examples for every target framework. The oldest and the newest one find most errors early.
for framework in net35 net11.0; do
	step "compile examples for $framework" "$dotnet" build -c Debug -f "$framework" -p:GeneratePackageOnBuild=false ./Documentation/Documentation.csproj
done
# docfx.json writes to ../docs relative to the output folder, so the site lands in $out/docs.
rm -rf "$out/docs"
step "build site" "$tools/docfx" Documentation/docfx.json -o "$out/x"
if [ -n "$before" ]; then
	step "check site" python3 Documentation/verify_site.py "$out/docs" --before "$before"
else
	step "check site" python3 Documentation/verify_site.py "$out/docs"
fi
echo ok
