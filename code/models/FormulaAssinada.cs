namespace SolverCsharp.code.models
{
    // Fórmula com sinal explícito: Sinal = true representa "T X" e false representa "F X".
    public readonly record struct FormulaAssinada(bool Sinal, AtomoConector Formula)
    {
        public FormulaAssinada Oposta => new(!this.Sinal, this.Formula);

        public override string ToString()
        {
            var texto = this.Formula.ToString();
            var semParenteses = this.Formula.IsBinario ? texto[1..^1] : texto;
            return $"{(this.Sinal ? "T" : "F")} {semParenteses}";
        }
    }
}
