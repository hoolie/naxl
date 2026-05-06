using System;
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
                    static (ctx, _) => NaxlDoParser.TryParse(ctx))
                .Where(static x => x is not null);

        context.RegisterSourceOutput(naxlDoInvocations, static (spc, invocation) =>
        {
            if (invocation is null) 
                return;
            if (invocation.ContainingType is null || invocation.Dependencies is null)
                throw new InvalidOperationException("Required invocation data is missing");

            var dependencies = invocation.Dependencies;
            var optimizedDependencies = ClauseDependencies.Optimize(dependencies!);
            var plan = Plan.Build(optimizedDependencies, [], new Empty());

            var (syntaxTree, _) = Plan.Render(plan);
            var generatedBody = syntaxTree.ToFullString();

            var source = RenderPartialMethodAndInterceptor(invocation, generatedBody);

            var methodName = GetMethodName(invocation);
            var fileName = $"{invocation.ContainingType.Name}.{methodName}.g.cs";

            spc.AddSource(fileName, SourceText.From(source, Encoding.UTF8));
        });
    }

    private static string GetMethodName(NaxlDoInvocationModel invocation)
    {
        var parent = invocation.Invocation.Parent;
        switch (parent)
        {
            case MemberAccessExpressionSyntax memberAccess:
                return memberAccess.Name.Identifier.Text;
            case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax outerMember }:
                return outerMember.Name.Identifier.Text;
        }

        var current = invocation.Invocation.Parent;
        while (current is not null)
        {
            if (current is MethodDeclarationSyntax methodDecl)
                return methodDecl.Identifier.Text;
            current = current.Parent;
        }

        throw new InvalidOperationException("Unable to determine method name");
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

        var lambdaParamType = GetLambdaParameterType(invocation.Lambda, invocation);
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
        var methodDecl = invocation.Invocation.Parent?.Parent as MethodDeclarationSyntax;
        if (methodDecl?.ReturnType is { } returnType)
        {
            return returnType.ToString();
        }

        var doSymbol = invocation.DoSymbol;

        // todo use pattern matching and recursion
        switch (doSymbol.TypeParameters.Length)
        {
            case >= 2:
            {
                var resultTypeParam = doSymbol.TypeParameters[doSymbol.TypeParameters.Length - 1];
                return $"Fetch<{resultTypeParam.Name}>";
            }
            case 1:
            {
                var typeParam = doSymbol.TypeParameters[0];
                return $"Fetch<{typeParam.Name}>";
            }
            default:
                // todo: this is a hard failure
                return "Fetch<object>";
        }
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

        return string.Join(", ", parameters.Select(p => $"{(p.Type?.ToString() ?? "string")} {p.Identifier.Text}"));
    }

    private static string GetLambdaParameterType(LambdaExpressionSyntax lambda, NaxlDoInvocationModel invocation)
    {
        if (lambda is SimpleLambdaExpressionSyntax simple)
        {
            if (simple.Parameter.Type is { } type)
                return type.ToString();
            return InferTypeFromFirstArgument(invocation);
        }

        if (lambda is ParenthesizedLambdaExpressionSyntax parenthesized)
        {
            var parameters = parenthesized.ParameterList.Parameters;
            if (parameters.Count > 0 && parameters[0].Type is { } type)
                return type.ToString();
            if (parameters.Count > 0)
                return InferTypeFromFirstArgument(invocation);
        }
        throw new InvalidOperationException("Lambda parameter type not specified");
    }

    private static string InferTypeFromFirstArgument(NaxlDoInvocationModel invocation)
    {
        var args = invocation.Invocation.ArgumentList.Arguments;
        if (args.Count >= 1)
        {
            var firstArg = args[0];
            var firstArgType = invocation.SemanticModel.GetTypeInfo(firstArg.Expression).Type;
            if (firstArgType is { })
                return firstArgType.ToString();
        }
        throw new InvalidOperationException("Cannot infer lambda parameter type from arguments");
    }
}
