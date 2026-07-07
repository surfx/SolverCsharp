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
    print("Por favor, instale pandas, matplotlib e seaborn: pip install pandas matplotlib seaborn")

BASE_DIR = "/mnt/disco_d/projetos/csharp/SolverGemini"
BIB_DIR = os.path.join(BASE_DIR, "biblioteca")
RES_DIR = os.path.join(BASE_DIR, "resultados")
ASSETS_DIR = os.path.join(BASE_DIR, "assets", "graficos")

def get_families():
    fams = []
    if not os.path.exists(BIB_DIR): return fams
    for d in sorted(os.listdir(BIB_DIR)):
        dpath = os.path.join(BIB_DIR, d)
        if os.path.isdir(dpath):
            files = [f for f in os.listdir(dpath) if os.path.isfile(os.path.join(dpath, f))]
            if files: fams.append(d)
    return fams

def select_family(families):
    print("\n=== BENCHMARK SOLVER GEMINI ===")
    for i, f in enumerate(families):
        print(f"{i+1}. {f}")
    
    while True:
        try:
            choice = input(f"\nSelecione a família (1-{len(families)}) ou 'q': ")
            if choice.lower() == 'q': sys.exit(0)
            idx = int(choice)
            if 1 <= idx <= len(families): return families[idx-1]
        except ValueError: pass
        print("Opção inválida.")

def run_solver(input_file, output_dir):
    instance_name = os.path.splitext(os.path.basename(input_file))[0]
    run_script = os.path.join(BASE_DIR, "scripts", "run.sh")
    cmd = [run_script, input_file, os.path.abspath(output_dir), "--no-tree", "--no-logs"]
    
    print(f"  [EXECUTANDO] {instance_name}...")
    try:
        subprocess.run(cmd, capture_output=True, text=True, cwd=os.path.join(BASE_DIR, "scripts"), timeout=1800, check=True)
        return True
    except Exception as e:
        print(f"  [ERRO] {e}")
        return False

