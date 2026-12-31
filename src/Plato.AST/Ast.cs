// Defines source syntax nodes before names and types are resolved.
using System;
using System.Collections.Generic;
using System.Linq;
using Ara3D.Parakeet;

namespace Ara3D.Geometry.AST
{
    public abstract class AstNode : ILocation
    {
        public ILocation Location { get; }
        public ParserRange GetRange() => Location.GetRange();
        public virtual IEnumerable<AstNode> Children => Enumerable.Empty<AstNode>();
        public override string ToString() => $"({GetType().Name})";
        protected AstNode(ILocation location) => Location = location ?? NoLocation;
        public static readonly ILocation NoLocation = new Location();
    }

    public class AstLeaf : AstNode
    {
        public string Text { get; }
        public AstLeaf(ILocation location, string text = "") : base(location) => Text = text;
        public override string ToString() => $"({GetType().Name}={Text})";
        public static implicit operator string(AstLeaf node) => node.Text;
    }

    public class AstIdentifier : AstLeaf
    {
        public AstIdentifier(ILocation location, string text) : base(location, text.Trim()) { }
    }

    public class AstParenthesized : AstNode
    {
        public AstNode Inner;
        public AstParenthesized(ILocation location, AstNode inner) : base(location) => Inner = inner;
        public override string ToString() => $"({Inner})";
    }

    public class AstNoop : AstLeaf
    {
        public AstNoop() : base(NoLocation) {}
        public static AstNoop Default { get; } = new AstNoop();
    }

    public abstract class AstReducible : AstNode
    {
        protected AstReducible(ILocation location) : base(location) { }
    }

    public class AstBreak : AstReducible
    {
        public static AstBreak Default { get; } = new AstBreak(NoLocation);
        public AstBreak(ILocation location) : base(location) { }
    }

    public class AstContinue : AstReducible
    {
        public static AstContinue Default { get; } = new AstContinue(NoLocation);
        public AstContinue(ILocation location) : base(location) { }
    }

    public class AstReturn : AstReducible
    {
        public AstNode Value { get; }
        public AstReturn(ILocation location, AstNode value) : base(location) => Value = value;
        public override IEnumerable<AstNode> Children => base.Children.Append(Value);
    }

    public enum LiteralTypesEnum
    {
        Integer,
        Number,
        Boolean,
        String,
    }

    public class AstConstant : AstNode
    {
        public object Value { get; }
        public LiteralTypesEnum TypeEnum { get; }

        public AstConstant(ILocation location, LiteralTypesEnum typeEnum, object value) : base(location) => (TypeEnum, Value) = (typeEnum, value);

        public static AstConstant Create(object value)
        {
            if (value is string s)
                return new AstConstant(NoLocation, LiteralTypesEnum.String, s);
            if (value is bool b)
                return new AstConstant(NoLocation, LiteralTypesEnum.Boolean, b);
            if (value is double d)
                return new AstConstant(NoLocation, LiteralTypesEnum.Number, d);
            if (value is float f)
                return new AstConstant(NoLocation, LiteralTypesEnum.Number, f);
            if (value is int n)
                return new AstConstant(NoLocation, LiteralTypesEnum.Integer, (long)n);
            if (value is long l)
                return new AstConstant(NoLocation, LiteralTypesEnum.Integer, l);
            throw new Exception($"Not a recognized constant type {value}");
        }

        public static AstConstant True => Create(true);
        public static AstConstant False => Create(false);
        public override string ToString() => $"({GetType().Name}:{TypeEnum} {Value})";
    }

    public class AstArrayLiteral : AstNode
    {
        public IReadOnlyList<AstNode> Nodes { get; }
        public AstArrayLiteral(ILocation location, params AstNode[] nodes) : base(location) => Nodes = nodes;
    }
    
    /* TODO: decided whether I need to have this.
    public class AstTupleLiteral : AstNode
    {
        public IReadOnlyList<AstNode> Nodes { get; }
        public AstTupleLiteral(ILocation location, params AstNode[] nodes) : base(location) => Nodes = nodes;
    }
    */

