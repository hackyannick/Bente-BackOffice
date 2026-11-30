using System.Collections.Generic;

namespace BenteOffice.Calc.Engine
{
    public abstract class Node
    {
        /// <summary>Tiefe Kopie (für Referenzanpassungen beim Kopieren).</summary>
        public abstract Node Clone();
    }

    public sealed class NumberNode : Node
    {
        public double Value;
        public NumberNode(double v) { Value = v; }
        public override Node Clone() { return new NumberNode(Value); }
    }

    public sealed class StringNode : Node
    {
        public string Value;
        public StringNode(string v) { Value = v; }
        public override Node Clone() { return new StringNode(Value); }
    }

    public sealed class BoolNode : Node
    {
        public bool Value;
        public BoolNode(bool v) { Value = v; }
        public override Node Clone() { return new BoolNode(Value); }
    }

    public sealed class ErrorNode : Node
    {
        public CalcError Error;
        public ErrorNode(CalcError e) { Error = e; }
        public override Node Clone() { return new ErrorNode(Error); }
    }

    /// <summary>Zellbezug, optional mit Tabellenblatt. Row/Col 0-basiert.</summary>
    public sealed class RefNode : Node
    {
        public string Sheet;   // null = eigenes Blatt
        public int Row, Col;
        public bool AbsRow, AbsCol;
        /// <summary>Ganze Spalte (z. B. A:A) – Row wird ignoriert.</summary>
        public bool WholeColumn;

        public override Node Clone()
        {
            return new RefNode { Sheet = Sheet, Row = Row, Col = Col, AbsRow = AbsRow, AbsCol = AbsCol, WholeColumn = WholeColumn };
        }
    }

    public sealed class RangeNode : Node
    {
        public RefNode From, To;
        public string Sheet { get { return From.Sheet; } }
        public override Node Clone() { return new RangeNode { From = (RefNode)From.Clone(), To = (RefNode)To.Clone() }; }
    }

    public sealed class UnaryNode : Node
    {
        public char Op; // '-', '+', '%'
        public Node Operand;
        public override Node Clone() { return new UnaryNode { Op = Op, Operand = Operand.Clone() }; }
    }

    public sealed class BinaryNode : Node
    {
        public string Op; // + - * / ^ & = <> < > <= >=
        public Node Left, Right;
        public override Node Clone() { return new BinaryNode { Op = Op, Left = Left.Clone(), Right = Right.Clone() }; }
    }

    public sealed class FuncNode : Node
    {
        /// <summary>Kanonischer (englischer) Funktionsname in Großbuchstaben.</summary>
        public string Name;
        public List<Node> Args = new List<Node>();
        public override Node Clone()
        {
            var f = new FuncNode { Name = Name };
            foreach (var a in Args) f.Args.Add(a.Clone());
            return f;
        }
    }

    /// <summary>Unbekannter Name (ergibt #NAME?), Originaltext bleibt erhalten.</summary>
    public sealed class NameNode : Node
    {
        public string Text;
        public override Node Clone() { return new NameNode { Text = Text }; }
    }

    public sealed class ParenNode : Node
    {
        public Node Inner;
        public override Node Clone() { return new ParenNode { Inner = Inner.Clone() }; }
    }
}
