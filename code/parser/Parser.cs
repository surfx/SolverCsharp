using SolverCsharp.code.models;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System;

namespace SolverCsharp.code.parser
{
    public class ItemList
    {
        public char? Negacao { get; set; }
        public ESimbolo? Simbolo { get; set; }
        public AtomoConector? AtomoConectorProp { get; set; }
    }

    public static class Parser
    {
        private static readonly string[] Conectores = { "˄", "˅", "→", "↔" };
        private static readonly Regex SinalRegex = new(@"^([TF])\s+(?![˄˅→↔&|<]|-)(.+)$", RegexOptions.Compiled);
        private const char SimboloNegado = '\u00AC';

        // Aceita fórmulas assinadas ("T X" = X verdadeira, "F X" = X falsa). Sem sinal, a linha é premissa verdadeira (T).
        // "F → G" continua sendo o átomo F implicando G.
        // Duplicatas são mantidas (o solver as ignora e o relatório as sinaliza); linhas inválidas vão para 'erros' em vez de sumirem em silêncio
        public static List<FormulaAssinada> ParseMulti(string entrada, List<string>? erros = null)
        {
            var result = new List<FormulaAssinada>();
            if (string.IsNullOrWhiteSpace(entrada)) return result;
            
            var lines = entrada.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                var texto = RemoverComentario(lines[i]);
                if (texto.Length == 0) continue;

                var f = ParseLinhaAssinada(texto);
                if (f == null) erros?.Add($"Linha {i + 1}: '{texto}'");
                else result.Add(f.Value);
            }
            return result;
        }

        private static string RemoverComentario(string linha)
        {
            int commentIndex = linha.IndexOf('#');
            return (commentIndex != -1 ? linha.Substring(0, commentIndex) : linha).Trim();
        }

        private static FormulaAssinada? ParseLinhaAssinada(string texto)
        {
            var match = SinalRegex.Match(texto);
            var formula = Parse(match.Success ? match.Groups[2].Value : texto);
            if (formula == null) return null;

            return new FormulaAssinada(!match.Success || match.Groups[1].Value == "T", formula);
        }

        public static AtomoConector? Parse(string entrada)
        {
            if (string.IsNullOrWhiteSpace(entrada)) return null;

            int commentIndex = entrada.IndexOf('#');
            if (commentIndex != -1) entrada = entrada.Substring(0, commentIndex);
            if (string.IsNullOrWhiteSpace(entrada)) return null;
            
            entrada = Sanitizar(entrada);
            if (!IsParentesisOk(entrada)) return null;

            var items = ParseHierarquico(entrada);
            if (items == null || items.Count != 1) return null;

            return items[0].AtomoConectorProp;
        }

        private static string Sanitizar(string s)
        {
            return s.Replace(" ", "").Replace("\r", "").Replace("\n", "")
                    .Replace("&", "˄").Replace("|", "˅").Replace("<->", "↔").Replace("->", "→").Replace("~", "¬").Replace("!", "¬");
        }

        private static bool IsParentesisOk(string s)
        {
            int count = 0;
            foreach (char c in s)
            {
                if (c == '(') count++;
                else if (c == ')') count--;
                if (count < 0) return false;
            }
            return count == 0;
        }

        private static List<ItemList>? ParseHierarquico(string entrada)
        {
            Stack<List<ItemList>> stack = new Stack<List<ItemList>>();
            stack.Push(new List<ItemList>());

            for (int i = 0; i < entrada.Length; i++)
            {
                char ch = entrada[i];
                if (ch == '(') stack.Push(new List<ItemList>());
                else if (ch == ')')
                {
                    if (stack.Count <= 1) return null;
                    var inner = stack.Pop();
                    var f = ProcessarListaItems(inner);
                    if (f == null) return null;
                    stack.Peek().Add(new ItemList { AtomoConectorProp = f });
                }
                else if (Conectores.Any(c => c[0] == ch))
                {
                    stack.Peek().Add(new ItemList { Simbolo = GetSimbolo(ch.ToString()) });
                }
                else if (ch == SimboloNegado)
                {
                    stack.Peek().Add(new ItemList { Negacao = ch });
                }
                else
                {
                    string nome = ch.ToString();
                    while (i + 1 < entrada.Length && !Conectores.Any(c => c[0] == entrada[i+1]) && entrada[i+1] != '(' && entrada[i+1] != ')' && entrada[i+1] != SimboloNegado)
                    {
                        nome += entrada[++i];
                    }
                    stack.Peek().Add(new ItemList { AtomoConectorProp = FormulaFactory.GetAtomo(nome) });
                }
            }

            if (stack.Count != 1) return null;
            var finalItems = stack.Pop();
            var finalFormula = ProcessarListaItems(finalItems);
            return finalFormula != null ? new List<ItemList> { new ItemList { AtomoConectorProp = finalFormula } } : null;
        }

        private static AtomoConector? ProcessarListaItems(List<ItemList> items)
        {
            if (items.Count == 0) return null;

            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Negacao != null)
                {
                    int negCount = 0;
                    int j = i;
                    while (j < items.Count && items[j].Negacao != null) { negCount++; j++; }
                    if (j < items.Count && items[j].AtomoConectorProp != null)
                    {
                        var target = items[j].AtomoConectorProp!;
                        for (int n = 0; n < negCount; n++) target = FormulaFactory.GetNegacao(target);
                        items[j].AtomoConectorProp = target;
                        items.RemoveRange(i, negCount);
                    }
                }
            }

            if (items.Count == 1) return items[0].AtomoConectorProp;

            ESimbolo[] ordem = { ESimbolo.BIIMPLICA, ESimbolo.IMPLICA, ESimbolo.OU, ESimbolo.E };
            foreach (var s in ordem)
            {
                int idx = items.FindIndex(x => x.Simbolo == s);
                if (idx != -1)
                {
                    var esq = ProcessarListaItems(items.GetRange(0, idx));
                    var dir = ProcessarListaItems(items.GetRange(idx + 1, items.Count - idx - 1));
                    if (esq == null || dir == null) return null;
                    return FormulaFactory.GetConector(s, esq, dir);
                }
            }
            return null;
        }

        private static ESimbolo GetSimbolo(string s) => s switch
        {
            "˄" => ESimbolo.E,
            "˅" => ESimbolo.OU,
            "→" => ESimbolo.IMPLICA,
            "↔" => ESimbolo.BIIMPLICA,
            _ => throw new Exception("Simbolo invalido")
        };
    }
}
