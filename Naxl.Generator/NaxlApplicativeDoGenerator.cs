using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Naxl.Generator;

[Generator]
public sealed class NaxlApplicativeDoGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {

        var naxlDoInvocations =
            context.SyntaxProvider.CreateSyntaxProvider(
                    static (node, _) => node is InvocationExpressionSyntax,
                    static (ctx, _) => TryParseNaxlDoCall(ctx))
                .Where(static x => x is not null);


        context.RegisterSourceOutput(naxlDoInvocations, static (spc, invocation) =>
        {

                var optimizedDependencies = ClauseDependencies.Optimize(invocation.Dependencies);
                var plan = Plan.Build(optimizedDependencies, [], new Empty());

                var (syntaxTree, _) = Plan.Render(plan);
                var generatedBody = syntaxTree.ToFullString();

                var source = RenderPartialMethodAndInterceptor(
                    invocation,
                    generatedBody);

                var methodName = GetMethodName(invocation);
                var fileName = $"{invocation.ContainingType.Name}.{methodName}.g.cs";

                spc.AddSource(fileName, SourceText.From(source, Encoding.UTF8));
        });
    }

    private static NaxlDoInvocationModel? TryParseNaxlDoCall(GeneratorSyntaxContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        
        // Check for Naxl.Core.Naxl.Do pattern
        if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
            return null;

        if (memberAccess.Name.Identifier.Text != "Do")
            return null;
            
        // Check if it's Naxl.Core.Naxl (the containing type)
        if (memberAccess.Expression is not MemberAccessExpressionSyntax containing)
            return null;
            
        if (containing.Name.Identifier.Text != "Naxl")
            return null;
            
        if (containing.Expression is not MemberAccessExpressionSyntax ns)
            return null;
            
        if (ns.Name.Identifier.Text != "Core")
            return null;

        return GetNaxlDoInvocation(context);
    }

    private static NaxlDoInvocationModel? GetNaxlDoInvocation(GeneratorSyntaxContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        
        if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
            return null;

        if (memberAccess.Name.Identifier.Text != "Do")
            return null;

        var doSymbol = context.SemanticModel.GetSymbolInfo(memberAccess).Symbol as IMethodSymbol;
        if (doSymbol is null)
            return null;

        if (!IsNaxlDoMethod(doSymbol))
            return null;

        var args = invocation.ArgumentList.Arguments;
        if (args.Count == 0)
            return null;

        LambdaExpressionSyntax? lambdaArg = null;
        if (args.Count == 1)
        {
            lambdaArg = args[0].Expression as LambdaExpressionSyntax;
        }
        else if (args.Count == 2)
        {
            lambdaArg = args[1].Expression as LambdaExpressionSyntax;
        }

        if (lambdaArg is null)
            return null;

        var lambdaBody = lambdaArg.Body;
        if (lambdaBody is not QueryExpressionSyntax queryExpr)
            return null;

        var parsedQuery = QuerySyntaxClauses.FromQueryExpressionSyntax(queryExpr);
        if (parsedQuery is null)
            return null;

        var dependencies = Generator.Parse.FromQuerySyntaxClauses(parsedQuery, context.SemanticModel);
        if (dependencies is null)
            return null;

        // Get the containing type by walking up the syntax tree
        var containingType = GetContainingType(invocation, context.SemanticModel);
        var location = context.SemanticModel.GetInterceptableLocation(invocation);

        return new NaxlDoInvocationModel(
            Invocation: invocation,
            DoSymbol: doSymbol,
            Lambda: lambdaArg,
            QueryExpression: queryExpr,
            Dependencies: dependencies.ToArray(),
            ContainingType: containingType!,
            InterceptableLocation: location,
            SyntaxTree: invocation.SyntaxTree);
    }

    private static ITypeSymbol GetContainingType(InvocationExpressionSyntax invocation, SemanticModel semanticModel)
    {
        // Walk up from the invocation to find the containing type
        var current = invocation.Parent;
        while (current is not null)
        {
            if (current is TypeDeclarationSyntax typeDecl)
            {
                var symbol = semanticModel.GetDeclaredSymbol(typeDecl);
                if (symbol is ITypeSymbol typeSymbol)
                    return typeSymbol;
            }
            current = current.Parent;
        }
        
        // Fallback to the old behavior
        var invocationSymbol = semanticModel.GetSymbolInfo(invocation).Symbol;
        return invocationSymbol?.ContainingType ?? (ITypeSymbol)semanticModel.Compilation.GlobalNamespace;
    }

    private static bool IsNaxlDoMethod(IMethodSymbol symbol)
    {
        if (symbol.ContainingType.Name != "Naxl")
            return false;
        if (symbol.ContainingType.ContainingNamespace?.Name != "Core")
            return false;
        return true;
    }

    private static string GetMethodName(NaxlDoInvocationModel invocation)
    {
        var parent = invocation.Invocation.Parent;
        if (parent is MemberAccessExpressionSyntax memberAccess)
            return memberAccess.Name.Identifier.Text;

        if (parent is InvocationExpressionSyntax outerInvocation)
        {
            var outerMember = outerInvocation.Expression as MemberAccessExpressionSyntax;
            if (outerMember is not null)
                return outerMember.Name.Identifier.Text;
        }

        return "GetReport";
    }

    private static string RenderPartialMethodAndInterceptor(
        NaxlDoInvocationModel invocation,
        string generatedBody)
    {
        var containingNamespace = invocation.ContainingType.ContainingNamespace?.ToDisplayString() ?? "";
            
        var containingTypeName = invocation.ContainingType.Name;
        var returnType = GetReturnType(invocation);
        var methodName = GetMethodName(invocation);
        var optimizedMethodName = $"{methodName}_Optimized";

        var sb = new StringBuilder();

        sb.AppendLine("using System;");
        sb.AppendLine("using System.Collections.Generic;");
        sb.AppendLine("using System.Linq;");

        sb.AppendLine("namespace System.Runtime.CompilerServices");
        sb.AppendLine("{");
        sb.AppendLine("    [global::System.AttributeUsage(global::System.AttributeTargets.Method, AllowMultiple = true)]");
        sb.AppendLine("    file sealed class InterceptsLocationAttribute : global::System.Attribute");
        sb.AppendLine("    {");
        sb.AppendLine("        public InterceptsLocationAttribute(int version, string data)");
        sb.AppendLine("        {");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();

        if (!string.IsNullOrWhiteSpace(containingNamespace) && containingNamespace != "<global namespace>")
        {
            sb.Append("namespace ").Append(containingNamespace).AppendLine();
            sb.AppendLine("{");
        }
        else
        {
            sb.AppendLine("namespace Naxl.Demo");
            sb.AppendLine("{");
        }

        if (containingNamespace != "Naxl.Demo")
        {
            sb.AppendLine("    using Naxl.Demo;");
        }

        sb.AppendLine("    using Naxl.Core;");
        sb.AppendLine();

        sb.Append("    public static partial class ").AppendLine(containingTypeName);
        sb.AppendLine("    {");

        if (invocation.InterceptableLocation is not null)
        {
            sb.Append("        [global::System.Runtime.CompilerServices.InterceptsLocation(version: ")
                .Append(invocation.InterceptableLocation.Version)
                .Append(", data: ")
                .Append(SymbolDisplay.FormatLiteral(invocation.InterceptableLocation.Data, true))
                .AppendLine(")]");
        }

        var lambdaParamType = GetLambdaParameterType(invocation.Lambda);
        var parameters = GetLambdaParameters(invocation.Lambda);
        var interceptorParams = $"{parameters}, Func<{lambdaParamType}, {returnType}> _expr";

        sb.Append("        internal static ")
            .Append(returnType)
            .Append(' ')
            .Append(optimizedMethodName)
            .Append('(')
            .Append(interceptorParams)
            .Append(") => ");
        sb.Append(generatedBody.Trim()).AppendLine(";");

        sb.AppendLine("    }");
        sb.AppendLine("}");

        return sb.ToString();
    }

    private static string GetReturnType(NaxlDoInvocationModel invocation)
    {
        // Get the return type from the containing method's return type
        var methodDecl = invocation.Invocation?.Parent?.Parent as MethodDeclarationSyntax;
        if (methodDecl?.ReturnType is { } returnType)
        {
            return returnType.ToString();
        }

        // Fallback: try to infer from Do method's type parameters
        var doSymbol = invocation.DoSymbol;

        if (doSymbol.TypeParameters.Length >= 2)
        {
            var resultTypeParam = doSymbol.TypeParameters[doSymbol.TypeParameters.Length - 1];
            return $"Fetch<{resultTypeParam.Name}>";
        }

        if (doSymbol.TypeParameters.Length == 1)
        {
            var typeParam = doSymbol.TypeParameters[0];
            return $"Fetch<{typeParam.Name}>";
        }

        return "Fetch<object>";
    }

    private static string GetLambdaParameters(LambdaExpressionSyntax lambda)
    {
        SeparatedSyntaxList<ParameterSyntax> parameters;
        if (lambda is SimpleLambdaExpressionSyntax simple)
        {
            parameters = new SeparatedSyntaxList<ParameterSyntax>();
            parameters = parameters.Add(simple.Parameter);
        }
        else if (lambda is ParenthesizedLambdaExpressionSyntax parenthesized)
        {
            parameters = parenthesized.ParameterList.Parameters;
        }
        else
        {
            return "";
        }

        if (parameters.Count == 0)
            return "";

        return string.Join(", ", parameters.Select(p =>
        {
            var typeName = "string";
            if (p.Type is not null)
                typeName = p.Type.ToString();
            return $"{typeName} {p.Identifier.Text}";
        }));
    }

    private static string GetParameterNames(LambdaExpressionSyntax lambda)
    {
        SeparatedSyntaxList<ParameterSyntax> parameters;
        if (lambda is SimpleLambdaExpressionSyntax simple)
        {
            parameters = new SeparatedSyntaxList<ParameterSyntax>();
            parameters = parameters.Add(simple.Parameter);
        }
        else if (lambda is ParenthesizedLambdaExpressionSyntax parenthesized)
        {
            parameters = parenthesized.ParameterList.Parameters;
        }
        else
        {
            return "";
        }

        if (parameters.Count == 0)
            return "";

        return string.Join(", ", parameters.Select(p => p.Identifier.Text));
    }

    private static string GetLambdaParameterType(LambdaExpressionSyntax lambda)
    {
        if (lambda is SimpleLambdaExpressionSyntax simple)
        {
            if (simple.Parameter.Type is { } type)
                return type.ToString();
            return "string";
        }

        if (lambda is ParenthesizedLambdaExpressionSyntax parenthesized)
        {
            var parameters = parenthesized.ParameterList.Parameters;
            if (parameters.Count > 0 && parameters[0].Type is { } type)
                return type.ToString();
        }
        return "string";
    }
}
