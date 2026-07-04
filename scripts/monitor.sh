#!/bin/bash

# Script de Monitoramento e Auto-Correção
# Uso: ./monitor.sh <arquivo_prova>

INPUT=$1
OUTPUT="/tmp/solver_test"
LOG_FILE="../logs/monitor.log"

if [ -z "$INPUT" ]; then
    echo "Uso: ./monitor.sh <arquivo_prova>"
    exit 1
fi

echo "Iniciando monitoramento da prova: $INPUT"

# 1. Compilar
./build.sh > /dev/null 2>&1

# 2. Executar em background
rm -rf "$OUTPUT"
mkdir -p "$OUTPUT"
./run.sh "$INPUT" "$OUTPUT" > "$LOG_FILE" 2>&1 &
SOLVER_PID=$!

echo "Solver iniciado com PID: $SOLVER_PID"

# 3. Monitorar log em tempo real
(
    tail -f "$LOG_FILE" | while read line; do
        echo "$line"
        
        # Critério de Erro 1: Ramo aberto em PHP (que deveria ser insatisfatível)
        if [[ "$INPUT" == *"php"* ]] && [[ "$line" == *"Prova finalizada"* ]] && [[ "$line" == *"abertos"* ]] && [[ ! "$line" == *"0 abertos"* ]]; then
            echo "!!! ERRO DETECTADO: Ramo aberto encontrado em problema PHP !!!"
            kill $SOLVER_PID
            exit 2
        fi

        # Critério de Erro 2: Exceção no log
        if [[ "$line" == *"Exception"* ]] || [[ "$line" == *"ERROR"* ]]; then
            echo "!!! ERRO DETECTADO: Exceção ou Erro no log !!!"
            kill $SOLVER_PID
            exit 3
        fi
    done
)

# Aguardar o término natural se não for interrompido
wait $SOLVER_PID
EXIT_CODE=$?

if [ $EXIT_CODE -eq 0 ]; then
    echo "Prova concluída com sucesso (segundo o monitor)."
else
    echo "O monitor interrompeu a prova ou o solver falhou (Code: $EXIT_CODE)."
fi
