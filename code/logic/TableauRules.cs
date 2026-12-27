using SolverCsharp.code.models;
using System.Collections.Generic;

namespace SolverCsharp.code.logic
{
    // Regras do KE assinado, como funções puras sobre o mapa do caminho (sem estado do solver)
    public static class TableauRules
    {
        // Eliminações possíveis de 'current' como premissa maior (busca direta no mapa) ou como premissa menor (varre as binárias do caminho).
        // Retorna a conclusão e o número da outra fórmula usada; o resultado é um snapshot, então o caminho pode ser alterado depois.
        public static List<(FormulaAssinada Der, int Other)> FindEliminations(TableauFormula current, Dictionary<FormulaAssinada, TableauFormula> path)
        {
            var res = new List<(FormulaAssinada, int)>();

            if (current.Formula.IsBinario) {
                var c = current.Formula.ConectorProp!;
                foreach (var minor in new[] { new FormulaAssinada(false, c.Esquerda), new FormulaAssinada(true, c.Esquerda),
                                              new FormulaAssinada(false, c.Direita!), new FormulaAssinada(true, c.Direita!) }) {
                    if (!path.TryGetValue(minor, out var m)) continue;
                    var der = GetBinary(current.Assinada, minor);
                    if (der != null) res.Add((der.Value, m.Number));
                }
            }

            foreach (var major in path.Values) {
                if (!major.Formula.IsBinario) continue;
                var der = GetBinary(major.Assinada, current.Assinada);
                if (der != null) res.Add((der.Value, major.Number));
            }
            return res;
        }

        // PB analítico (KE): escolhe uma subfórmula ainda não decidida de uma fórmula não cumprida; sem alvo, o ramo está saturado (aberto)
        public static (AtomoConector Target, TableauFormula Source)? FindSplitTarget(Dictionary<FormulaAssinada, TableauFormula> path)
        {
            (AtomoConector, TableauFormula)? best = null;
            int bestSize = int.MaxValue;

            foreach (var f in path.Values) {
                if (!f.Formula.IsBinario || f.Formula.AtomCount >= bestSize) continue;

                var target = GetPendingOperand(f.Assinada, path);
                if (target == null) continue;

                best = (target, f);
                bestSize = f.Formula.AtomCount;
            }
            return best;
        }

        // Operando a decidir numa fórmula binária ainda não cumprida (T ˅, F ˄, T → e ↔); as regras lineares já foram expandidas
        public static AtomoConector? GetPendingOperand(FormulaAssinada s, Dictionary<FormulaAssinada, TableauFormula> path)
        {
            var c = s.Formula.ConectorProp!;
            var esq = c.Esquerda;
            var dir = c.Direita!;

            bool Has(bool sinal, AtomoConector x) => path.ContainsKey(new FormulaAssinada(sinal, x));
            bool Decided(AtomoConector x) => Has(true, x) || Has(false, x);

            bool fulfilled;
            switch (c.Simbolo) {
                case ESimbolo.OU when s.Sinal: fulfilled = Has(true, esq) || Has(true, dir); break;
                case ESimbolo.E when !s.Sinal: fulfilled = Has(false, esq) || Has(false, dir); break;
                case ESimbolo.IMPLICA when s.Sinal: fulfilled = Has(false, esq) || Has(true, dir); break;
                case ESimbolo.BIIMPLICA: fulfilled = Decided(esq) && Decided(dir); break;
                default: return null;
            }

            if (fulfilled) return null;
            return !Decided(esq) ? esq : (Decided(dir) ? null : dir);
        }

        // Regras lineares (alfa) assinadas: T ¬A → F A, F ¬A → T A, T A˄B → T A, T B, F A˅B → F A, F B, F A→B → T A, F B
        public static List<FormulaAssinada> GetLinear(FormulaAssinada s)
        {
            var res = new List<FormulaAssinada>();
            if (!s.Formula.IsConector) return res;

            var c = s.Formula.ConectorProp!;
            if (c.Simbolo == ESimbolo.NAO) {
                res.Add(new FormulaAssinada(!s.Sinal, c.Esquerda));
            } else if (c.Simbolo == ESimbolo.E && s.Sinal) {
                res.Add(new FormulaAssinada(true, c.Esquerda)); res.Add(new FormulaAssinada(true, c.Direita!));
            } else if (c.Simbolo == ESimbolo.OU && !s.Sinal) {
                res.Add(new FormulaAssinada(false, c.Esquerda)); res.Add(new FormulaAssinada(false, c.Direita!));
            } else if (c.Simbolo == ESimbolo.IMPLICA && !s.Sinal) {
                res.Add(new FormulaAssinada(true, c.Esquerda)); res.Add(new FormulaAssinada(false, c.Direita!));
            }
            return res;
        }

        // Regras de eliminação do KE assinado: fórmula composta s1 + fórmula assinada s2 (premissa menor) => conclusão
        public static FormulaAssinada? GetBinary(FormulaAssinada s1, FormulaAssinada s2)
        {
            if (!s1.Formula.IsBinario) return null;

            var c = s1.Formula.ConectorProp!;
            var esq = c.Esquerda;
            var dir = c.Direita!;

            switch (c.Simbolo) {
                case ESimbolo.OU when s1.Sinal:
                    if (s2 == new FormulaAssinada(false, esq)) return new FormulaAssinada(true, dir);
                    if (s2 == new FormulaAssinada(false, dir)) return new FormulaAssinada(true, esq);
                    return null;
                case ESimbolo.E when !s1.Sinal:
                    if (s2 == new FormulaAssinada(true, esq)) return new FormulaAssinada(false, dir);
                    if (s2 == new FormulaAssinada(true, dir)) return new FormulaAssinada(false, esq);
                    return null;
                case ESimbolo.IMPLICA when s1.Sinal:
                    if (s2 == new FormulaAssinada(true, esq)) return new FormulaAssinada(true, dir);
                    if (s2 == new FormulaAssinada(false, dir)) return new FormulaAssinada(false, esq);
                    return null;
                case ESimbolo.BIIMPLICA:
                    if (s2.Formula == esq) return new FormulaAssinada(s1.Sinal == s2.Sinal, dir);
                    if (s2.Formula == dir) return new FormulaAssinada(s1.Sinal == s2.Sinal, esq);
                    return null;
                default:
                    return null;
            }
        }
    }
}
