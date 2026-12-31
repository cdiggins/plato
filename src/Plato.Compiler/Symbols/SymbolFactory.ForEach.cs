// Resolves foreach into a counted while loop, so that no writer needs to know the statement.
using System.Linq;
using Ara3D.Geometry.AST;

namespace Ara3D.Geometry.Compiler.Symbols
{
    public partial class SymbolFactory
    {
        /// <summary>
        /// The array and its count are read once, before the first iteration, and the element is a new local each time:
        /// <c>{ var items = xs; var count = items.Count; var index = 0; while (index &lt; count) { var x = items[index]; body; index = index + 1; } }</c>.
        /// Over <c>n.Range</c> the elaborator then removes the array (<see cref="Checking.CountedForEach"/>).
        /// </summary>
        private Symbol ResolveForEach(AstForEach forEach)
        {
            T At<T>(T symbol, AstNode node = null) where T : Symbol
            {
                SymbolsToNodes[symbol] = node ?? forEach;
                return symbol;
            }

            // These locals are not bound to their names, so the body cannot refer to them.
            VariableDef Local(string role, TypeExpression type, Expression value, AstNode node = null)
                => At(new VariableDef(ValueBindingsScope, $"_{role}_{forEach.Element.Name.Text}", type, value, isForEachItems: role == "items"), node);

            Expression Read(VariableDef def) => At(def.ToReference());
            Expression Integer(int value) => At(new Literal(LiteralTypesEnum.Integer, value));

            // Looked up outside the function, where no local can hide these names.
            Expression Call(string function, bool hasArgList, params Expression[] args)
            {
                if (_rootValueScope.GetValue(function) is DefSymbol def)
                    return At(new FunctionCall(At(def.ToReference()), hasArgList, null, args));
                LogResolutionError($"foreach needs a function {function}", forEach);
                return null;
            }

            var integer = GetTypeDefinition("Integer")?.ToTypeExpression() ?? CreateAny();
            var items = Local("items", CreateAny(), ResolveExpr(forEach.Collection), forEach.Collection);
            var count = Local("count", integer, Call("Count", false, Read(items)));
            var index = Local("index", integer, Integer(0));

            ValueBindingsScope = ValueBindingsScope.Push();
            var element = BindValue(forEach.Element.Name.Text, At(new VariableDef(ValueBindingsScope, forEach.Element.Name.Text,
                ResolveType(forEach.Element.Type), Call("At", true, Read(items), Read(index)), isReadOnly: true), forEach.Element));
            var body = Resolve(forEach.Body);
            ValueBindingsScope = ValueBindingsScope.Pop();

            var next = At(new Assignment(Read(index), Call(Operators.BinaryOperatorToName("+"), true, Read(index), Integer(1))));
            var hasMore = Call(Operators.BinaryOperatorToName("<"), true, Read(index), Read(count));
            var turn = At(new BlockStatement(new[] { element, body, next }.Where(s => s != null).ToArray()));
            return new BlockStatement(items, count, index, At(new LoopStatement(hasMore, turn)));
        }
    }
}
