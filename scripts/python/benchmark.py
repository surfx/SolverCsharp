#!/usr/bin/env python3
# -*- coding: utf-8 -*-

import os
import subprocess
import time
import re
import sys

# ======================================================================
# CONFIGURAÇÕES DE BENCHMARK
# ======================================================================
COOLDOWN_SECONDS = 30    # Tempo de espera (s) para resfriamento de Hardware
FORCE_RECALC = False      # Se True, ignora o cache e executa tudo de novo
# ======================================================================

try:
    import matplotlib.pyplot as plt
    from mpl_toolkits.mplot3d import Axes3D
    import numpy as np
    from matplotlib.animation import FuncAnimation
    HAS_PLOT = True
except ImportError:
    HAS_PLOT = False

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
    log_path = os.path.join(output_dir, f"{instance_name}.log")
    
    # Lógica de Cache: Só executa se não houver log ou se FORCE_RECALC for True
    if os.path.exists(log_path) and not FORCE_RECALC:
        print(f"  [CACHE] {instance_name} carregado de resultados anteriores.")
        return log_path

    run_script = os.path.join(BASE_DIR, "scripts", "run.sh")
    cmd = [run_script, input_file, output_dir, "--no-tree", "--no-logs"]
    
    print(f"  [EXECUTANDO] {instance_name}...")
    try:
        subprocess.run(cmd, capture_output=True, text=True, cwd=os.path.join(BASE_DIR, "scripts"), timeout=600)
        if os.path.exists(log_path):
            print(f"  [AGUARDANDO] {COOLDOWN_SECONDS}s para estabilização térmica...")
            time.sleep(COOLDOWN_SECONDS)
            return log_path
    except Exception as e:
        print(f"  [ERRO] {e}")
    return None

def parse_log(log_path):
    metrics = {"time_ms": 0, "ram_mb": 0.0, "formulas": 0}
    if not log_path or not os.path.exists(log_path): return metrics
        
    with open(log_path, "r", encoding="utf-8") as f:
        content = f.read()
        m_time = re.search(r"Duração:.*\((\d+) ms\)", content)
        if m_time: metrics["time_ms"] = int(m_time.group(1))
        m_ram = re.search(r"Pico de RAM:\s*([\d,.]+)\s*MB", content)
        if m_ram: metrics["ram_mb"] = float(m_ram.group(1).replace(",", "."))
        m_forms = re.search(r"Total de Fórmulas:\s*(\d+)", content)
        if m_forms: metrics["formulas"] = int(m_forms.group(1))
    return metrics

def plot_3d_static(family, data):
    if not HAS_PLOT:
        print("\n[ERRO] Matplotlib/Numpy ausentes. Não foi possível gerar o gráfico.")
        return
    
    os.makedirs(os.path.join(ASSETS_DIR, family), exist_ok=True)
    data = sorted(data, key=lambda x: x["name"])
    
    names = [d["name"] for d in data]
    times = [d["time_ms"] for d in data]
    rams = [d["ram_mb"] for d in data]
    
    fig = plt.figure(figsize=(12, 8))
    ax = fig.add_subplot(111, projection='3d')
    
    x = np.arange(len(names))
    y = np.array(times)
    z = np.array(rams)
    
    # Plotar linha e pontos
    ax.plot(x, y, z, color='darkcyan', marker='o', markersize=8, linewidth=2, label='Performance Trend')
    ax.scatter(x, y, z, color='red', s=50) # Pontos em destaque
    
    # Adicionar projeções no plano XY para facilitar leitura do tempo
    ax.plot(x, y, np.zeros_like(z), color='gray', linestyle='--', alpha=0.5, label='Projeção Tempo')
    
    ax.set_xticks(x)
    ax.set_xticklabels(names, rotation=45, ha='right', fontsize=9)
    ax.set_xlabel('Instância')
    ax.set_ylabel('Tempo (ms)')
    ax.set_zlabel('RAM (MB)')
    ax.set_title(f'Análise de Performance 3D - Família: {family}')
    
    ax.legend()
    ax.grid(True)
    
    # Ajustar ângulo de visão inicial
    ax.view_init(elev=25, azim=-45)
    
    plt.tight_layout()
    plot_path = os.path.join(ASSETS_DIR, family, "performance_3d.png")
    plt.savefig(plot_path, dpi=150)
    print(f"\n[GRÁFICO] Estático (Linhas/Pontos) salvo em: {plot_path}")
    plt.close()

def main():
    families = get_families()
    if not families: return
    
    family = select_family(families)
    family_in_dir = os.path.join(BIB_DIR, family)
    family_out_dir = os.path.join(RES_DIR, family)
    os.makedirs(family_out_dir, exist_ok=True)
    
    instances = sorted([f for f in os.listdir(family_in_dir) if os.path.isfile(os.path.join(family_in_dir, f))])
    
    results = []
    print(f"\nAnalisando família: {family}")
    
    for inst in instances:
        log_path = run_solver(os.path.join(family_in_dir, inst), family_out_dir)
        if log_path:
            metrics = parse_log(log_path)
            metrics["name"] = inst
            results.append(metrics)
            print(f"    -> Dados obtidos: {metrics['time_ms']}ms | {metrics['ram_mb']}MB")
            
    if results:
        plot_3d_static(family, results)

if __name__ == "__main__":
    main()
