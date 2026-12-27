#!/usr/bin/env python3
# -*- coding: utf-8 -*-

import os
import subprocess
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
RES_DIR = os.path.join(BASE_DIR, "resultados")
ASSETS_DIR = os.path.join(BASE_DIR, "assets", "graficos")

def run_solver(input_file, output_dir):
    instance_name = os.path.splitext(os.path.basename(input_file))[0]
    run_script = os.path.join(BASE_DIR, "scripts", "run.sh")
    cmd = [run_script, input_file, os.path.abspath(output_dir), "--no-tree", "--no-logs"]
    
    if HAS_RICH:
        with Progress(
            SpinnerColumn(),
            TextColumn("[bold blue]{task.description}"),
            BarColumn(bar_width=None), # None faz a barra expandir para o width todo
            TextColumn("[progress.percentage]{task.percentage:>3.0f}%"),
            TimeElapsedColumn(),
            console=console
        ) as progress:
            task = progress.add_task(f"Processando {instance_name}", total=None) # total=None cria animação de pulse
            
            try:
                # Iniciamos o processo
                process = subprocess.Popen(cmd, cwd=os.path.join(BASE_DIR, "scripts"), 
                                           stdout=subprocess.DEVNULL, stderr=subprocess.PIPE)
                
                # Enquanto o processo estiver rodando, a barra continuará pulsando
                while process.poll() is None:
                    time.sleep(0.5)
                
                return process.returncode == 0
            except KeyboardInterrupt:
                console.print(f"\n[bold yellow]⚠ Interrupção detectada. O solver salvará um checkpoint.[/]")
                process.terminate()
                sys.exit(0)
    else:
        # Fallback caso Rich não esteja disponível
        print(f"  [EXECUTANDO] {instance_name}...", end="", flush=True)
        start_time = time.time()
        process = subprocess.Run(cmd, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE)
        print(f" Concluído em {int(time.time() - start_time)}s.")
        return process.returncode == 0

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
    choice = input("\nSelecione: ")
    if not choice.isdigit() or int(choice) > len(families): return
    family = families[int(choice)-1]
    
    in_dir, out_dir = os.path.join(BIB_DIR, family), os.path.join(RES_DIR, family)
    csv_path = os.path.join(out_dir, "data", "results.csv")
    
    existing_logs = []
    logs_dir = os.path.join(out_dir, "logs")
    if os.path.exists(logs_dir):
        existing_logs = [os.path.splitext(f)[0] for f in os.listdir(logs_dir) if f.endswith(".log")]

    instances = sorted([f for f in os.listdir(in_dir) if os.path.isfile(os.path.join(in_dir, f))])
    print(f"\nProcessando Família: {family}")
    for inst in instances:
        name = os.path.splitext(inst)[0]
        if name in existing_logs:
            if HAS_RICH: console.print(f"  [grey42][SKIPPED][/] {name}")
            else: print(f"  [SKIPPED] {name}")
            continue
        run_solver(os.path.join(in_dir, inst), out_dir)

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
