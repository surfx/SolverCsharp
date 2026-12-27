#!/bin/bash

# SolverCsharp - Script de Execução Híbrida (GUI/CLI)
# Uso: run.sh [<arquivo_entrada> <dir_saida> [opções do solver]]
# Variáveis de ambiente:
#   SOLVER_NO_BUILD=1  não recompila (usa o binário Release já compilado)
#   SOLVER_NO_CLEAN=1  não encerra outras instâncias nem limpa logs/tests/dumps (usado pelo benchmark)

cd "$(dirname "${BASH_SOURCE[0]}")" || exit 1

if [ -z "${SOLVER_NO_CLEAN:-}" ]; then
    # 1. Encerrar instâncias anteriores para evitar conflitos de arquivos
    echo "Encerrando instâncias do SolverCsharp..."
    ./kill.sh > /dev/null 2>&1

    # 2. Limpar logs e dumps antes de começar
    rm -rf ../logs/* ../tests/* ../bin/Release/net10.0/dumps/*
fi

# 3. Compilar em modo Release
if [ -z "${SOLVER_NO_BUILD:-}" ]; then
    echo "Compilando projeto..."
    if ! dotnet build ../SolverCsharp.csproj -c Release -v q; then
        echo "Erro na compilação!"
        exit 1
    fi
fi

# 4. Determinar modo de execução
EXE="../bin/Release/net10.0/SolverCsharp"

if [ $# -ge 2 ]; then
    # MODO CLI
    INPUT_FILE=$1
    OUTPUT_DIR=$2
    shift 2
    echo "Executando em Modo CLI..."
    "$EXE" "$INPUT_FILE" "$OUTPUT_DIR" "$@"
else
    # MODO GUI
    echo "Executando em Modo GUI..."
    "$EXE"
fi
