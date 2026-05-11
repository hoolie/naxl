using System;
using System.Collections.Immutable;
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
    public static Result<NaxlDoInvocationSignature, ImmutableList<GenerationError>> Create(NaxlDoInvocationModel invocation)
    {
        try
        {
            var methodName = GetMethodName(invocation);

            return Result.Success<NaxlDoInvocationSignature, ImmutableList<GenerationError>>(new NaxlDoInvocationSignature(
                MethodName: methodName,
                OptimizedMethodName: methodName + "_Optimized",
                ReturnType: GetReturnType(invocation),
                LambdaParameterType: GetLambdaParameterType(invocation),
                LambdaParameters: GetLambdaParameters(invocation.Lambda)));
        }
        catch (InvalidOperationException ex)
        {
            return Result.Failure<NaxlDoInvocationSignature, ImmutableList<GenerationError>>(
                [new GenerationError(GeneratorDiagnostics.InvalidInvocationData, ex.Message)
                {
                    Location = invocation.Invocation.GetLocation()
                }]);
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

        return invocationType?.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)
            ?? throw new InvalidOperationException("Unable to determine generated method return type");
    }

    private static string GetLambdaParameters(LambdaExpressionSyntax lambda) =>
        string.Join(
            ", ",
            GetParameters(lambda).Select(static p => $"{(p.Type?.ToString() ?? "string")} {p.Identifier.Text}"));

    private static string GetLambdaParameterType(NaxlDoInvocationModel invocation) =>
        invocation.Lambda switch
        {
            SimpleLambdaExpressionSyntax { Parameter.Type: { } type } => type.ToString(),
            SimpleLambdaExpressionSyntax => InferTypeFromFirstArgument(invocation),
            ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: > 0 } parenthesized
                when parenthesized.ParameterList.Parameters[0].Type is { } type => type.ToString(),
            ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: > 0 } => InferTypeFromFirstArgument(invocation),
            _ => throw new InvalidOperationException("Lambda parameter type not specified")
        };

    private static SeparatedSyntaxList<ParameterSyntax> GetParameters(LambdaExpressionSyntax lambda) =>
        lambda switch
        {
            SimpleLambdaExpressionSyntax simple => new SeparatedSyntaxList<ParameterSyntax>().Add(simple.Parameter),
            ParenthesizedLambdaExpressionSyntax parenthesized => parenthesized.ParameterList.Parameters,
            _ => default
        };

    private static string InferTypeFromFirstArgument(NaxlDoInvocationModel invocation)
    {
        var firstArgument = invocation.Invocation.ArgumentList.Arguments.FirstOrDefault();
        var firstArgumentType = firstArgument is null
            ? null
            : invocation.SemanticModel.GetTypeInfo(firstArgument.Expression).Type;

        return firstArgumentType?.ToString()
            ?? throw new InvalidOperationException("Cannot infer lambda parameter type from arguments");
    }
}
