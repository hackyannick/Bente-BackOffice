namespace BenteOffice.Calc.Engine
{
    /// <summary>Fehlerwert einer Formel (#DIV/0!, #WERT! …).</summary>
    public sealed class CalcError
    {
        public string Code { get; private set; }
        public string EnglishCode { get; private set; }

        private CalcError(string code, string english) { Code = code; EnglishCode = english; }

        public static readonly CalcError Div0 = new CalcError("#DIV/0!", "#DIV/0!");
        public static readonly CalcError Name = new CalcError("#NAME?", "#NAME?");
        public static readonly CalcError Value = new CalcError("#WERT!", "#VALUE!");
        public static readonly CalcError Ref = new CalcError("#BEZUG!", "#REF!");
        public static readonly CalcError NA = new CalcError("#NV", "#N/A");
        public static readonly CalcError Num = new CalcError("#ZAHL!", "#NUM!");
        public static readonly CalcError Null = new CalcError("#NULL!", "#NULL!");
        public static readonly CalcError Circular = new CalcError("#ZIRKEL!", "#REF!");

        public static readonly CalcError[] All = { Div0, Name, Value, Ref, NA, Num, Null, Circular };

        public static CalcError FromCode(string code)
        {
            if (code == null) return null;
            foreach (var e in All)
                if (string.Equals(e.Code, code, System.StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(e.EnglishCode, code, System.StringComparison.OrdinalIgnoreCase))
                    return e;
            return null;
        }

        public override string ToString() { return Code; }
    }

    /// <summary>Bereichswert, der an Funktionen übergeben wird.</summary>
    public sealed class RangeValue
    {
        public Model.Sheet Sheet;
        public int R1, C1, R2, C2;
        public int Rows { get { return R2 - R1 + 1; } }
        public int Cols { get { return C2 - C1 + 1; } }
    }
}
