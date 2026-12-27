#!/bin/bash

# Gera instâncias extras para o SolverCsharp.
# O PHP (Pigeonhole Principle) é gerado por scripts/python/gen_instances.py, que é a fonte única
# (nomes de variável P<pombo>_<casa>, sem ambiguidade); aqui só o que o Python não cobre.

# Base directory (SolverCsharp root)
BASE_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

python3 "$BASE_DIR/scripts/python/gen_instances.py" php --php 2 8 || exit 1

# Steiner Triple System Generator (Simplificado - Matriz de Incidência)
GEN_STEINER() {
    local dir="$BASE_DIR/biblioteca/complexo"
    local file="$dir/steiner_triple_7"
    mkdir -p "$dir"
    {
        echo "# Steiner Triple System S(2,3,7) - Problema de Existência"
        echo "# 7 pontos, blocos de 3. Cada par aparece em exatamente 1 bloco."
        # Fórmulas de restrição de unicidade de pares (Exemplo reduzido para teste)
        echo "S1 ˅ S2 ˅ S3"
        echo "¬(S1 ˄ S2)"
        echo "¬(S1 ˄ S3)"
        echo "¬(S2 ˄ S3)"
    } > "$file"
}

GEN_STEINER
