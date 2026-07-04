#!/bin/bash

# SolverGemini - Script de Execução Híbrida (GUI/CLI)

clear

# 1. Encerrar instâncias anteriores para evitar conflitos de arquivos
echo "Encerrando instâncias do SolverGemini..."
./kill.sh > /dev/null 2>&1

# 2. Limpar logs e dumps antes de começar
rm -rf ../logs/*
rm -rf ../tests/*
rm -rf ../bin/Release/net10.0/dumps/*

# 3. Compilar em modo Release
echo "Compilando projeto..."
dotnet build ../SolverGemini.csproj -c Release -v q

if [ $? -ne 0 ]; then
    echo "Erro na compilação!"
    exit 1
fi

# 4. Determinar modo de execução
EXE="../bin/Release/net10.0/SolverGemini"

if [ $# -ge 2 ]; then
    # MODO CLI
    INPUT_FILE=$1
    OUTPUT_DIR=$2
    shift 2
    echo "Executando em Modo CLI..."
    $EXE "$INPUT_FILE" "$OUTPUT_DIR" "$@"
else
    # MODO GUI
    echo "Executando em Modo GUI..."
    $EXE
fi
