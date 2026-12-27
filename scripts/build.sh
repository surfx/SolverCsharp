#!/bin/bash
./kill.sh
echo "Compilando projeto em modo Release..."
dotnet build ../SolverCsharp.csproj -c Release
