#!/bin/bash
# Regressão: roda biblioteca/* e compara o estado final com scripts/regressao_esperado.txt.
# Também valida a dupla negação e as regras assinadas (T/F) com casos mínimos.
cd "$(dirname "$0")/.." || exit 1
DLL=${1:-bin/Release/net10.0/SolverCsharp.dll} # mesmo destino do build.sh/run.sh
[ -f "$DLL" ] || { echo "DLL não encontrada: $DLL (rode scripts/build.sh ou informe o caminho)"; exit 1; }

estado() { # $1 = conteúdo da entrada
  local d; d=$(mktemp -d)
  printf '%b' "$1" > "$d/in.txt"
  timeout 25 dotnet "$DLL" "$d/in.txt" "$d/out" --no-logs >/dev/null 2>&1
  grep -h "ESTADO" "$d"/out/logs/*.log 2>/dev/null | awk '{print $3}'
  rm -rf "$d"
}

falhas=0
confere() { # $1 = descrição, $2 = esperado, $3 = entrada
  local r; r=$(estado "$3")
  [ "$r" = "$2" ] && echo "ok   $1" || { echo "FALHA $1 (esperado $2, obtido ${r:-vazio})"; falhas=$((falhas+1)); }
}

confere "dupla negação: T ¬¬A, F A"          INCONSISTENTE 'T ¬¬A\nF A\n'
confere "T ¬X contra T X"                    INCONSISTENTE 'T ¬A\nT A\n'
confere "F ¬X equivale a T X"                INCONSISTENTE 'F ¬A\nF A\n'
confere "eliminação: F A˄B, T A, T B"        INCONSISTENTE 'F A ˄ B\nT A\nT B\n'
confere "ramificação: T A˅B satisfazível"    CONSISTENTE   'T A ˅ B\n'
confere "ramificação: T A˅B, F A, F B"       INCONSISTENTE 'T A ˅ B\nF A\nF B\n'

tmp=$(mktemp); scripts/regressao_lib.sh "$DLL" "$tmp" 2>/dev/null
diff -q scripts/regressao_esperado.txt "$tmp" >/dev/null && echo "ok   biblioteca/" || { echo "FALHA biblioteca/"; diff scripts/regressao_esperado.txt "$tmp"; falhas=$((falhas+1)); }
# TIMEOUT esperado "passa" na comparação, mas indica instância que não termina no limite: avisa sem reprovar
timeouts=$(grep -c ' TIMEOUT$' "$tmp")
[ "$timeouts" -gt 0 ] && echo "aviso: $timeouts instância(s) em TIMEOUT (limite ${REGRESSAO_TIMEOUT:-25}s):" && grep ' TIMEOUT$' "$tmp"
rm -f "$tmp"
[ "$falhas" -gt 255 ] && falhas=255 # código de saída é módulo 256
exit $falhas
