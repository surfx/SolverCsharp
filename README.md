# SolverGemini - Theorem Prover (Tableaux KE)

![](assets/solver.png)

## Exemplo de arvore de Prova

![](assets/arvore_20260703_152610.png)

# Solver

O **SolverGemini** e um demonstrador de teoremas de alto desempenho baseado no sistema de **Tableaux KE**.

## 🚀 Principais Caracteristicas

- **Motor Multi-Thread Otimizado**: Processamento paralelo de ramos.
- **Aceleracao de Hardware**: Suporte para **NVIDIA RTX 4090** via CUDA.
- **Log de Alta Performance**: Sistema assincrono e bufferizado.
- **Metricas Detalhadas**: Relatorios com CPU, VRAM e carga da GPU.
- **Visualizacao Interativa**: Desenho da arvore via Cairo.

## 🛠️ Requisitos

- **SDK .NET 10.0**
- **GTK# 3** e **Cairo**
- **Python 3.10+**
- **Bibliotecas Python**: `matplotlib`, `numpy`, `pillow`

## 🏃 Como Executar

### Modo CLI
```bash
./run.sh <arquivo_entrada> <pasta_saida> [opcoes]
```

**Opcoes CLI:**
- `--no-logs`: Desativa logs de diagnostico.
- `--no-tree`: Pula a geracao da imagem da arvore.
- `--stop-on-sat`: Para no primeiro modelo consistente.

### Automacao e Benchmarks
1. **Gerador de Instancias**:
```bash
python3 scripts/python/gen_instances.py
```
2. **Benchmark Runner**:
```bash
cd scripts/python
../../venv/bin/python3 benchmark.py
```

## 📂 Estrutura do Projeto

- `code/`: Codigo fonte C#.
- `biblioteca/`: Problemas logicos organizados.
- `scripts/python/`: Automacao e visualizacao.
- `assets/graficos/`: Resultados dos benchmarks (GIFs 3D).

---
Desenvolvido como um prototipo de alta fidelidade para estudos de logica computacional e performance em C#.
