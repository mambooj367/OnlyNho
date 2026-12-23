#!/usr/bin/env bash
# Build locally. No upload, feed update or release creation.
set -euo pipefail
cd "$(dirname "$0")/.."
[[ $(uname -s) == Linux && $(uname -m) == x86_64 ]] || {
    echo "Use a Linux x86-64 host for the packaged application test." >&2
    exit 1
}
for required in dotnet python3 xvfb-run xauth xwininfo tar sha256sum; do
    command -v "$required" >/dev/null || { echo "Missing $required" >&2; exit 1; }
done

name=OnlyNho-3.1.1-preview-linux-x64
output="$PWD/artifacts"
stage="$output/$name"
tests="$output/linux-tests"
mkdir -p "$stage" "$tests"
dotnet restore Tests/Tests.csproj --no-dependencies --locked-mode
dotnet restore OnlyNho/OnlyNho.csproj -r linux-x64 --locked-mode \
    -p:NuGetLockFilePath=packages.linux-x64.lock.json
dotnet build Tests/Tests.csproj -c Release --no-restore
dotnet Tests/bin/Release/net10.0/Tests.dll "$tests" | tee "$tests/results.log"
dotnet Tests/bin/Release/net10.0/Tests.dll "$tests" --graph-bench | tee "$tests/graph.log"
dotnet publish OnlyNho/OnlyNho.csproj -c Release -r linux-x64 --self-contained true --no-restore \
    -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true \
    -p:DebugType=None -p:DebugSymbols=false -p:Version=3.1.1-linux-preview -o "$stage"
chmod 755 "$stage" "$stage/OnlyNho"
bash linux/smoke.sh "$stage/OnlyNho" | tee "$tests/x11.log"
install -m 644 linux/README.txt "$stage/README.txt"
install -m 644 OnlyNho/Assets/Notices.txt "$stage/Notices.txt"
cd "$output"
tar --owner=0 --group=0 --numeric-owner -czf "$name.tar.gz.tmp" \
    "$name/OnlyNho" "$name/README.txt" "$name/Notices.txt"
tar -tzf "$name.tar.gz.tmp"
mv "$name.tar.gz.tmp" "$name.tar.gz"
sha256sum "$name.tar.gz" | tee "$name.tar.gz.sha256"
# The same executable opens setup with the .run suffix and the studio once installed.
install -m 755 "$name/OnlyNho" "$name.run"
sha256sum "$name.run" | tee "$name.run.sha256"
