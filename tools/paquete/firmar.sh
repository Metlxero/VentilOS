#!/bin/sh
# Firma un borrador de versión con la clave local y sube las firmas. No lo publica.
# Uso: tools/paquete/firmar.sh 0.1.0 [clave]
set -eu
cd "$(dirname "$0")/../.."
version=$1
key=${2:-"$HOME/.ventilos/clave-de-firma.pem"}
work=artifacts/firma
rm -rf "$work"
mkdir -p "$work"
gh release download "v$version" --dir "$work"
tool="dotnet run --project tools/VentilOS.Catalogo --"
$tool manifiesto "$version" "$work/VentilOS-$version-instalador.exe" "$work/version.json"
$tool firmar "$work/version.json" "$key"
$tool firmar "$work/laptops.json" "$key"
gh release upload "v$version" "$work/version.json" "$work/version.json.sig" "$work/laptops.json.sig"
