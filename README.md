# SolverCsharp - Theorem Prover (Tableaux KE)

<div align="center">
  <img src="assets/solver.png" alt="SolverCsharp Logo" width="200"/>
  <p><i>Provador de teoremas de alta performance baseado em Tableaux KE.</i></p>
</div>

---

## 🚀 Sobre o Projeto

O **SolverCsharp** é um demonstrador de teoremas avançado para lógica proposicional, implementando o sistema de **Tableaux KE** (proposto por Mondadori e D'Agostino). Diferente dos métodos de Tableaux tradicionais, o KE minimiza a redundância através da regra de *Princípio de Bivalência* (PB), tornando-o significativamente mais eficiente para problemas complexos.

## ✨ Principais Características

- **Motor KE Otimizado**: Implementação fiel das regras lineares e de eliminação do sistema KE.
- **Fórmulas Assinadas (`T X` / `F X`)**: o motor trabalha com sinal real; `¬` é um operador explícito (sem simplificar `¬¬`), e os passos da prova são exibidos assinados. Linhas sem sinal valem `T`. Regressão: `scripts/regressao.sh` (compara com `scripts/regressao_esperado.txt`).
- **Padrão Flyweight (interning)**: Átomos, negações e conectores são internados em `FormulaFactory` (a tabela é limpa a cada prova); o sinal T/F fica fora do objeto. As derivações são memoizadas por `(fórmula assinada, regra, pais)` (exceto em `--low-memory`, que não deduplica).
- **Prof. Derivação (relatório)**: maior cadeia de justificativas (premissa = 0; derivada = 1 + maior profundidade entre os pais), independente do ramo e do número de passos impressos; difere da Altura Máxima, que mede só as bifurcações.
- **PB analítico**: a bifurcação só ocorre sobre operandos ainda não decididos de fórmulas não cumpridas (`T ˅`, `F ˄`, `T →`, `↔`), reduzindo bastante a árvore.
- **Mecanismo de Checkpoint (Pause/Continue)**: Salva o estado da prova (fronteira de busca e contadores) periodicamente e em interrupções (CTRL+C), permitindo retomar instâncias massivas de onde pararam. O formato é versionado (atual: v4); checkpoints de versões antigas são descartados e a prova recomeça do zero.
- **Heurística de Busca**: o PB escolhe a fórmula pendente de menor tamanho (menos átomos), reduzindo a profundidade da árvore.
- **Modo de pouca memória**: `--low-memory` poda ramos concluídos e permite rodar instâncias que estourariam a RAM (ver CLI).
- **Contadores 64 bits**: nós, bifurcações e regras usam `long`, sem overflow em instâncias com bilhões de nós.
- **Paralelismo de Ramos**: Processamento assíncrono e multithread de diferentes ramos da árvore de prova.
- **Métricas de GPU**: o relatório consulta `nvidia-smi` (quando existir); o fechamento de ramos é feito na CPU (mapa do caminho, O(1)).
- **Testes**: `dotnet test SolverCsharp.Tests` compara o veredito do solver com tabela-verdade em 300 conjuntos aleatórios e verifica a paridade entre o modo normal e o `--low-memory`.
- **Saída Estruturada**: Geração de logs técnicos detalhados e arquivos CSV consolidados para análise estatística.
- **Visualização Seaborn**: Benchmarks automatizados que geram, por família, um gráfico log-log de tempo × fórmulas, um comparativo de barras (tempo, nós, RAM de pico e altura máxima) e uma dispersão 3D (fórmulas, nós, tempo).

## 🛠️ Stack Tecnológica

- **Linguagem**: C# 14 (.NET 10.0)
- **Interface Gráfica**: Avalonia UI 11
- **Análise de Dados**: Python 3.14+ (Seaborn, Pandas, Matplotlib, Rich), com venv criado pelo `uv`

## 📂 Estrutura da Biblioteca de Problemas (`/biblioteca`)

O projeto inclui uma vasta gama de instâncias para teste, organizadas por complexidade:

- `basico/`: Regras fundamentais (Modus Ponens, De Morgan).
- `complexo/`: Fórmulas com alta taxa de bifurcação e instâncias de estresse como a "Matriz de Conflitos".
- `estresse/`: `pb_exp_N`, N pares `Pi ˅ Qi` somados a um núcleo PHP(3,2); a explosão cresce exponencialmente com N.
- `fibonacci/`: `fib_NN`, cadeia `F{i} ↔ (F{i-1} ˄ F{i-2})` com contradição no final; cresce linearmente (bifurcações = N−3).
- `php/`: Desafios do *Pigeonhole Principle* (Princípio da Casa dos Pombos), `php_P_H` (de 2 a 12 pombos), com variáveis `P<pombo>_<casa>`.

As famílias `php`, `fibonacci` e `estresse` são geradas por `scripts/python/gen_instances.py` (`python3 scripts/python/gen_instances.py --help`; ex.: `... php --php 2 8`). As demais são escritas à mão.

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
- `--no-tree`: Aceita por compatibilidade; no CLI a imagem da árvore nunca é gerada.
- `--stop-on-sat`: Interrompe a busca ao encontrar o primeiro modelo consistente.
- `--low-memory`: Descarta cada ramo ao terminá-lo e não guarda a árvore nem as derivações; a RAM fica proporcional ao caminho ativo (ex.: php_09_08 de 3 GB para ~110 MB). Veredito, nós, bifurcações e ramos abertos/fechados são idênticos ao modo normal. Diferenças: `Total_Formulas` conta as fórmulas criadas (sem deduplicação) e o `.log` não traz os passos da prova. Recomendado para PHP 10_09 em diante.

**Códigos de saída:** `0` sucesso; `1` erro (arquivo inexistente, entrada inválida, falha de diretório/CSV ou exceção); `2` argumentos insuficientes.

### 💾 Sistema de Checkpoint
Para pausar uma execução longa, basta pressionar **CTRL+C**. O solver salvará o progresso em `resultados/<familia>/checkpoints/`. Ao rodar o comando novamente para o mesmo arquivo, ele retomará automaticamente. Instâncias que já constam em `resultados/<familia>/data/results.csv` são puladas.

### 📊 Automação e Benchmarks
As ferramentas de análise em `/scripts/python` utilizam os dados do CSV gerado pelo solver:

```bash
cd scripts/python
./benchmark_py.sh
```
O script pergunta a família, roda cada instância que ainda não tem log em `resultados/<familia>/logs/` (as demais aparecem como `[SKIPPED]`; apague o log para reexecutar) e gera os gráficos em `assets/graficos/[familia]/`. Falhas (código de saída ≠ 0) são listadas ao final.

Para instâncias muito grandes use `BENCH_LOW_MEMORY=1 ./benchmark_py.sh` (passa `--low-memory` ao solver). Sem a variável, uma instância morta por falta de RAM (código 137) é repetida automaticamente com `--low-memory`, retomando do checkpoint. O solver salva checkpoint a cada 1 min (substituição atômica do `.ckpt`) e, no modo normal, ao passar de 85% da RAM salva o checkpoint e encerra com código 75 em vez de esperar o OOM-killer.

### 🧰 Outros scripts (`/scripts`)
- `build.sh`: compila em Release. `run.sh`: compila (a menos que `SOLVER_NO_BUILD=1`) e executa. `kill.sh`: encerra processos do solver.
- `monitor.sh`: executa e acompanha uma instância, registrando em `/tmp/solver_monitor.log`.
- `regressao.sh`: roda toda a `biblioteca/` e compara o estado final com `regressao_esperado.txt` (limite `REGRESSAO_TIMEOUT`, padrão 25 s; instâncias lentas como `php_09_08` podem variar entre TIMEOUT e resultado).
- `gen_extra.sh`: gera instâncias extras (PHP via `gen_instances.py` e Steiner).

---
*Desenvolvido como um protótipo de alta fidelidade para pesquisa em Lógica Computacional e Otimização de Sistemas de Prova.*
