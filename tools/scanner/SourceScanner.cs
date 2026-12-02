// Scans C# sources with Roslyn's semantic model and records every external symbol they use.
//
// Not only plain calls count: operators, user-defined conversions, foreach (GetEnumerator,
// MoveNext, Current, Dispose), collection initializers (Add), constructor initializers,
// implicit base constructors, overridden framework methods (Game.Update must be called by the
// runtime) and event accessors are recorded as uses too.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Mgrt.Scanner
{
    internal sealed class SourceScanner
    {
        private readonly ScanResult result;
        private readonly CSharpCompilation compilation;
        private readonly string baseDir;
        private readonly HashSet<string> seen = new HashSet<string>();

        public SourceScanner(ScanResult result, IEnumerable<string> sourceFiles, IEnumerable<string> references, string baseDir)
        {
            this.result = result;
            this.baseDir = baseDir;
            var parseOptions = new CSharpParseOptions(LanguageVersion.Latest);
            var trees = sourceFiles.Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), parseOptions, f)).ToList();
            result.Sources.AddRange(sourceFiles.Select(f => Path.GetRelativePath(baseDir, f)));
            result.SourceLines = trees.Sum(t => t.GetText().Lines.Count);
            compilation = CSharpCompilation.Create(
                result.Name,
                trees,
                references.Select(r => MetadataReference.CreateFromFile(r)),
                new CSharpCompilationOptions(OutputKind.ConsoleApplication, allowUnsafe: true));
        }

        public void Run()
        {
            foreach (var d in compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error))
                result.CompileErrors.Add(Where(d.Location) + ": " + d.Id + " " + d.GetMessage());

            foreach (var tree in compilation.SyntaxTrees)
            {
                var model = compilation.GetSemanticModel(tree);
                foreach (var node in tree.GetRoot().DescendantNodes())
                    Visit(model, node);
            }
        }

        private void Visit(SemanticModel model, SyntaxNode node)
        {
            switch (node)
            {
                case AttributeSyntax _:
                    return; // attributes are metadata; the translator ignores them
                case ExpressionSyntax expr:
                    if (expr.Ancestors().Any(a => a is AttributeSyntax)) return;
                    RecordSymbol(model.GetSymbolInfo(expr), node);
                    var conv = model.GetConversion(expr);
                    if (conv.IsUserDefined && conv.MethodSymbol != null) Record(conv.MethodSymbol, node);
                    CheckExpressionFeatures(model, expr);
                    break;
                case ConstructorInitializerSyntax init:
                    RecordSymbol(model.GetSymbolInfo(init), node);
                    break;
                case ForEachStatementSyntax fe:
                {
                    var info = model.GetForEachStatementInfo(fe);
                    Record(info.GetEnumeratorMethod, node);
                    Record(info.MoveNextMethod, node);
                    Record(info.CurrentProperty, node);
                    Record(info.DisposeMethod, node);
                    break;
                }
                case MethodDeclarationSyntax md:
                {
                    var m = model.GetDeclaredSymbol(md);
                    if (m?.OverriddenMethod != null) Record(m.OverriddenMethod, node);
                    if (md.Modifiers.Any(SyntaxKind.AsyncKeyword)) Feature("async/await", true, node);
                    if (md.Modifiers.Any(SyntaxKind.UnsafeKeyword)) Feature("unsafe code", true, node);
                    break;
                }
                case PropertyDeclarationSyntax pd:
                {
                    var p = model.GetDeclaredSymbol(pd);
                    if (p?.OverriddenProperty != null) Record(p.OverriddenProperty, node);
                    break;
                }
                case ClassDeclarationSyntax cd:
                {
                    // A constructor without ": base(...)" (or no constructor at all) calls the
                    // base class's parameterless constructor.
                    var t = model.GetDeclaredSymbol(cd);
                    var baseType = t?.BaseType;
                    if (baseType != null && IsExternal(baseType) && baseType.SpecialType != SpecialType.System_Object)
                    {
                        var ctors = cd.Members.OfType<ConstructorDeclarationSyntax>().Where(c => !c.Modifiers.Any(SyntaxKind.StaticKeyword)).ToList();
                        if (ctors.Count == 0 || ctors.Any(c => c.Initializer == null))
                            Record(baseType.InstanceConstructors.FirstOrDefault(c => c.Parameters.Length == 0), node);
                    }
                    break;
                }
                case DestructorDeclarationSyntax _:
                    Feature("finalizer", true, node);
                    break;
                case UnsafeStatementSyntax _:
                case FixedStatementSyntax _:
                    Feature("unsafe code", true, node);
                    break;
                case CatchFilterClauseSyntax _:
                    Feature("exception filter (catch ... when)", false, node);
                    break;
                case YieldStatementSyntax _:
                    Feature("iterator (yield)", false, node);
                    break;
            }
        }

        private void CheckExpressionFeatures(SemanticModel model, ExpressionSyntax expr)
        {
            switch (expr)
            {
                case AwaitExpressionSyntax _:
                    Feature("async/await", true, expr); break;
                case StackAllocArrayCreationExpressionSyntax _:
                    Feature("stackalloc", true, expr); break;
                case InterpolatedStringExpressionSyntax _:
                    Feature("string interpolation", false, expr); break;
                case InitializerExpressionSyntax ie when ie.IsKind(SyntaxKind.CollectionInitializerExpression):
                    foreach (var e in ie.Expressions)
                        RecordSymbol(model.GetCollectionInitializerSymbolInfo(e), e);
                    break;
            }
            var type = model.GetTypeInfo(expr).Type;
            if (type != null && type.TypeKind == TypeKind.Dynamic)
                Feature("dynamic", true, expr);
            if (type is IPointerTypeSymbol)
                Feature("unsafe code", true, expr);
        }

        private void RecordSymbol(SymbolInfo info, SyntaxNode node)
        {
            var s = info.Symbol ?? (info.CandidateSymbols.Length == 1 ? info.CandidateSymbols[0] : null);
            Record(s, node);
        }

        private void Record(ISymbol s, SyntaxNode node)
        {
            if (s == null) return;
            switch (s)
            {
                case IMethodSymbol m:
                    if (m.MethodKind == MethodKind.BuiltinOperator || m.MethodKind == MethodKind.LocalFunction ||
                        m.MethodKind == MethodKind.AnonymousFunction) return;
                    if (m.ReducedFrom != null) m = m.ReducedFrom;   // extension method called as instance method
                    s = m.OriginalDefinition;
                    if (m.MethodKind == MethodKind.PropertyGet || m.MethodKind == MethodKind.PropertySet)
                        s = m.AssociatedSymbol?.OriginalDefinition ?? s;
                    break;
                case IArrayTypeSymbol a:
                    Record(a.ElementType, node); return;
                case IPointerTypeSymbol p:
                    Record(p.PointedAtType, node); return;
                case INamedTypeSymbol t:
                    if (t.IsTupleType) Feature("tuple", false, node);
                    foreach (var arg in t.TypeArguments) Record(arg, node);
                    s = t.OriginalDefinition;
                    break;
                case ITypeParameterSymbol _:
                case INamespaceSymbol _:
                case ILocalSymbol _:
                case IParameterSymbol _:
                case ILabelSymbol _:
                case IRangeVariableSymbol _:
                case IDiscardSymbol _:
                case IDynamicTypeSymbol _:
                    return;
                default:
                    s = s.OriginalDefinition;
                    break;
            }
            if (!IsExternal(s)) return;

            var id = s.GetDocumentationCommentId();
            if (id == null) return;
            var location = Where(node.GetLocation());
            if (!seen.Add(id + "|" + location)) return;

            var ns = (s as INamedTypeSymbol ?? s.ContainingType)?.ContainingNamespace?.ToDisplayString() ?? "";
            result.Apis.Add(new ApiUse { Id = id, Area = AreaOf(ns, s.ContainingAssembly?.Name), Location = location });

            if (ns == "System.Reflection" || ns.StartsWith("System.Reflection.") || id == "M:System.Activator.CreateInstance(System.Type)" ||
                id.StartsWith("M:System.Type.Get") || id == "M:System.Object.GetType")
                Feature("reflection", true, node, id);
            else if (FeatureRules.IsThreading(ns, id))
                Feature("threads/tasks", true, node, id);
        }

        internal static ApiArea AreaOf(string ns, string assembly)
        {
            if (ns == "Microsoft.Xna.Framework" || ns.StartsWith("Microsoft.Xna.Framework.")) return ApiArea.Xna;
            if (ns == "System" || ns.StartsWith("System.") || ns == "Microsoft.Win32") return ApiArea.Bcl;
            return ApiArea.ThirdParty;
        }

        private bool IsExternal(ISymbol s) =>
            s.ContainingAssembly != null && !SymbolEqualityComparer.Default.Equals(s.ContainingAssembly, compilation.Assembly);

        private void Feature(string feature, bool blocking, SyntaxNode node, string detail = null)
        {
            var location = Where(node.GetLocation()) + (detail != null ? " (" + detail + ")" : "");
            if (seen.Add("feature|" + feature + "|" + location))
                result.Features.Add(new FeatureUse { Feature = feature, Blocking = blocking, Location = location });
        }

        private string Where(Location loc)
        {
            if (loc == null || !loc.IsInSource) return "?";
            var span = loc.GetLineSpan();
            return Path.GetRelativePath(baseDir, span.Path).Replace('\\', '/') + ":" + (span.StartLinePosition.Line + 1);
        }
    }
}
