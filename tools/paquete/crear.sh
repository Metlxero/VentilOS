#!/bin/sh
# Crea el paquete de prueba para Windows en artifacts/. No instala ni publica nada.
set -eu
cd "$(dirname "$0")/../.."
name=VentilOS-prueba
out="artifacts/$name"
rm -rf "$out" "$out.zip"
mkdir -p "$out"
for part in App:. Service:servicio; do
  dotnet publish "src/VentilOS.${part%%:*}" -c Release -r win-x64 --self-contained \
    -p:DebugType=none -p:SatelliteResourceLanguages=es -o "$out/${part##*:}" --nologo -v quiet
done
# Símbolos de depuración de las librerías gráficas: ocupan mucho y no hacen falta.
find "$out" -name "*.pdb" -delete
cp LICENSE "$out/LICENSE.txt"
awk '{ printf "%s\r\n", $0 }' tools/paquete/LICENCIAS.txt > "$out/LICENCIAS.txt"
cp src/VentilOS.App/Assets/Fonts/OFL.txt "$out/LICENSE-Figtree.txt"
# El Bloc de notas de Windows espera estos finales de línea.
awk '{ printf "%s\r\n", $0 }' tools/paquete/LEEME.txt > "$out/LEEME.txt"
(cd artifacts && zip -qr -X "$name.zip" "$name")
echo "artifacts/$name.zip"
