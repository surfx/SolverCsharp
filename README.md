# SolverGemini - Theorem Prover (Tableaux KE)

<div align="center">
  <img src="assets/solver.png" alt="SolverGemini Logo" width="200"/>
  <p><i>Provador de teoremas de alta performance baseado em Tableaux KE com aceleração por GPU.</i></p>
</div>

---

## 🚀 Sobre o Projeto

O **SolverGemini** é um demonstrador de teoremas avançado para lógica proposicional, implementando o sistema de **Tableaux KE** (Kalmár-Entscheidungsproblem). Diferente dos métodos de Tableaux tradicionais, o KE minimiza a redundância através da regra de *Princípio de Bivalência* (PB), tornando-o significativamente mais eficiente para problemas complexos.

O projeto foi desenvolvido com foco em **performance extrema**, utilizando processamento paralelo massivo e computação em GPU para detecção de conflitos e fechamento de ramos.

## ✨ Principais Características

- **Motor KE Otimizado**: Implementação fiel das regras lineares e de eliminação do sistema KE.
- **Paralelismo de Ramos**: Processamento assíncrono de diferentes ramos da árvore de prova.
- **Aceleração por GPU (ILGPU/CUDA)**: Kernel customizado para verificação ultra-rápida de contradições em ramos profundos.
- **Visualização de Alta Fidelidade**: Geração automática de diagramas da árvore de prova utilizando a biblioteca Cairo.
- **Métricas de Hardware em Tempo Real**: Monitoramento de carga de CPU, uso de VRAM e temperatura durante a execução.
- **Benchmarks 3D**: Scripts Python integrados para gerar gráficos de performance tridimensionais (Complexidade vs Tempo vs Memória).

## 🛠️ Stack Tecnológica

- **Linguagem**: C# 13 (.NET 10.0)
- **Interface Gráfica**: Avalonia UI 11
- **Processamento GPU**: ILGPU 1.5.3 (CUDA)
- **Renderização**: Cairo Graphics
- **Análise de Dados**: Python 3.10+ (Matplotlib, NumPy)

## 📂 Estrutura da Biblioteca de Problemas (`/biblioteca`)

O projeto inclui uma vasta gama de instâncias para teste, organizadas por complexidade:

- `basico/`: Regras fundamentais (Modus Ponens, De Morgan).
- `complexo/`: Fórmulas com alta taxa de bifurcação e dependências.
- `estresse/`: Problemas de explosão exponencial (Pigeonhole Principle).
- `fibonacci/`: Instâncias baseadas na estrutura de crescimento de Fibonacci.
- `php/`: Desafios clássicos do *Pigeonhole Principle* para testar limites do solver.

## 🏃 Como Utilizar

### 🖥️ Modo Interface Gráfica (GUI)
Para uma experiência interativa com visualização da árvore em tempo real:
```bash
./scripts/run.sh
```

### ⌨️ Modo Linha de Comando (CLI)
Ideal para processamento em lote e integração com pipelines:
```bash
./scripts/run.sh <arquivo_entrada> <pasta_saida> [opções]
```

**Opções disponíveis:**
- `--no-logs`: Desativa a escrita de arquivos de log detalhados.
- `--no-tree`: Pula a etapa de renderização da imagem (ganho de performance).
- `--stop-on-sat`: Interrompe a busca ao encontrar o primeiro modelo consistente.

### 📊 Automação e Benchmarks
O sistema conta com ferramentas de análise de performance em `/scripts/python`:

1. **Gerar Novas Instâncias**:
   ```bash
   python3 scripts/python/gen_instances.py
   ```
2. **Executar Benchmark e Gráficos 3D**:
   ```bash
   cd scripts/python
   ../../venv/bin/python3 benchmark.py
   ```
   *Os resultados são salvos em `assets/graficos/` como GIFs animados e PNGs.*

## 📸 Exemplo de Saída

Abaixo, um exemplo de árvore gerada pelo solver para uma fórmula de média complexidade:

![](assets/arvore_20260703_152610.png)

---
*Desenvolvido como um protótipo de alta fidelidade para pesquisa em Lógica Computacional e Otimização de Sistemas de Prova.*
