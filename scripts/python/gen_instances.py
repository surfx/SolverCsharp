#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Gerador de Instâncias para SolverCsharp
---------------------------------------
Este script gera famílias de problemas lógicos para testar a performance e 
o comportamento do solver em diferentes cenários.

Uso:
    python3 scripts/python/gen_instances.py

Principais Famílias:
    - PHP: Princípio da Casa dos Pombos (Pombos > Casas = Inconsistente).
    - Fibonacci: Cadeias de bi-implicações para testar profundidade e dependências.
    - Estresse: Problemas que forçam a explosão exponencial de ramos via PB.
"""

import os

# Base dir: SolverCsharp root/biblioteca (two levels up from scripts/python/)
BASE_DIR = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "biblioteca"))

def gen_php(n):
    m = n - 1
    os.makedirs(f"{BASE_DIR}/php", exist_ok=True)
    filename = f"{BASE_DIR}/php/php_{n:02d}_{m:02d}"
    with open(filename, "w", encoding="utf-8") as f:
        f.write(f"# Pigeonhole Principle ({n} pombos, {m} casas)\n")
        f.write("# Esperado: INCONSISTENTE\n\n")
        
        for i in range(1, n + 1):
            line = " ˅ ".join([f"P{i}{j}" for j in range(1, m + 1)])
            f.write(line + "\n")
            
        f.write("\n# Restrições de colisão\n")
        for j in range(1, m + 1):
            for i in range(1, n + 1):
                for k in range(i + 1, n + 1):
                    f.write(f"¬(P{i}{j} ˄ P{k}{j})\n")

def gen_fibonacci(n):
    os.makedirs(f"{BASE_DIR}/fibonacci", exist_ok=True)
    filename = f"{BASE_DIR}/fibonacci/fib_{n:02d}"
    with open(filename, "w", encoding="utf-8") as f:
        f.write(f"# Sequência de Fibonacci Lógica (N={n})\n")
        f.write("# F(n) <-> (F(n-1) ^ F(n-2))\n")
        f.write("# Esperado: INCONSISTENTE\n\n")
        
        for i in range(n, 1, -1):
            f.write(f"F{i} ↔ (F{i-1} ˄ F{i-2})\n")
            
        f.write("\n# Disjunções para forçar PB\n")
        f.write("F1 ˅ G1\nF0 ˅ G0\nG1 ˅ H1\nG0 ˅ H0\n")
        f.write(f"F{n}\n¬H1\n¬H0\n")

def gen_explosion(n):
    os.makedirs(f"{BASE_DIR}/estresse", exist_ok=True)
    filename = f"{BASE_DIR}/estresse/pb_exp_{n:02d}"
    with open(filename, "w", encoding="utf-8") as f:
        f.write(f"# Explosão de Bifurcações (PB) - N={n}\n")
        f.write(f"# Causa {n} bifurcações em sequência (2^{n} ramos)\n")
        f.write("# Esperado: INCONSISTENTE\n\n")
        for i in range(1, n + 1):
            f.write(f"P{i} ˅ Q{i}\n")
        f.write("¬P1\n¬Q1\n")

# Generate PHP
for i in range(2, 13):
    gen_php(i)

# Generate Fibonacci
for i in [5, 10, 15, 20]:
    gen_fibonacci(i)

# Generate Explosion
for i in [10, 15, 20]:
    gen_explosion(i)

print("Instancias geradas com sucesso!")
