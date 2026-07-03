#!/bin/bash

DIR_SAIDA="/home/emerson/Área de trabalho/testes"
ARQ_PROVA="/mnt/disco_d/projetos/csharp/SolverGemini/biblioteca/17_matriz_conflito_15.txt"
ARQ_PROVA="/mnt/disco_d/projetos/csharp/SolverGemini/biblioteca/18_labirinto_dependencias.txt"
ARQ_PROVA="/mnt/disco_d/projetos/csharp/SolverGemini/biblioteca/19_tabuleiro_contradicao.txt"
ARQ_PROVA="/mnt/disco_d/projetos/csharp/SolverGemini/biblioteca/20_fibonacci_logico.txt"
ARQ_PROVA="/mnt/disco_d/projetos/csharp/SolverGemini/biblioteca/21_fibonacci_logico.txt"

# --- Execução ---
./kill.sh > /dev/null 2>&1
./build.sh > /dev/null 2>&1
clear

rm -rf "${DIR_SAIDA}/"*

./run.sh "$ARQ_PROVA" "${DIR_SAIDA}/"