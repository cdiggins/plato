// Parses a compiler input document and retains its text, parser state and diagnostics.
using Ara3D.Geometry.AST;
using Ara3D.Logging;
using Ara3D.Parakeet;
using Ara3D.Parsing;
using Ara3D.Utils;

namespace Ara3D.Geometry.CLI
{
    public class Document
    {
        public string Text { get; }
        public ParserInput Input { get; }
        public Parser Parser { get; }
        public AstNode Ast { get; }

        /// <summary>The module declaration at the head of the file, or null.</summary>
        public ModuleDeclaration? Module { get; }

        /// <summary>Why a module declaration at the head of the file does not parse, or null.</summary>
        public string? ModuleError { get; }

        public Document(FilePath filePath, ILogger Logger)
        {
            try
            {
                Logger.Log($"Reading {filePath.GetFileName()}");
                Text = File.ReadAllText(filePath);
                var head = ModuleSyntax.Read(Text, filePath);
                (Module, ModuleError) = (head.Module, head.Error);
                Input = new ParserInput(head.Text, filePath);

                Logger.Log($"Parsing");
                Parser = CommonParsers.PlatoParser(Input, Logger);

                Logger.Log($"Creating AST");
                Ast = Parser.Cst?.ToAst();

                if (Parser.ErrorMessages.Count == 0)
                {
                    Logger.Log("Success");
                }

                foreach (var err in Parser.ErrorMessages)
                {
                    Logger.Log(err);
                }
            }

            catch (Exception ex)
            {
                var msg = $"Unhandled exception {ex}";
                Logger.Log(msg);
            }
        }
    }
}