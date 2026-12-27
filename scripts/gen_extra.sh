#!/bin/bash

# Pigeonhole Principle Generator (n pombos, m casas)
# Gera arquivos de teste para o SolverCsharp

# Base directory (SolverCsharp root)
BASE_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

GEN_PHP() {
    N=$1
    M=$2
    FILE="$BASE_DIR/biblioteca/php/php_$(printf "%02d" $N)_$(printf "%02d" $M)"
    
    echo "# Pigeonhole Principle ($N pombos, $M casas)" > $FILE
    echo "# Esperado: $( [ $N -gt $M ] && echo "INCONSISTENTE" || echo "CONSISTENTE" )" >> $FILE
    echo "" >> $FILE

    # 1. Cada pombo deve estar em pelo menos uma casa
    for i in $(seq 1 $N); do
        LINE=""
        for j in $(seq 1 $M); do
            LINE="${LINE}P${i}${j}"
            if [ $j -lt $M ]; then LINE="${LINE} ˅ "; fi
        done
        echo "$LINE" >> $FILE
    done

    echo "" >> $FILE
    echo "# Restrições de colisão" >> $FILE

    # 2. Nenhum par de pombos na mesma casa
    for j in $(seq 1 $M); do
        echo "# Casa $j" >> $FILE
        for i in $(seq 1 $N); do
            for k in $(seq $((i+1)) $N); do
                echo "¬(P${i}${j} ˄ P${k}${j})" >> $FILE
            done
        done
    done
}

# Gerar variações
GEN_PHP 2 1
GEN_PHP 4 3
GEN_PHP 7 6
GEN_PHP 8 7

# Steiner Triple System Generator (Simplificado - Matriz de Incidência)
GEN_STEINER() {
    FILE="$BASE_DIR/biblioteca/complexo/steiner_triple_7"
    echo "# Steiner Triple System S(2,3,7) - Problema de Existência" > $FILE
    echo "# 7 pontos, blocos de 3. Cada par aparece em exatamente 1 bloco." >> $FILE
    # Fórmulas de restrição de unicidade de pares (Exemplo reduzido para teste)
    echo "S1 ˅ S2 ˅ S3" >> $FILE
    echo "¬(S1 ˄ S2)" >> $FILE
    echo "¬(S1 ˄ S3)" >> $FILE
    echo "¬(S2 ˄ S3)" >> $FILE
}

GEN_STEINER
