#!/bin/bash

DIR_SAIDA="/home/emerson/Área de trabalho/testes"
ARQ_PROVA="/mnt/disco_d/projetos/csharp/SolverGemini/biblioteca/php/php_06_05"
ARQ_PROVA="/mnt/disco_d/projetos/csharp/SolverGemini/biblioteca/php/php_08_07"
ARQ_PROVA="/mnt/disco_d/projetos/csharp/SolverGemini/biblioteca/complexo/15_matriz_conflito_15"
ARQ_PROVA="/mnt/disco_d/projetos/csharp/SolverGemini/biblioteca/fibonacci/19_fibonacci_logico"
ARQ_PROVA="/mnt/disco_d/projetos/csharp/SolverGemini/biblioteca/php/php_08_07"
ARQ_PROVA="/mnt/disco_d/projetos/csharp/SolverGemini/biblioteca/php/php_09_08"
#ARQ_PROVA="/mnt/disco_d/projetos/csharp/SolverGemini/biblioteca/php/php_10_09"
#ARQ_PROVA="/mnt/disco_d/projetos/csharp/SolverGemini/biblioteca/php/php_11_10"

# --- Execução ---
./kill.sh > /dev/null 2>&1
./build.sh > /dev/null 2>&1
clear

rm -rf "${DIR_SAIDA}/"*

./run.sh "$ARQ_PROVA" "${DIR_SAIDA}/" --no-logs