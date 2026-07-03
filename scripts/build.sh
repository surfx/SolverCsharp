#!/bin/bash
./kill.sh
echo "Compilando projeto em modo Release..."
dotnet build ../SolverGemini.csproj -c Release
