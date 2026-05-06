using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Naxl.Generator;

internal sealed record NaxlDoInvocationSignature(
    string MethodName,
    string OptimizedMethodName,
    string ReturnType,
    string LambdaParameterType,
    string LambdaParameters);

internal static class NaxlDoInvocationSignatures
{
    public static bool TryCreate(
        NaxlDoInvocationModel invocation,
        out NaxlDoInvocationSignature? signature,
        out Diagnostic? diagnostic)
    {
        try
        {
            var methodName = GetMethodName(invocation);
            signature = new NaxlDoInvocationSignature(
                MethodName: methodName,
                OptimizedMethodName: methodName + "_Optimized",
                ReturnType: GetReturnType(invocation),
                LambdaParameterType: GetLambdaParameterType(invocation.Lambda, invocation),
                LambdaParameters: GetLambdaParameters(invocation.Lambda));
            diagnostic = null;
            return true;
        }
        catch (InvalidOperationException ex)
        {
            signature = null;
            diagnostic = Diagnostic.Create(
                GeneratorDiagnostics.InvalidInvocationData,
                invocation.Invocation.GetLocation(),
                ex.Message);
            return false;
        }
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

    private static string GetReturnType(NaxlDoInvocationModel invocation)
    {
        var methodDecl = invocation.Invocation.Parent?.Parent as MethodDeclarationSyntax;
        if (methodDecl?.ReturnType is { } returnType)
            return returnType.ToString();

        var invocationType = invocation.SemanticModel.GetTypeInfo(invocation.Invocation).ConvertedType
            ?? invocation.SemanticModel.GetTypeInfo(invocation.Invocation).Type;

        if (invocationType is null)
            throw new InvalidOperationException("Unable to determine generated method return type");

        return invocationType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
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
            var firstArgType = invocation.SemanticModel.GetTypeInfo(args[0].Expression).Type;
            if (firstArgType is not null)
                return firstArgType.ToString();
        }

        throw new InvalidOperationException("Cannot infer lambda parameter type from arguments");
    }
}
