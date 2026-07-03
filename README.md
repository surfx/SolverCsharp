# SolverGemini - Theorem Prover (Tableaux KE)

![](assets/solver.png)

## Exemplo de árvore de Prova

![](assets/arvore_20260703_152610.png)

# Solver

O **SolverGemini** é um demonstrador de teoremas de alto desempenho baseado no sistema de **Tableaux KE**. Ele foi projetado para lidar com árvores de prova massivas através de uma arquitetura de concorrência paralela e otimizações extremas de memória.

## 🚀 Principais Características

-   **Motor Multi-Thread**: Processamento paralelo de ramos utilizando até 32 núcleos lógicos.
-   **Zero-Recursão**: Todos os caminhos críticos (resolução, layout, renderização e stringificação) são 100% iterativos, eliminando riscos de `StackOverflow`.
-   **Padrão Flyweight**: Fórmulas lógicas são imutáveis e compartilhadas em memória, garantindo comparações $O(1)$ por referência.
-   **Interface Híbrida**: Suporte total para Interface Gráfica (GTK# 3) e modo Console (CLI) para processamento em lote.
-   **Early Stopping (Stop-on-SAT)**: Otimização acadêmica que interrompe a prova assim que o primeiro modelo consistente é encontrado.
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
./run.sh <arquivo_entrada.txt> <pasta_de_saida/> [--stop-on-sat]
```

**Parâmetros:**
1.  `<arquivo_entrada.txt>`: O caminho para o arquivo de texto contendo as premissas lógicas (uma por linha). Suporta conectores padrão (`&, |, ->, <->, !`) e símbolos lógicos (`˄, ˅, →, ↔, ¬`).
2.  `<pasta_de_saida/>`: O diretório onde o relatório detalhado de prova (`prova_TIMESTAMP.log`) e a imagem da árvore (`arvore_TIMESTAMP.png`) serão salvos.
3.  `--stop-on-sat` (Opcional): Se ativado, o motor encerra a execução assim que encontrar o primeiro ramo consistente (aberto). Ideal para verificar satisfatibilidade em problemas massivos. Obs: o sistema cria threads por ramos, de forma que ele pode terminar a execução da prova para os ramos em threads.

**Exemplo:**
```bash
./run.sh ../biblioteca/17_matriz_conflito_15.txt /home/user/testes/ --stop-on-sat
```

## 📂 Estrutura do Projeto

-   `code/logic/`: Motor de prova (KE Engine), Logger e gerenciamento de nós.
-   `code/models/`: Definições de Átomos, Conectores e Fábrica Flyweight.
-   `code/parser/`: Analisador sintático de fórmulas.
-   `code/ui/`: Interface GTK e Renderizador Cairo.
-   `biblioteca/`: Exemplos de testes, desde casos lineares até estresse exponencial.
-   `logs/`: Registros detalhados de diagnóstico.

## ⚖️ Regras Lógicas Suportadas

O sistema suporta os conectores:
-   **Conjunção**: `˄` (também `&`)
-   **Disjunção**: `˅` (também `|`)
-   **Implicação**: `→` (também `->`)
-   **Bi-implicação**: `↔` (também `<->`)
-   **Negação**: `¬` (também `~` ou `!`)

---
Desenvolvido como um protótipo de alta fidelidade para estudos de lógica computacional e performance em C#.