    public class AstLambda : AstNode
    {
        public IReadOnlyList<AstParameterDeclaration> Parameters { get; }
        public AstNode Body { get; }
        public AstLambda(ILocation location, AstNode body, params AstParameterDeclaration[] parameters) : base(location) => (Parameters, Body) = (parameters, body);
        public override IEnumerable<AstNode> Children => base.Children.Concat(Parameters).Append(Body);
    }

    public class AstMulti : AstNode
    {
        public IReadOnlyList<AstNode> Nodes { get; }
        public AstMulti(ILocation location, params AstNode[] nodes) : base(location) => Nodes = nodes;
        public override IEnumerable<AstNode> Children => base.Children.Concat(Nodes);
    }

    public class AstBlock : AstNode
    {
        public IReadOnlyList<AstNode> Statements { get; }
        public AstBlock(ILocation location, params AstNode[] statements) : base(location) => Statements = statements;
        public override IEnumerable<AstNode> Children => Statements;
    }

    /// <summary><c>foreach (var x in xs) body</c>. The element has no value.</summary>
    public sealed class AstForEach : AstNode
    {
        public AstVarDef Element { get; }
        public AstNode Collection { get; }
        public AstNode Body { get; }
        public AstForEach(ILocation location, AstVarDef element, AstNode collection, AstNode body) : base(location)
            => (Element, Collection, Body) = (element, collection, body);
        public override IEnumerable<AstNode> Children => base.Children.Append(Element).Append(Collection).Append(Body);
    }

    public class AstLoop : AstNode
    {
        public AstNode Condition { get; }
        public AstNode Body { get; }
        public AstLoop(ILocation location, AstNode condition, AstNode body) : base(location) => (Condition, Body) = (condition, body);
        public override IEnumerable<AstNode> Children => base.Children.Append(Condition).Append(Body);
    }

    public class AstConditional : AstNode
    {
        public AstNode Condition { get; }
        public AstNode IfTrue { get; }
        public AstNode IfFalse { get; }
        public AstConditional(ILocation location, AstNode condition, AstNode ifTrue, AstNode ifFalse) : base(location) => (Condition, IfTrue, IfFalse) = (condition, ifTrue, ifFalse);
        public override IEnumerable<AstNode> Children => base.Children.Append(Condition).Append(IfTrue).Append(IfFalse);
        public override string ToString() => $"({Condition} ? {IfTrue} : {IfFalse})";
    }

    public class AstIfStatement : AstNode
    {
        public AstNode Condition { get; }
        public AstNode IfTrue { get; }
        public AstNode IfFalse { get; }
        public AstIfStatement(ILocation location, AstNode condition, AstNode ifTrue, AstNode ifFalse) : base(location) => (Condition, IfTrue, IfFalse) = (condition, ifTrue, ifFalse);
        public override IEnumerable<AstNode> Children => base.Children.Append(Condition).Append(IfTrue).Append(IfFalse);
        public override string ToString() => $"if ({Condition})\n {{\n{IfTrue}\n}}\nelse\n{{\n{IfFalse}\n}}\n)";
    }

    public class AstVarDef : AstNode
    {
        public AstIdentifier Name { get; }
        public AstNode Value { get; }
        public AstTypeNode Type { get; }
        public AstVarDef(ILocation location, AstIdentifier name, AstNode value, AstTypeNode type) : base(location) => (Name, Value, Type) = (name, value, type);
        public override IEnumerable<AstNode> Children => base.Children.Append(Value).Append(Type);
    }

    public class AstAssign : AstNode
    {
        public AstIdentifier Var { get; }
        public AstNode Value { get; }
        public AstAssign(ILocation location, AstIdentifier var, AstNode value) : base(location) => (Var, Value) = (var, value);
        public override IEnumerable<AstNode> Children => new[] { Value };
    }

    public class AstBinaryOp : AstNode
    {
        public AstBinaryOp(ILocation location, string op, AstNode left, AstNode right) : base(location)
            => (Op, Left, Right) = (op, left, right);
        public string Op { get; }
        public string FuncName => Operators.BinaryOperatorToName(Op);
        public AstNode Left { get; }
        public AstNode Right { get; }
        public AstInvoke ToInvocation() => new AstInvoke(Location, new AstIdentifier(Location, Operators.BinaryOperatorToName(Op)), true, Left, Right);
        public int Precedence => Operators.BinaryOperatorPrecedence(Op);
    }

