#!/bin/sh
# Junta el programa para Windows en artifacts/VentilOS. No instala ni publica nada.
set -eu
cd "$(dirname "$0")/../.."
out=artifacts/VentilOS
rm -rf "$out"
mkdir -p "$out"
# Los tres programas comparten una sola copia de .NET.
for part in App Service Cli; do
  dotnet publish "src/VentilOS.$part" -c Release -r win-x64 --self-contained \
    -p:DebugType=none -p:SatelliteResourceLanguages=es -o "$out" --nologo -v quiet
done
# Símbolos de depuración de las librerías gráficas: ocupan mucho y no hacen falta.
find "$out" -name "*.pdb" -delete
# El Bloc de notas de Windows espera estos finales de línea.
for file in LEEME.txt LICENCIAS.txt; do awk '{ sub(/\r$/, ""); printf "%s\r\n", $0 }' "tools/paquete/$file" > "$out/$file"; done
cp LICENSE "$out/LICENSE.txt"
cp src/VentilOS.App/Assets/Fonts/OFL.txt "$out/LICENSE-Figtree.txt"
echo "$out"
