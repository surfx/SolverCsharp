#!/usr/bin/env python3
# -*- coding: utf-8 -*-

import os
import subprocess
import tempfile
import time
import sys
import numpy as np

try:
    import pandas as pd
    import matplotlib.pyplot as plt
    import seaborn as sns
    from matplotlib.colors import LogNorm
    from mpl_toolkits.mplot3d import Axes3D
    HAS_PLOT_LIBS = True
except ImportError:
    HAS_PLOT_LIBS = False

try:
    from rich.progress import Progress, SpinnerColumn, TextColumn, BarColumn, TimeElapsedColumn
    from rich.console import Console
    HAS_RICH = True
    console = Console()
except ImportError:
    HAS_RICH = False

# Base dir: SolverCsharp root (two levels up from scripts/python/)
BASE_DIR = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
BIB_DIR = os.path.join(BASE_DIR, "biblioteca")
SCRIPTS_DIR = os.path.join(BASE_DIR, "scripts")
RES_DIR = os.path.join(BASE_DIR, "resultados")
ASSETS_DIR = os.path.join(BASE_DIR, "assets", "graficos")

def build_solver():
    """Compila uma única vez; as execuções seguintes usam SOLVER_NO_BUILD/SOLVER_NO_CLEAN."""
    result = subprocess.run([os.path.join(SCRIPTS_DIR, "build.sh")], cwd=SCRIPTS_DIR, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE, text=True)
    if result.returncode != 0:
        print(f"[ERRO] Falha na compilação:\n{result.stderr}")
        sys.exit(1)

OOM_EXIT_CODES = (137, 75)  # 137 = SIGKILL do OOM-killer; 75 = solver parou por RAM quase esgotada (checkpoint salvo)

def run_solver(input_file, output_dir, label, low_memory=None):
    instance_name = os.path.splitext(os.path.basename(input_file))[0]
    cmd = [os.path.join(SCRIPTS_DIR, "run.sh"), input_file, os.path.abspath(output_dir), "--no-tree", "--no-logs"]
    # BENCH_LOW_MEMORY=1 usa o modo de pouca memória do solver (necessário para PHP grande)
    if low_memory is None:
        low_memory = os.environ.get("BENCH_LOW_MEMORY") == "1"
    if low_memory:
        cmd.append("--low-memory")
    env = {**os.environ, "SOLVER_NO_BUILD": "1", "SOLVER_NO_CLEAN": "1"}

    with tempfile.TemporaryFile() as stderr_file:
        process = subprocess.Popen(cmd, cwd=SCRIPTS_DIR, env=env, stdout=subprocess.DEVNULL, stderr=stderr_file)
        try:
            wait_process(process, f"[{label}] Processando {instance_name}")
        except KeyboardInterrupt:
            # o Ctrl+C também chega ao solver (mesmo grupo de processos), que salva o checkpoint
            print("\n⚠ Interrupção detectada. Aguardando o solver salvar o checkpoint...")
            try:
                process.wait(timeout=30)
            except subprocess.TimeoutExpired:
                process.terminate()
            sys.exit(130)

        # falta de RAM no modo normal: retoma (via checkpoint) em modo de pouca memória
        if process.returncode in OOM_EXIT_CODES and not low_memory:
            print(f"  [OOM] {instance_name}: repetindo com --low-memory")
            return run_solver(input_file, output_dir, label, low_memory=True)

        if process.returncode != 0:
            stderr_file.seek(0)
            print(f"  [FALHA] {instance_name} (código {process.returncode}): {stderr_file.read().decode(errors='replace').strip()[-500:]}")
        return process.returncode == 0

def wait_process(process, description):
    if not HAS_RICH:
        start_time = time.time()
        print(f"  [EXECUTANDO] {description}...", end="", flush=True)
        process.wait()
        print(f" Concluído em {int(time.time() - start_time)}s.")
        return
    # sem total conhecido: a barra apenas pulsa enquanto o processo roda
    with Progress(SpinnerColumn(), TextColumn("[bold blue]{task.description}"), BarColumn(bar_width=None), TimeElapsedColumn(), console=console) as progress:
        progress.add_task(description, total=None)
        while process.poll() is None:
            time.sleep(0.5)

PALETA = {"CONSISTENTE": "#2ecc71", "INCONSISTENTE": "#e74c3c"}

def _prepare(df):
    """Cópia com colunas limpas e valores >= 1, para que a escala logarítmica nunca receba zero."""
    df = df.copy()
    df.columns = df.columns.str.strip()
    for col in ("Total_Formulas", "TempoMs", "Nos_Totais", "RAM_Pico_MB"):
        df[col] = df[col].clip(lower=1)
    return df

def _annotate(ax, df, x, y):
    for _, row in df.iterrows():
        ax.annotate(row["Instancia"], (row[x], row[y]), textcoords="offset points", xytext=(6, 6), fontsize=7)