def plot_graphs(family, df):
    if not HAS_PLOT_LIBS: return
    
    out_dir = os.path.join(ASSETS_DIR, family)
    os.makedirs(out_dir, exist_ok=True)
    
    df.columns = df.columns.str.strip()
    sns.set_theme(style="whitegrid")
    paleta = {"CONSISTENTE": "#2ecc71", "INCONSISTENTE": "#e74c3c"}

    # 1. 2D Performance Scatter
    plt.figure(figsize=(11, 6))
    ax = sns.scatterplot(
        data=df, x="Total_Formulas", y="TempoMs", hue="Resultado",
        size="Nos_Totais", sizes=(100, 600), palette=paleta, edgecolor="black", alpha=0.75,
    )
    
    if df["Total_Formulas"].max() / df["Total_Formulas"].min() > 5:
        plt.xscale("log")
    if df["TempoMs"].max() / df["TempoMs"].min() > 5:
        plt.yscale("log")
    
    ax.xaxis.set_major_formatter(ScalarFormatter())
    ax.yaxis.set_major_formatter(ScalarFormatter())
    
    plt.title(f"Mapeamento de Performance: {family.upper()}", fontsize=14, pad=15, weight="bold")
    plt.xlabel("Total de Fórmulas", fontsize=11)
    plt.ylabel("Tempo de Execução (ms)", fontsize=11)
    plt.legend(bbox_to_anchor=(1.05, 1), loc="upper left", title="Métricas")
    
    top_demoradas = df.nlargest(min(3, len(df)), "TempoMs")
    for _, row in top_demoradas.iterrows():
        plt.annotate(row["Instancia"], (row["Total_Formulas"], row["TempoMs"]),
                     textcoords="offset points", xytext=(0, 20), ha="center", fontsize=9, weight="bold",
                     arrowprops=dict(arrowstyle="->", color="black", lw=0.5))
    
    plt.tight_layout()
    plt.savefig(os.path.join(out_dir, "performance_formulas_tempo.png"))
    plt.close()

    # 2. Comparativo de Linhas
    plt.figure(figsize=(12, 6))
    ax1 = plt.gca()
    ax2 = ax1.twinx()
    ax3 = ax1.twinx()
    ax3.spines['right'].set_position(('outward', 60))

    x = df['Instancia']
    l1, = ax1.plot(x, df['TempoMs'], color='tab:blue', marker='o', label='Tempo (ms)', linewidth=2)
    l2, = ax2.plot(x, df['RAM_Pico_MB'], color='tab:red', marker='s', label='RAM (MB)', linewidth=2)
    l3, = ax3.plot(x, df['Bifurcacoes_PB'], color='tab:green', marker='^', label='PB', linewidth=2)

    ax1.set_ylabel('Tempo (ms)', color='tab:blue', weight='bold')
    ax2.set_ylabel('RAM (MB)', color='tab:red', weight='bold')
    ax3.set_ylabel('Bifurcações (PB)', color='tab:green', weight='bold')
    
    ax1.set_xticks(range(len(x)))
    ax1.set_xticklabels(x, rotation=45, ha='right')
    
    lines = [l1, l2, l3]
    ax1.legend(lines, [l.get_label() for l in lines], loc='upper left')
    plt.title(f"Comparativo de Escalonamento: {family.upper()}", fontsize=14, weight="bold")
    plt.tight_layout()
    plt.savefig(os.path.join(out_dir, "comparativo_linhas_metricas.png"))
    plt.close()

    # 3. 3D COM LEGENDA (Rótulos de Instância)
    fig = plt.figure(figsize=(12, 8))
    ax = fig.add_subplot(111, projection="3d")
    valores_c = df["Resultado"].map({"CONSISTENTE": 0, "INCONSISTENTE": 1})
    
    # +0.1 e +1 evitam log(0)
    x_data = np.log10(df["Total_Formulas"] + 0.1)
    y_data = np.log10(df["Regras_PB"] + 1)
    z_data = np.log10(df["TempoMs"] + 0.1)

    ax.scatter(x_data, y_data, z_data,
               c=valores_c, cmap="RdYlGn_r", s=df["Nos_Totais"].clip(lower=20, upper=500) * 2, edgecolor="black", alpha=0.8)
    
    # Adicionando rótulos de texto no espaço 3D para cada ponto
    for i in range(len(df)):
        ax.text(x_data.iloc[i], y_data.iloc[i], z_data.iloc[i], df['Instancia'].iloc[i], size=8, zorder=1, color='black')
        # Linha vertical de projeção
        ax.plot([x_data.iloc[i], x_data.iloc[i]], [y_data.iloc[i], y_data.iloc[i]], [min(z_data), z_data.iloc[i]], 
                color="gray", linestyle="--", alpha=0.3)

    ax.set_title(f"Dispersão 3D: {family.upper()}", fontsize=14, pad=20, weight="bold")
    ax.set_xlabel("Log10(Fórmulas)"); ax.set_ylabel("Log10(PB+1)"); ax.set_zlabel("Log10(Tempo ms)")
    ax.view_init(elev=25, azim=-45)
    plt.tight_layout()
    plt.savefig(os.path.join(out_dir, "analise_3d_complexidade.png"))
    plt.close()
    print(f"\n[SUCESSO] Gráficos gerados em {out_dir}")

def main():
    families = sorted([d for d in os.listdir(BIB_DIR) if os.path.isdir(os.path.join(BIB_DIR, d))])
    if not families: return
    family = select_family(families)
    
    in_dir, out_dir = os.path.join(BIB_DIR, family), os.path.join(RES_DIR, family)
    csv_path = os.path.join(out_dir, "data", "results.csv")
    
    existing_instances = []
    if os.path.exists(csv_path):
        try:
            temp_df = pd.read_csv(csv_path, sep=';', decimal='.')
            existing_instances = temp_df['Instancia'].tolist()
        except: pass

    instances = sorted([f for f in os.listdir(in_dir) if os.path.isfile(os.path.join(in_dir, f))])
    print(f"\nProcessando Família: {family}")
    
    processed_count = 0
    for inst in instances:
        name = os.path.splitext(inst)[0]
        log_path = os.path.join(out_dir, "logs", f"{name}.log")
        if os.path.exists(log_path) and name in existing_instances:
            print(f"  [SKIPPED] {name}")
            continue
        if run_solver(os.path.join(in_dir, inst), out_dir):
            processed_count += 1

    if processed_count > 0: time.sleep(1)
    
    if os.path.exists(csv_path):
        df = pd.read_csv(csv_path, sep=';', decimal='.')
        df['sort_key'] = df['Instancia'].apply(lambda x: instances.index(f"{x}") if f"{x}" in instances else 999)
        df = df.sort_values('sort_key').drop('sort_key', axis=1)
        plot_graphs(family, df)
    else:
        print(f"\n[ERRO] CSV não encontrado.")

if __name__ == "__main__":
    main()