    public class AstNew : AstNode
    {
        public AstTypeNode Type { get; }
        public IReadOnlyList<AstNode> Arguments { get; }
        /// <summary>The name written before each argument, null for one given by position; null when no argument has a name.</summary>
        public IReadOnlyList<AstIdentifier> ArgumentNames { get; }
        public AstNew(ILocation location, AstTypeNode type, IReadOnlyList<AstIdentifier> argumentNames, params AstNode[] arguments) : base(location)
            => (Type, ArgumentNames, Arguments) = (type, argumentNames, arguments);
        public override IEnumerable<AstNode> Children => Arguments.Append(Type);
        public override string ToString() => $"new {Type}({AstArguments.ToText(Arguments, ArgumentNames)})";
    }

    public class AstInvoke : AstNode
    {
        public AstNode Function { get; }
        public IReadOnlyList<AstNode> Arguments { get; }
        public bool HasArgList { get; }
        /// <summary>As <see cref="AstNew.ArgumentNames"/>; the receiver of `a.F(b)` is the first argument and has no name.</summary>
        public IReadOnlyList<AstIdentifier> ArgumentNames { get; }
        public AstInvoke(ILocation location, AstNode function, bool hasArgList, params AstNode[] arguments) : this(location, function, hasArgList, null, arguments) { }
        public AstInvoke(ILocation location, AstNode function, bool hasArgList, IReadOnlyList<AstIdentifier> argumentNames, AstNode[] arguments) : base(location)
            => (Function, HasArgList, ArgumentNames, Arguments) = (function, hasArgList, argumentNames, arguments);
        public override IEnumerable<AstNode> Children => Arguments.Append(Function);
        public override string ToString() => $"{Function}({AstArguments.ToText(Arguments, ArgumentNames)})";
    }

    public static class AstArguments
    {
        /// <summary>The arguments as written: `1,high: 2`.</summary>
        public static string ToText(IReadOnlyList<AstNode> arguments, IReadOnlyList<AstIdentifier> names)
            => string.Join(",", arguments.Select((a, i) => names?[i] == null ? $"{a}" : $"{names[i].Text}: {a}"));
    }

    // One arm of a match expression: a case name, an optional positional binder list (identifiers
    // bound to the case's fields in declaration order), and a body expression. A no-payload arm has
    // an empty Binders list. Semantic checks (binder arity, exhaustiveness) are wave-2 work.
    public class AstMatchArm : AstNode
    {
        public AstIdentifier CaseName { get; }
        public IReadOnlyList<AstIdentifier> Binders { get; }
        public AstNode Body { get; }
        public AstMatchArm(ILocation location, AstIdentifier caseName, IEnumerable<AstIdentifier> binders, AstNode body)
            : base(location) => (CaseName, Binders, Body) = (caseName, binders.ToListOrEmpty(), body);
        public override IEnumerable<AstNode> Children => base.Children.Append(CaseName).Concat(Binders).Append(Body);
        public override string ToString() => $"({CaseName}({string.Join(",", Binders)}) => {Body})";
    }

    // A match expression: "match (Scrutinee) { arm; arm; ... }". It is an expression, usable anywhere
    // an expression is. No default arm in v1.
    public class AstMatch : AstNode
    {
        public AstNode Scrutinee { get; }
        public IReadOnlyList<AstMatchArm> Arms { get; }
        public AstMatch(ILocation location, AstNode scrutinee, IEnumerable<AstMatchArm> arms)
            : base(location) => (Scrutinee, Arms) = (scrutinee, arms.ToListOrEmpty());
        public override IEnumerable<AstNode> Children => base.Children.Append(Scrutinee).Concat(Arms);
        public override string ToString() => $"(match {Scrutinee} {{ {string.Join(" ", Arms)} }})";
    }

