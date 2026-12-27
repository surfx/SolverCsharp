#!/bin/bash
cd "$(dirname "${BASH_SOURCE[0]}")" || exit 1
./kill.sh
echo "Compilando projeto em modo Release..."
dotnet build ../SolverCsharp.csproj -c Release
