#!/bin/bash

# Script de Monitoramento e Auto-Correção
# Uso: ./monitor.sh <arquivo_prova>

cd "$(dirname "${BASH_SOURCE[0]}")" || exit 1

INPUT=$1
OUTPUT="/tmp/solver_test"
# fora de ../logs, pois o run.sh limpa essa pasta ao iniciar
LOG_FILE="${MONITOR_LOG:-/tmp/solver_monitor.log}"

if [ -z "$INPUT" ]; then
    echo "Uso: ./monitor.sh <arquivo_prova>"
    exit 1
fi

echo "Iniciando monitoramento da prova: $INPUT"

# 1. Compilar (uma única vez; o run.sh não recompila)
if ! ./build.sh > /dev/null 2>&1; then
    echo "Erro na compilação!"
    exit 1
fi

# 2. Executar em background
rm -rf "$OUTPUT"
mkdir -p "$OUTPUT"
: > "$LOG_FILE"
SOLVER_NO_BUILD=1 ./run.sh "$INPUT" "$OUTPUT" > "$LOG_FILE" 2>&1 &
SOLVER_PID=$!

echo "Solver iniciado com PID: $SOLVER_PID"

# Interrompe o run.sh e o processo do solver filho
parar_solver() {
    kill "$SOLVER_PID" 2> /dev/null
    ./kill.sh > /dev/null 2>&1
}

# 3. Monitorar log em tempo real (o tail termina junto com o solver)
ERRO=0
while IFS= read -r line; do
    echo "$line"

    # Critério de Erro 1: Ramo aberto em PHP (que deveria ser insatisfatível); "10 abertos" não é "0 abertos"
    if [[ "$INPUT" == *"php"* ]] && [[ "$line" == *"Prova finalizada"* ]] && [[ "$line" == *"abertos"* ]] \
        && [[ ! "$line" =~ (^|[^0-9])0\ abertos ]]; then
        echo "!!! ERRO DETECTADO: Ramo aberto encontrado em problema PHP !!!"
        ERRO=2
        break
    fi

    # Critério de Erro 2: Exceção no log
    if [[ "$line" =~ (Unhandled\ exception|[A-Za-z]+Exception|\[ERROR\]|ERROR:) ]]; then
        echo "!!! ERRO DETECTADO: Exceção ou Erro no log !!!"
        ERRO=3
        break
    fi
done < <(tail -n +1 --pid="$SOLVER_PID" -f "$LOG_FILE")

if [ "$ERRO" -ne 0 ]; then
    parar_solver
    wait "$SOLVER_PID" 2> /dev/null
    echo "O monitor interrompeu a prova (Code: $ERRO)."
    exit "$ERRO"
fi

# Aguardar o término natural se não for interrompido
wait "$SOLVER_PID"
EXIT_CODE=$?

if [ $EXIT_CODE -eq 0 ]; then
    echo "Prova concluída com sucesso (segundo o monitor)."
else
    echo "O solver falhou (Code: $EXIT_CODE)."
fi
exit "$EXIT_CODE"