    public class AstTypeNode : AstNode
    {
        public AstIdentifier Name { get; }
        public IReadOnlyList<AstTypeNode> TypeArguments { get; }
        public AstTypeNode(ILocation location, AstIdentifier name, params AstTypeNode[] args) : base(location) => (Name, TypeArguments) = (name, args);
        public override IEnumerable<AstNode> Children => base.Children.Append(Name).Concat(TypeArguments);
        public override string ToString() => $"({GetType().Name} {Name}<{string.Join(",", TypeArguments)}>)";
    }

    public abstract class AstDeclaration : AstNode
    {
        public AstIdentifier Name { get; }
        protected AstDeclaration(ILocation location, AstIdentifier name) : base(location) => Name = name;
        public override string ToString() => $"({GetType().Name} {Name})";
        public override IEnumerable<AstNode> Children => base.Children.Append(Name);
    }

    public abstract class AstMemberDeclaration : AstDeclaration
    {
        public AstTypeNode Type { get; }
        protected AstMemberDeclaration(ILocation location, AstIdentifier name, AstTypeNode type) : base(location, name) => Type = type;
        public override IEnumerable<AstNode> Children => base.Children.Append(Type);
    }

    public class AstFile : AstNode
    {
        public IReadOnlyList<AstTypeDeclaration> Types { get; }
        public override IEnumerable<AstNode> Children => Types;
        public AstFile(ILocation location, IEnumerable<AstTypeDeclaration> types) : base(location)
            => Types = types.ToListOrEmpty();
    }

    public class AstFieldDeclaration : AstMemberDeclaration
    {
        public AstNode Node { get; }
        public AstFieldDeclaration(ILocation location, AstIdentifier name, AstTypeNode type, AstNode node) : base(location, name, type) => Node = node;
        public override IEnumerable<AstNode> Children => base.Children.Append(Node);
    }
    
    public class AstParameterDeclaration : AstDeclaration
    {
        public int Index { get; }
        public AstTypeNode Type { get; }
        public AstParameterDeclaration(ILocation location, AstIdentifier name, AstTypeNode type, int index) : base(location, name) 
            => (Type, Index) = (type, index);
        public override IEnumerable<AstNode> Children => base.Children.Append(Type);
    }

    // One case (variant) of a sum type: a name and an optional list of typed fields. A no-payload
    // case (e.g. "Close", "NonZero") has an empty Fields list. Fields reuse AstParameterDeclaration
    // (positional index + name + type), the same shape produced by a FunctionParameter.
    public class AstCaseDeclaration : AstDeclaration
    {
        public IReadOnlyList<AstParameterDeclaration> Fields { get; }
        public AstCaseDeclaration(ILocation location, AstIdentifier name, IEnumerable<AstParameterDeclaration> fields)
            : base(location, name) => Fields = fields.ToListOrEmpty();
        public override IEnumerable<AstNode> Children => base.Children.Concat(Fields);
        public override string ToString() => $"({Name}({string.Join(",", Fields)}))";
    }

    public class AstMethodDeclaration : AstMemberDeclaration
    {
        public AstNode Body { get; }
        public IReadOnlyList<AstParameterDeclaration> Parameters { get; }

        /// <summary>The bounds declared on this function's OWN signature type variables (plato-393):
        /// `DeCasteljau(xs: Array&lt;$T&gt;, t: Number): $T where $T: Interpolatable`. Each entry
        /// names the variable as the signature spells it (with the `$`). Empty for the overwhelming
        /// majority of declarations; a bound naming nothing in the signature is LINT002.</summary>
        public IReadOnlyList<AstConstraint> Constraints { get; }

        public AstMethodDeclaration(ILocation location,
            AstIdentifier name,
            AstTypeNode type,
            IEnumerable<AstParameterDeclaration> parameters,
            AstNode body,
            IEnumerable<AstConstraint> constraints = null) :
            base(location, name, type)
        {
            Body = body;
            Parameters = parameters.ToList();
            Constraints = constraints?.ToList() ?? (IReadOnlyList<AstConstraint>)Array.Empty<AstConstraint>();
        }

        public override IEnumerable<AstNode> Children =>
            base.Children.Append(Body);
    }

