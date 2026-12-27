#!/bin/bash
# uso: regressao_lib.sh <dll> <saida.txt> — registra o estado final de cada instância de biblioteca/
# REGRESSAO_TIMEOUT define o limite por instância em segundos (padrão 25)
cd "$(dirname "$0")/.." || exit 1
DLL=$1; OUT=$2; : > "$OUT"
for f in biblioteca/*/*; do
  [ -f "$f" ] || continue
  d=$(mktemp -d)
  timeout "${REGRESSAO_TIMEOUT:-25}" dotnet "$DLL" "$f" "$d" --no-logs >/dev/null 2>&1
  r=$(grep -h "ESTADO" "$d"/logs/*.log 2>/dev/null | awk '{print $3}')
  echo "$f ${r:-TIMEOUT}" >> "$OUT"
  rm -rf "$d"
done
