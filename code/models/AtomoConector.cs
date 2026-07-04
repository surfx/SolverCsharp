using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace SolverGemini.code.models
{
    public class Atomo
    {
        public string Nome { get; }
        public int NumeroNegados { get; }

        public Atomo(string nome, int negados)
        {
            Nome = nome;
            NumeroNegados = negados % 2;
        }
    }

    public class Conector
    {
        public ESimbolo Simbolo { get; }
        public AtomoConector Esquerda { get; }
        public AtomoConector Direita { get; }
        public int NumeroNegados { get; }

        public Conector(ESimbolo simb, AtomoConector esq, AtomoConector dir, int neg)
        {
            Simbolo = simb;
            Esquerda = esq;
            Direita = dir;
            NumeroNegados = neg % 2;
        }
    }

    public class AtomoConector
    {
        private static int _nextId = 1;
        public int Id { get; } = Interlocked.Increment(ref _nextId);
        
        public Atomo? AtomoProp { get; }
        public Conector? ConectorProp { get; }

        public bool IsAtomo => AtomoProp != null;
        public bool IsConector => ConectorProp != null;
        public bool IsNegado => IsAtomo ? (AtomoProp!.NumeroNegados % 2 != 0) : (ConectorProp!.NumeroNegados % 2 != 0);

        private string? _cachedString;

        public AtomoConector(Atomo atomo) => AtomoProp = atomo;
        public AtomoConector(Conector conector) => ConectorProp = conector;

        public override string ToString()
        {
            if (_cachedString != null) return _cachedString;

            var sb = new StringBuilder();
            var stack = new Stack<object>();
            stack.Push(this);

            while (stack.Count > 0)
            {
                var cur = stack.Pop();
                if (cur is string s) sb.Append(s);
                else if (cur is AtomoConector ac)
                {
                    if (ac.IsNegado) sb.Append("¬");
                    if (ac.IsAtomo) sb.Append(ac.AtomoProp!.Nome);
                    else
                    {
                        var c = ac.ConectorProp!;
                        sb.Append("(");
                        stack.Push(")");
                        stack.Push(c.Direita);
                        stack.Push(GetSymbolString(c.Simbolo));
                        stack.Push(c.Esquerda);
                    }
                }
            }
            return _cachedString = sb.ToString();
        }

        private string GetSymbolString(ESimbolo s) => s switch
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

        public AtomoConector GetNegatedCopy() => FormulaFactory.Negate(this);
        
        public void Normalize() { /* Imutável, normalizado na fábrica */ }
    }

    public static class FormulaFactory
    {
        private static readonly ConcurrentDictionary<(string, int), AtomoConector> _atoms = new();
        private static readonly ConcurrentDictionary<(ESimbolo, AtomoConector, AtomoConector, int), AtomoConector> _conectors = new();

        public static AtomoConector GetAtomo(string nome, int neg = 0)
        {
            int n = neg % 2;
            return _atoms.GetOrAdd((nome, n), k => new AtomoConector(new Atomo(k.Item1, k.Item2)));
        }

        public static AtomoConector GetConector(ESimbolo simb, AtomoConector esq, AtomoConector dir, int neg = 0)
        {
            int n = neg % 2;
            return _conectors.GetOrAdd((simb, esq, dir, n), k => new AtomoConector(new Conector(k.Item1, k.Item2, k.Item3, k.Item4)));
        }

        public static AtomoConector Negate(AtomoConector f)
        {
            if (f.IsAtomo) return GetAtomo(f.AtomoProp!.Nome, f.AtomoProp.NumeroNegados + 1);
            var c = f.ConectorProp!;
            return GetConector(c.Simbolo, c.Esquerda, c.Direita, c.NumeroNegados + 1);
        }
    }
}
