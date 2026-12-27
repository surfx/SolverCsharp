#!/bin/bash

# Define the directory of this script
DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# Base directory (SolverCsharp root)
BASE_DIR="$DIR/../.."
VENV_DIR="$BASE_DIR/venv"

echo "=== Verificando dependências Python com uv ==="

# Verifica se o uv está instalado
if ! command -v uv &> /dev/null; then
    echo "[ERRO] 'uv' não encontrado. Por favor, instale o uv (ex: curl -LsSf https://astral.sh/uv/install.sh | sh)"
    exit 1
fi

# Cria o ambiente virtual se não existir
if [ ! -d "$VENV_DIR" ]; then
    echo "Criando ambiente virtual em $VENV_DIR..."
    uv venv "$VENV_DIR"
fi

# Instala as dependências de forma extremamente rápida via uv
echo "Sincronizando bibliotecas..."
uv pip install --python "$VENV_DIR/bin/python" matplotlib numpy pandas seaborn rich

# Executa o benchmark usando o python do ambiente virtual
echo "=== Iniciando Benchmark ==="
"$VENV_DIR/bin/python" "$DIR/benchmark.py"
