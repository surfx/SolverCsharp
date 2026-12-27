#!/bin/bash

cd "$(dirname "${BASH_SOURCE[0]}")" || exit 1

# Base directory (SolverCsharp root)
BASE_DIR="$(cd .. && pwd)"

DIR_SAIDA="${DIR_SAIDA:-$HOME/Área de trabalho/testes}"
#ARQ_PROVA="$BASE_DIR/biblioteca/php/php_06_05"
#ARQ_PROVA="$BASE_DIR/biblioteca/php/php_08_07"
#ARQ_PROVA="$BASE_DIR/biblioteca/complexo/15_matriz_conflito_15"
#ARQ_PROVA="$BASE_DIR/biblioteca/fibonacci/19_fibonacci_logico"
#ARQ_PROVA="$BASE_DIR/biblioteca/php/php_08_07"
ARQ_PROVA="$BASE_DIR/biblioteca/php/php_09_08"
#ARQ_PROVA="$BASE_DIR/biblioteca/php/php_10_09"
#ARQ_PROVA="$BASE_DIR/biblioteca/php/php_11_10"

# --- Execução ---
# o run.sh já encerra instâncias anteriores e compila
clear

mkdir -p "$DIR_SAIDA"
rm -rf "${DIR_SAIDA:?}/"*

./run.sh "$ARQ_PROVA" "${DIR_SAIDA}/" --no-logs
