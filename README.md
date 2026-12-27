# SolverCsharp - Theorem Prover (Tableaux KE)

<div align="center">
  <img src="assets/solver.png" alt="SolverCsharp Logo" width="200"/>
  <p><i>Provador de teoremas de alta performance baseado em Tableaux KE.</i></p>
</div>

---

## 🚀 Sobre o Projeto

O **SolverCsharp** é um demonstrador de teoremas avançado para lógica proposicional, implementando o sistema de **Tableaux KE** (Kalmár-Entscheidungsproblem). Diferente dos métodos de Tableaux tradicionais, o KE minimiza a redundância através da regra de *Princípio de Bivalência* (PB), tornando-o significativamente mais eficiente para problemas complexos.

## ✨ Principais Características

- **Motor KE Otimizado**: Implementação fiel das regras lineares e de eliminação do sistema KE.
- **Fórmulas Assinadas (`T X` / `F X`)**: o motor trabalha com sinal real; `¬` é um operador explícito (sem simplificar `¬¬`), e os passos da prova são exibidos assinados. Linhas sem sinal valem `T`. Regressão: `scripts/regressao.sh` (compara com `scripts/regressao_esperado.txt`).
- **Padrão Flyweight (interning)**: Átomos, negações e conectores são internados em `FormulaFactory` (a tabela é limpa a cada prova); o sinal T/F fica fora do objeto. As derivações são memoizadas por `(fórmula assinada, regra, pais)`.
- **Prof. Derivação (relatório)**: maior cadeia de justificativas (premissa = 0; derivada = 1 + maior profundidade entre os pais), independente do ramo e do número de passos impressos; difere da Altura Máxima, que mede só as bifurcações.
- **PB analítico**: a bifurcação só ocorre sobre operandos ainda não decididos de fórmulas não cumpridas (`T ˅`, `F ˄`, `T →`, `↔`), reduzindo bastante a árvore.
- **Mecanismo de Checkpoint (Pause/Continue)**: Salva o estado da prova (fronteira de busca) periodicamente e em interrupções (CTRL+C), permitindo retomar instâncias massivas de onde pararam.
- **Heurísticas de Busca**: Seleção inteligente de átomos para bifurcação (PB) baseada em complexidade estrutural, reduzindo a profundidade da árvore.
- **Paralelismo de Ramos**: Processamento assíncrono e multithread de diferentes ramos da árvore de prova.
- **Métricas de GPU**: o relatório consulta `nvidia-smi` (quando existir); o fechamento de ramos é feito na CPU (mapa do caminho, O(1)).
- **Testes**: `dotnet test SolverCsharp.Tests` compara o veredito do solver com tabela-verdade em 300 conjuntos aleatórios.
- **Saída Estruturada**: Geração de logs técnicos detalhados e arquivos CSV consolidados para análise estatística.
- **Visualização Seaborn**: Benchmarks automatizados que geram gráficos 2D (log-log), Boxplots e dispersão 3D de alta qualidade científica.

## 🛠️ Stack Tecnológica

- **Linguagem**: C# 13 (.NET 10.0)
- **Interface Gráfica**: Avalonia UI 11
- **Análise de Dados**: Python 3.14+ (Seaborn, Pandas, Matplotlib)

## 📂 Estrutura da Biblioteca de Problemas (`/biblioteca`)

O projeto inclui uma vasta gama de instâncias para teste, organizadas por complexidade:

- `basico/`: Regras fundamentais (Modus Ponens, De Morgan).
- `complexo/`: Fórmulas com alta taxa de bifurcação e instâncias de estresse como a "Matriz de Conflitos".
- `estresse/`: Problemas de explosão exponencial clássicos.
- `php/`: Desafios do *Pigeonhole Principle* (Princípio da Casa dos Pombos) para testar limites do solver.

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
- `--no-tree`: Pula a etapa de renderização da imagem (essencial para árvores gigantes).
- `--stop-on-sat`: Interrompe a busca ao encontrar o primeiro modelo consistente.

### 💾 Sistema de Checkpoint
Para pausar uma execução longa, basta pressionar **CTRL+C**. O solver salvará o progresso em `resultados/<familia>/checkpoints/`. Ao rodar o comando novamente para o mesmo arquivo, ele retomará automaticamente.

### 📊 Automação e Benchmarks
As ferramentas de análise em `/scripts/python` utilizam os dados do CSV gerado pelo solver:

```bash
cd scripts/python
./benchmark_py.sh
```
*Gera gráficos de performance em `assets/graficos/[familia]/`.*

---
*Desenvolvido como um protótipo de alta fidelidade para pesquisa em Lógica Computacional e Otimização de Sistemas de Prova.*
