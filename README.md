# SolverGemini - Theorem Prover (Tableaux KE)

![](assets/solver.png)

## Exemplo de árvore de Prova

![](assets/arvore_20260703_152610.png)

# Solver

O **SolverGemini** é um demonstrador de teoremas de alto desempenho baseado no sistema de **Tableaux KE**. Ele foi projetado para lidar com árvores de prova massivas através de uma arquitetura de concorrência paralela e otimizações extremas de memória.

## 🚀 Principais Características

-   **Motor Multi-Thread Otimizado**: Processamento paralelo de ramos utilizando até 32 núcleos lógicos. Resolve problemas complexos como o **PHP 08-07** (650k+ fórmulas) em apenas ~2 segundos.
-   **Log de Alta Performance**: Sistema de log assíncrono via `BlockingCollection` com desvio automático para o **RAM Disk** do sistema (`/tmp` no Linux), evitando gargalos de I/O em HDDs convencionais.
-   **Zero-Recursão**: Todos os caminhos críticos (resolução, layout, renderização e stringificação) são 100% iterativos, eliminando riscos de `StackOverflow`.
-   **Padrão Flyweight**: Fórmulas lógicas são imutáveis e compartilhadas em memória, garantindo comparações $O(1)$ por referência.
-   **Interface Híbrida**: Suporte total para Interface Gráfica (GTK# 3) e modo Console (CLI) para processamento em lote.
-   **Modos de Execução Avançados**:
    -   **Early Stopping (Stop-on-SAT)**: Interrompe a prova assim que o primeiro modelo consistente é encontrado.
    -   **Silent Mode (--no-logs)**: Desativa logs massivos de depuração para ganho máximo de performance e economia de disco.
-   **Visualização Interativa**: Desenho da árvore via Cairo com suporte a Panning, Zoom e exportação em PNG de alta resolução.

## 🛠️ Requisitos

-   **SDK .NET 10.0** ou superior.
-   **GTK# 3** instalado no sistema.
-   **Cairo** para renderização gráfica.

## 🏃 Como Executar

### Interface Gráfica (GUI)
Para abrir a janela interativa:
```bash
cd scripts/
./run.sh
```

### Modo Console (CLI)
Para processar arquivos grandes e exportar resultados automaticamente:
```bash
./run.sh <arquivo_entrada> <pasta_saida> [--stop-on-sat] [--no-logs]
```

**Parâmetros:**
1.  `<arquivo_entrada>`: O caminho para o arquivo contendo as premissas lógicas. Suporta conectores padrão (`&, |, ->, <->, !`) e símbolos lógicos (`˄, ˅, →, ↔, ¬`).
2.  `<pasta_saida>`: O diretório onde o relatório detalhado de prova (`prova_TIMESTAMP.log`) e a imagem da árvore (`arvore_TIMESTAMP.png`) serão salvos.
3.  `--stop-on-sat` (Opcional): Se ativado, o motor encerra a execução assim que encontrar o primeiro ramo consistente (aberto).
4.  `--no-logs` (Opcional): Desativa a geração de arquivos de log de diagnóstico durante a execução para performance máxima.

**Exemplo:**
```bash
./run.sh ../biblioteca/complexo/15_matriz_conflito_15 /home/user/testes/ --no-logs
```

## 📂 Estrutura do Projeto

-   `code/logic/`: Motor de prova (KE Engine), Logger e gerenciamento de nós.
-   `code/models/`: Definições de Átomos, Conectores e Fábrica Flyweight.
-   `code/parser/`: Analisador sintático de fórmulas.
-   `code/ui/`: Interface GTK e Renderizador Cairo.
-   `biblioteca/`: Exemplos de testes organizados por famílias (PHP, Fibonacci, etc).
-   `logs/`: Registros detalhados de diagnóstico (redirecionados para o diretório temporário do sistema).

## ⚖️ Regras Lógicas Suportadas

O sistema suporta os conectores:
-   **Conjunção**: `˄` (também `&`)
-   **Disjunção**: `˅` (também `|`)
-   **Implicação**: `→` (também `->`)
-   **Bi-implicação**: `↔` (também `<->`)
-   **Negação**: `¬` (também `~` ou `!`)

---
Desenvolvido como um protótipo de alta fidelidade para estudos de lógica computacional e performance em C#.
