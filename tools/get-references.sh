#!/usr/bin/env bash
# Makes .work/refs/_Redloader (net6 + Game): everything the mods compile against.
# The game files come from Steam's free dedicated server and are never committed or published.
# LOOKUP_CALLS=<file> also prints what the methods named in it call.
set -euo pipefail
cd "$(dirname "$0")/.."
REDLOADER_VERSION=0.8.6
REDLOADER_SHA=1429bee2fe6a5b1b82bb06a447762b09e9faf077138966fbfe65c687123fd4eb
DEPOT_VERSION=3.4.0
DEPOT_SHA=a999dec66b4850fc961bd50366696d23c2d0fad7b18790e6a5647b2f19097a53
SERVER_APP=2465200
W=.work; mkdir -p $W

curl -fsSL --retry 4 -o $W/redloader.zip "https://github.com/ToniMacaroni/RedLoader/releases/download/$REDLOADER_VERSION/RedLoader.zip"
echo "$REDLOADER_SHA  $W/redloader.zip" | sha256sum -c -
curl -fsSL --retry 4 -o $W/depot.zip "https://github.com/SteamRE/DepotDownloader/releases/download/DepotDownloader_$DEPOT_VERSION/DepotDownloader-linux-x64.zip"
echo "$DEPOT_SHA  $W/depot.zip" | sha256sum -c -
unzip -qo $W/redloader.zip -d $W/redloader
unzip -qo $W/depot.zip -d $W/depot
chmod +x $W/depot/DepotDownloader

cat > $W/files.txt <<'F'
regex:^GameAssembly\.dll$
regex:^[^/\\]+_Data[/\\]globalgamemanagers$
regex:^[^/\\]+_Data[/\\]il2cpp_data[/\\]Metadata[/\\]global-metadata\.dat$
F
if [ -n "${LOOKUP_CALLS:-}" ]; then
  $W/depot/DepotDownloader -app $SERVER_APP -os windows -osarch 64 -manifest-only -dir $W/manifest >/dev/null
  cat $W/manifest/manifest_*.txt | awk '{print "API file " $0}' | sort -k3 -n -r | head -400
fi
$W/depot/DepotDownloader -app $SERVER_APP -os windows -osarch 64 -filelist $W/files.txt -dir $W/server | tail -5

mkdir -p $W/refs/_Redloader
cp -r $W/redloader/_Redloader/net6 $W/refs/_Redloader/
dotnet run --project tools/InteropGen -c Release -- \
  "$W/server/GameAssembly.dll" \
  "$(find $W/server -name global-metadata.dat | head -1)" \
  "$(find $W/server -name globalgamemanagers | head -1)" \
  "$W/refs/_Redloader" ${LOOKUP_CALLS:-}
rm -rf $W/server
