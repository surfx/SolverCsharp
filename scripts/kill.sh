#!/bin/bash
echo "Encerrando instâncias do SolverCsharp..."
# apphost (SolverCsharp) e execuções via "dotnet SolverCsharp.dll"; pkill retorna 1 quando não há processo, o que não é erro
pkill -x SolverCsharp
pkill -f "dotnet .*SolverCsharp\.dll"
exit 0