    public class AstExpressionStatement : AstNode
    {
        public AstNode Expression { get; }
        public AstExpressionStatement(ILocation location, AstNode expression) : base(location) => Expression = expression;
        public override IEnumerable<AstNode> Children => base.Children.Append(Expression);
    }

    public class AstTypeParameter : AstDeclaration
    {
        public AstTypeParameter(ILocation location, AstIdentifier name)
            : base(location, name)
        { }
    }

    public class AstConstraint : AstDeclaration
    {
        public AstTypeNode Constraint { get; }
        public AstConstraint(ILocation location, AstIdentifier name, AstTypeNode type)
            : base(location, name)
            => Constraint = type;
    }

    public enum TypeKind
    {
        ConcreteType,
        Library,
        Interface,
        Primitive,
        TypeParameter, 
        TypeVariable,
        SelfType,
    }

    public class AstTypeDeclaration : AstDeclaration
    {
        public TypeKind Kind { get; }

        // Affine-type modifier (roadmap Phase 6): true when declared "unique type ...".
        // Only the intrinsic builder types (List, Buffer) may carry it; the compiler
        // hard-rejects it anywhere else.
        public bool IsUnique { get; set; }

        // Primitive-type keyword (plato-367): true when declared "primitive X ..." rather than
        // "type X ...". A primitive is a type the compiler assumes to exist by name — its
        // representation comes from the runtime, not from the declaration. Purely a record of the
        // surface syntax: the declaration is otherwise treated exactly like a `type`.
        public bool IsPrimitiveDeclaration { get; set; }

        // Sum-type (tagged-union) cases when declared with the "= Case | Case | ...;" body. Empty for
        // ordinary types (Kind stays ConcreteType); non-empty exactly when this is a sum type. Carried
        // as a settable property (like IsUnique) so the constructor signature and all existing callers
        // stay unchanged. Members is empty when Cases is non-empty.
        public IReadOnlyList<AstCaseDeclaration> Cases { get; set; } = Array.Empty<AstCaseDeclaration>();

        // The functions named by "sealed by F, G" (TKT-444): the only ones whose bodies may construct
        // the type. Empty when the type is not sealed.
        public IReadOnlyList<AstIdentifier> SealedBy { get; set; } = Array.Empty<AstIdentifier>();
        public IReadOnlyList<AstTypeParameter> TypeParameters { get; }
        public IReadOnlyList<AstTypeNode> Inherits { get; }
        public IReadOnlyList<AstTypeNode> Implements { get; }
        public IReadOnlyList<AstMemberDeclaration> Members { get; }
        public IReadOnlyList<AstConstraint> Constraints { get; }

        public AstTypeDeclaration(
            ILocation location,
            TypeKind kind,
            AstIdentifier name, 
            IEnumerable<AstTypeParameter> typeParameters,
            IEnumerable<AstTypeNode> inherits, 
            IEnumerable<AstTypeNode> implements, 
            IEnumerable<AstConstraint> constraints, 
            params AstMemberDeclaration[] members)
            : base(location, name)
        {
            Kind = kind;
            TypeParameters = typeParameters.ToList();
            Inherits = inherits.ToList();
            Implements = implements.ToList();
            Constraints = constraints.ToList();
            Members = members;
        }

        public override IEnumerable<AstNode> Children =>
            base.Children.Concat(TypeParameters).Concat(Inherits).Concat(Implements).Concat(Members).Concat(Cases);

        public override string ToString()
        {
            return $"({Kind} {Name}<{string.Join(",", TypeParameters)}> ({string.Join(";", Members)}))";
        }
    }

    public static class AstNodeExtensions
    {
        public static IEnumerable<AstNode> GetAllDescendants(this AstNode node)
        {
            if (node == null)
                yield break;
            yield return node;
            foreach (var child in node.Children.SelectMany(GetAllDescendants))
                yield return child;
        }

        public static IEnumerable<AstTypeDeclaration> GetAllTypes(this AstNode node)
            => node.GetAllDescendants().OfType<AstTypeDeclaration>();

        public static IReadOnlyList<T> ToListOrEmpty<T>(this IEnumerable<T> items)
            => items?.ToList() ?? new List<T>();
    }
}