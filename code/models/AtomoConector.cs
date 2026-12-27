using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace SolverCsharp.code.models
{
    public class Atomo
    {
        public string Nome { get; }

        public Atomo(string nome)
        {
            this.Nome = nome;
        }
    }

    // Conector binário (E, OU, IMPLICA, BIIMPLICA) ou negação (NAO), que usa apenas Esquerda
    public class Conector
    {
        public ESimbolo Simbolo { get; }
        public AtomoConector Esquerda { get; }
        public AtomoConector? Direita { get; }

        public Conector(ESimbolo simb, AtomoConector esq, AtomoConector? dir)
        {
            this.Simbolo = simb;
            this.Esquerda = esq;
            this.Direita = dir;
        }
    }

    public class AtomoConector
    {
        private static int _nextId = 1;
        public int Id { get; } = Interlocked.Increment(ref _nextId);

        public Atomo? AtomoProp { get; }
        public Conector? ConectorProp { get; }

        public bool IsAtomo => this.AtomoProp != null;
        public bool IsConector => this.ConectorProp != null;
        public bool IsNegacao => this.ConectorProp?.Simbolo == ESimbolo.NAO;
        public bool IsBinario => this.IsConector && !this.IsNegacao;

        private string? _cachedString;

        public AtomoConector(Atomo atomo) => this.AtomoProp = atomo;
        public AtomoConector(Conector conector) => this.ConectorProp = conector;

        public override string ToString()
        {
            if (this._cachedString != null) return this._cachedString;

            var sb = new StringBuilder();
            var stack = new Stack<object>();
            stack.Push(this);

            while (stack.Count > 0)
            {
                var cur = stack.Pop();
                if (cur is string s) sb.Append(s);
                else if (cur is AtomoConector ac)
                {
                    if (ac.IsAtomo) sb.Append(ac.AtomoProp!.Nome);
                    else if (ac.IsNegacao)
                    {
                        sb.Append("¬");
                        stack.Push(ac.ConectorProp!.Esquerda);
                    }
                    else
                    {
                        var c = ac.ConectorProp!;
                        sb.Append("(");
                        stack.Push(")");
                        stack.Push(c.Direita!);
                        stack.Push(GetSymbolString(c.Simbolo));
                        stack.Push(c.Esquerda);
                    }
                }
            }
            return this._cachedString = sb.ToString();
        }

        private static string GetSymbolString(ESimbolo s) => s switch
        {
            ESimbolo.E => " ˄ ",
            ESimbolo.OU => " ˅ ",
            ESimbolo.IMPLICA => " → ",
            ESimbolo.BIIMPLICA => " ↔ ",
            _ => " ? "
        };

        // Identidade por Referência (Flyweight Garantido)
        public override bool Equals(object? obj) => ReferenceEquals(this, obj);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
    }

    public static class FormulaFactory
    {
        private static readonly ConcurrentDictionary<string, AtomoConector> _atoms = new();
        private static readonly ConcurrentDictionary<(ESimbolo, AtomoConector, AtomoConector), AtomoConector> _conectors = new();
        private static readonly ConcurrentDictionary<AtomoConector, AtomoConector> _negacoes = new();

        public static AtomoConector GetAtomo(string nome)
        {
            return _atoms.GetOrAdd(nome, n => new AtomoConector(new Atomo(n)));
        }

        public static AtomoConector GetConector(ESimbolo simb, AtomoConector esq, AtomoConector dir)
        {
            return _conectors.GetOrAdd((simb, esq, dir), k => new AtomoConector(new Conector(k.Item1, k.Item2, k.Item3)));
        }

        // Negação explícita: não colapsa ¬¬X, para o log refletir exatamente o que foi digitado
        public static AtomoConector GetNegacao(AtomoConector f)
        {
            return _negacoes.GetOrAdd(f, x => new AtomoConector(new Conector(ESimbolo.NAO, x, null)));
        }
    }
}
