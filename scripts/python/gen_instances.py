#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Gerador de Instâncias para SolverCsharp
---------------------------------------
Gera famílias de problemas lógicos para testar a performance e o comportamento
do solver em diferentes cenários.

Uso:
    python3 scripts/python/gen_instances.py                      # todas as famílias
    python3 scripts/python/gen_instances.py php --php 2 8        # só PHP, de 2 a 8 pombos
    python3 scripts/python/gen_instances.py -o /tmp/biblioteca   # outra pasta de saída

Famílias:
    - php: Princípio da Casa dos Pombos (Pombos > Casas = INCONSISTENTE).
    - fibonacci: Cadeia de bi-implicações F(n) ↔ (F(n-1) ˄ F(n-2)) para testar
      profundidade e dependências.
    - estresse: Problemas que forçam a explosão exponencial de ramos via PB.
"""

import argparse
from pathlib import Path
from typing import Callable, Iterable, List

# Raiz do SolverCsharp/biblioteca (dois níveis acima de scripts/python/)
DEFAULT_OUT_DIR = Path(__file__).resolve().parents[2] / "biblioteca"

DEFAULT_PHP_RANGE = (2, 12)
DEFAULT_FIBONACCI = [5, 10, 15, 20]
DEFAULT_EXPLOSION = [10, 15, 20]

AVISO_GERADO = "# Gerado automaticamente por scripts/python/gen_instances.py"


def write_instance(out_dir: Path, family: str, name: str, header: Iterable[str], body: Iterable[str]) -> Path:
    """Grava uma instância em <out_dir>/<family>/<name> (UTF-8, LF)."""
    family_dir = out_dir / family
    family_dir.mkdir(parents=True, exist_ok=True)
    path = family_dir / name
    lines = [*(f"# {h}" for h in header), AVISO_GERADO, "", *body]
    path.write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")
    return path


def php_clauses(pigeons: int, holes: int, prefix: str = "P") -> List[str]:
    # O separador "_" evita ambiguidade entre P1_11 e P11_1 quando há 10 ou mais pombos/casas.
    def var(pigeon: int, hole: int) -> str:
        return f"{prefix}{pigeon}_{hole}"

    cada_pombo_em_uma_casa = [" ˅ ".join(var(i, j) for j in range(1, holes + 1)) for i in range(1, pigeons + 1)]
    colisoes = [
        f"¬({var(i, j)} ˄ {var(k, j)})"
        for j in range(1, holes + 1)
        for i in range(1, pigeons + 1)
        for k in range(i + 1, pigeons + 1)
    ]
    return [*cada_pombo_em_uma_casa, "", "# Restrições de colisão", *colisoes]


def gen_php(out_dir: Path, n: int) -> Path:
    holes = n - 1
    return write_instance(
        out_dir, "php", f"php_{n:02d}_{holes:02d}",
        [f"Pigeonhole Principle ({n} pombos, {holes} casas)", "Esperado: INCONSISTENTE"],
        php_clauses(n, holes),
    )


def gen_fibonacci(out_dir: Path, n: int) -> Path:
    body = [f"F{i} ↔ (F{i - 1} ˄ F{i - 2})" for i in range(n, 1, -1)]
    # F1 e F0 só se sustentam pelas disjunções (G1 e G0 são negados); a cadeia propaga F{n} e ¬F{n} fecha o ramo.
    body += ["", "# Disjunções para forçar PB", "F1 ˅ G1", "F0 ˅ G0", "¬G1", "¬G0", f"¬F{n}"]
    return write_instance(
        out_dir, "fibonacci", f"fib_{n:02d}",
        [f"Cadeia lógica estilo Fibonacci (N={n})", "F(n) <-> (F(n-1) ^ F(n-2))", "Esperado: INCONSISTENTE"],
        body,
    )


def gen_explosion(out_dir: Path, n: int) -> Path:
    # N disjunções independentes e, ao final, um PHP(3,2) que só se refuta bifurcando:
    # a contradição é reencontrada em cada um dos 2^N ramos, pois nenhuma propagação a antecipa.
    body = [f"P{i} ˅ Q{i}" for i in range(1, n + 1)] + ["", "# Núcleo inconsistente (PHP 3 pombos, 2 casas)", *php_clauses(3, 2, "H")]
    return write_instance(
        out_dir, "estresse", f"pb_exp_{n:02d}",
        [f"Explosão de Bifurcações (PB) - N={n}", f"Causa {n} bifurcações em sequência (2^{n} ramos)", "Esperado: INCONSISTENTE"],
        body,
    )


def generate(out_dir: Path, gen: Callable[[Path, int], Path], sizes: Iterable[int]) -> None:
    for n in sizes:
        print(f"  {gen(out_dir, n)}")


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Gera instâncias para o SolverCsharp.")
    parser.add_argument("families", nargs="*", choices=["php", "fibonacci", "estresse"],
                        help="famílias a gerar (padrão: todas)")
    parser.add_argument("-o", "--out", type=Path, default=DEFAULT_OUT_DIR, help="pasta de saída (padrão: biblioteca/)")
    parser.add_argument("--php", nargs=2, type=int, metavar=("MIN", "MAX"), default=DEFAULT_PHP_RANGE,
                        help="intervalo (inclusivo) de pombos do PHP")
    parser.add_argument("--fib", nargs="+", type=int, default=DEFAULT_FIBONACCI, help="valores de N para fibonacci")
    parser.add_argument("--exp", nargs="+", type=int, default=DEFAULT_EXPLOSION, help="valores de N para estresse")
    return parser.parse_args()


def main() -> None:
    args = parse_args()
    selected = set(args.families) or {"php", "fibonacci", "estresse"}
    out_dir = args.out.resolve()

    if "php" in selected:
        generate(out_dir, gen_php, range(args.php[0], args.php[1] + 1))
    if "fibonacci" in selected:
        generate(out_dir, gen_fibonacci, args.fib)
    if "estresse" in selected:
        generate(out_dir, gen_explosion, args.exp)

    print("Instancias geradas com sucesso!")


if __name__ == "__main__":
    main()
