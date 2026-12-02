#!/bin/bash
set -euo pipefail

cd -- "$(dirname -- "$0")"

architecture=$1
case "$architecture" in
    x64)   staging=staging_folder;       installer=nsis-setupper.nsi ;;
    x86)   staging=staging_folder32;     installer=nsis-setupper32.nsi ;;
    arm64) staging=staging_folder_arm64; installer=nsis-setupper-arm64.nsi ;;
    *) echo "Unsupported Windows architecture: $architecture" >&2; exit 1 ;;
esac

version=$(tr -d '\r\n' < ../build-resources/version.txt)
archive="build/crafthub_${architecture}_portable.zip"
mkdir -p build
rm -rf -- "$staging"
rm -f -- "$archive"

dotnet publish ../CraftHub/CraftHub.csproj --configuration Release \
    --runtime "win-$architecture" --self-contained --framework net10.0 --output "$staging"
makensis -V1 "-DVERSION=$version" "./$installer"

# Add portable files after NSIS reads the staging directory.
touch "$staging/crafthub.portable"
cp ../LICENSE "$staging/"
(
    cd -- "$staging"
    zip -qr "../$archive" .
)