def plot_performance(df, out_dir, family):
    plt.figure(figsize=(11, 6))
    ax = sns.scatterplot(data=df, x="Total_Formulas", y="TempoMs", hue="Resultado", size="Nos_Totais", sizes=(60, 600),
                         size_norm=LogNorm(), palette=PALETA, edgecolor="black", alpha=0.75)
    ax.set_xscale("log"); ax.set_yscale("log")
    _annotate(ax, df, "Total_Formulas", "TempoMs")
    ax.set_xlabel("Total de fórmulas (log)"); ax.set_ylabel("Tempo (ms, log; piso ~5 ms = inicialização)")
    ax.legend(loc="center left", bbox_to_anchor=(1.01, 0.5), title="Resultado / nós totais")
    plt.title(f"Performance: {family.upper()}"); plt.tight_layout()
    plt.savefig(os.path.join(out_dir, "performance_formulas_tempo.png")); plt.close()

def plot_metrics(df, out_dir, family):
    # um painel por métrica (escalas distintas), barras por instância
    metrics = [("TempoMs", "Tempo (ms)", True), ("Nos_Totais", "Nós totais", True),
               ("RAM_Pico_MB", "RAM de pico (MB)", True), ("Altura_Maxima", "Altura máxima da árvore", False)]
    fig, axes = plt.subplots(len(metrics), 1, figsize=(max(10, 0.8 * len(df)), 3 * len(metrics)), sharex=True)
    cores = df["Resultado"].map(PALETA)
    for ax, (col, label, log) in zip(axes, metrics):
        ax.bar(df["Instancia"], df[col], color=cores, edgecolor="black")
        if log: ax.set_yscale("log")
        ax.set_ylabel(label)
    axes[-1].set_xticks(range(len(df))); axes[-1].set_xticklabels(df["Instancia"], rotation=45, ha="right")
    axes[0].set_title(f"Métricas por instância: {family.upper()} (verde = consistente, vermelho = inconsistente)")
    plt.tight_layout()
    plt.savefig(os.path.join(out_dir, "comparativo_metricas.png")); plt.close()

def plot_3d(df, out_dir, family):
    fig = plt.figure(figsize=(12, 8)); ax = fig.add_subplot(111, projection="3d")
    x, y, z = np.log10(df["Total_Formulas"]), np.log10(df["Nos_Totais"]), np.log10(df["TempoMs"])
    # tamanho proporcional ao log dos nós (evita que um valor extremo achate os demais)
    ax.scatter(x, y, z, c=df["Resultado"].map(PALETA), s=40 + 60 * y, edgecolor="black", depthshade=False)
    if len(df) <= 15:
        for i in range(len(df)): ax.text(x.iloc[i], y.iloc[i], z.iloc[i], df["Instancia"].iloc[i], size=7)
    ax.set_xlabel("Log10(Fórmulas)"); ax.set_ylabel("Log10(Nós totais)"); ax.set_zlabel("Log10(Tempo ms)")
    plt.title(f"Dispersão 3D: {family.upper()}"); plt.tight_layout()
    plt.savefig(os.path.join(out_dir, "analise_3d_complexidade.png")); plt.close()

def plot_graphs(family, df):
    if not HAS_PLOT_LIBS: return
    out_dir = os.path.join(ASSETS_DIR, family)
    os.makedirs(out_dir, exist_ok=True)
    df = _prepare(df)
    sns.set_theme(style="whitegrid")
    plot_performance(df, out_dir, family)
    plot_metrics(df, out_dir, family)
    plot_3d(df, out_dir, family)

def main():
    families = sorted([d for d in os.listdir(BIB_DIR) if os.path.isdir(os.path.join(BIB_DIR, d))])
    for i, f in enumerate(families): print(f"{i+1}. {f}")
    choice = input("\nSelecione: ").strip()
    if not choice.isdigit() or not 1 <= int(choice) <= len(families):
        print("Opção inválida.")
        return
    family = families[int(choice)-1]
    
    in_dir, out_dir = os.path.join(BIB_DIR, family), os.path.join(RES_DIR, family)
    csv_path = os.path.join(out_dir, "data", "results.csv")
    
    existing_logs = []
    logs_dir = os.path.join(out_dir, "logs")
    if os.path.exists(logs_dir):
        existing_logs = [os.path.splitext(f)[0] for f in os.listdir(logs_dir) if f.endswith(".log")]

    instances = sorted([f for f in os.listdir(in_dir) if os.path.isfile(os.path.join(in_dir, f))])
    print(f"\nProcessando Família: {family}")
    pending = [i for i in instances if os.path.splitext(i)[0] not in existing_logs]
    if pending: build_solver()
    failures = []
    for pos, inst in enumerate(instances, 1):
        name = os.path.splitext(inst)[0]
        if name in existing_logs:
            if HAS_RICH: console.print(f"  [grey42][SKIPPED][/] {name}")
            else: print(f"  [SKIPPED] {name}")
            continue
        if not run_solver(os.path.join(in_dir, inst), out_dir, f"{pos}/{len(instances)}"):
            failures.append(name)

    if failures:
        print(f"\n{len(failures)} instância(s) falharam: {', '.join(failures)}")

    if os.path.exists(csv_path):
        try:
            df = pd.read_csv(csv_path, sep=';', decimal='.')
            df = df.sort_values(by="Instancia")
            plot_graphs(family, df)
            if HAS_RICH: console.print(f"\n[bold green]✔[/] Gráficos gerados em assets/graficos/{family}")
        except Exception as e:
            if HAS_RICH: console.print(f"\n[bold red]✘ Erro ao gerar gráficos:[/] {e}")

if __name__ == "__main__":
    main()
