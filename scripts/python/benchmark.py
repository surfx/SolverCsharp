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
    from matplotlib.ticker import ScalarFormatter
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

def run_solver(input_file, output_dir, label):
    instance_name = os.path.splitext(os.path.basename(input_file))[0]
    cmd = [os.path.join(SCRIPTS_DIR, "run.sh"), input_file, os.path.abspath(output_dir), "--no-tree", "--no-logs"]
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

def plot_graphs(family, df):
    if not HAS_PLOT_LIBS: return
    out_dir = os.path.join(ASSETS_DIR, family)
    os.makedirs(out_dir, exist_ok=True)
    df.columns = df.columns.str.strip()
    sns.set_theme(style="whitegrid")
    paleta = {"CONSISTENTE": "#2ecc71", "INCONSISTENTE": "#e74c3c"}

    # 1. 2D Performance Scatter
    plt.figure(figsize=(11, 6))
    ax = sns.scatterplot(data=df, x="Total_Formulas", y="TempoMs", hue="Resultado", size="Nos_Totais", sizes=(100, 600), palette=paleta, edgecolor="black", alpha=0.75)
    ax.xaxis.set_major_formatter(ScalarFormatter()); ax.yaxis.set_major_formatter(ScalarFormatter())
    plt.title(f"Performance: {family.upper()}"); plt.tight_layout()
    plt.savefig(os.path.join(out_dir, "performance_formulas_tempo.png")); plt.close()

    # 2. Comparativo Linhas
    plt.figure(figsize=(12, 6))
    ax1 = plt.gca(); ax2, ax3 = ax1.twinx(), ax1.twinx()
    ax3.spines['right'].set_position(('outward', 60))
    x = df['Instancia']
    ax1.plot(x, df['TempoMs'], color='tab:blue', marker='o', label='Tempo')
    ax2.plot(x, df['RAM_Pico_MB'], color='tab:red', marker='s', label='RAM')
    ax3.plot(x, df['Bifurcacoes_PB'], color='tab:green', marker='^', label='PB')
    ax1.set_xticks(range(len(x))); ax1.set_xticklabels(x, rotation=45, ha='right')
    plt.title(f"Linhas: {family.upper()}"); plt.tight_layout()
    plt.savefig(os.path.join(out_dir, "comparativo_linhas_metricas.png")); plt.close()

    # 3. 3D com Labels
    fig = plt.figure(figsize=(12, 8)); ax = fig.add_subplot(111, projection="3d")
    x_d, y_d, z_d = np.log10(df["Total_Formulas"]+0.1), np.log10(df["Regras_PB"]+1), np.log10(df["TempoMs"]+0.1)
    ax.scatter(x_d, y_d, z_d, c=df["Resultado"].map({"CONSISTENTE": 0, "INCONSISTENTE": 1}), cmap="RdYlGn_r", s=df["Nos_Totais"].clip(lower=20, upper=500)*2, edgecolor="black")
    for i in range(len(df)): ax.text(x_d.iloc[i], y_d.iloc[i], z_d.iloc[i], df['Instancia'].iloc[i], size=8)
    plt.title(f"3D: {family.upper()}"); plt.savefig(os.path.join(out_dir, "analise_3d_complexidade.png")); plt.close()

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
