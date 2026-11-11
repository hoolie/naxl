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
    string InterceptorParameters);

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
                InterceptorParameters: GetInterceptorParameters(invocation)));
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
        var invocationType = invocation.SemanticModel.GetTypeInfo(invocation.Invocation).Type
            ?? invocation.SemanticModel.GetTypeInfo(invocation.Invocation).ConvertedType;

        if (invocationType is not null)
            return invocationType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);

        var methodDecl = invocation.Invocation.Parent?.Parent as MethodDeclarationSyntax;
        if (methodDecl?.ReturnType is { } returnType)
            return returnType.ToString();

        throw new InvalidOperationException("Unable to determine generated method return type");
    }

    private static string GetInterceptorParameters(NaxlDoInvocationModel invocation)
    {
        var capturedParameters = invocation.CapturedArguments
            .Select((argument, index) => $"{GetArgumentType(invocation, argument)} {GetArgumentName(argument, index)}");

        var delegateParameter = $"{GetDelegateType(invocation)} _expr";

        return string.Join(", ", capturedParameters.Append(delegateParameter));
    }

    private static SeparatedSyntaxList<ParameterSyntax> GetParameters(LambdaExpressionSyntax lambda) =>
        lambda switch
        {
            SimpleLambdaExpressionSyntax simple => new SeparatedSyntaxList<ParameterSyntax>().Add(simple.Parameter),
            ParenthesizedLambdaExpressionSyntax parenthesized => parenthesized.ParameterList.Parameters,
            _ => default
        };

    private static string GetDelegateType(NaxlDoInvocationModel invocation)
    {
        var lambdaType = invocation.SemanticModel.GetTypeInfo(invocation.Lambda).ConvertedType
            ?? invocation.SemanticModel.GetTypeInfo(invocation.Lambda).Type;

        if (lambdaType is not null)
            return lambdaType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);

        var parameterTypes = GetLambdaParameterTypes(invocation);
        var returnType = GetReturnType(invocation);

        return parameterTypes.Length == 0
            ? $"Func<{returnType}>"
            : $"Func<{string.Join(", ", parameterTypes.Append(returnType))}>";
    }

    private static ImmutableArray<string> GetLambdaParameterTypes(NaxlDoInvocationModel invocation)
    {
        var parameters = GetParameters(invocation.Lambda);
        var capturedArguments = invocation.CapturedArguments;

        if (parameters.Count != capturedArguments.Count)
            throw new InvalidOperationException("Naxl.Do(...) requires the lambda to declare the same number of parameters as the captured arguments.");

        var builder = ImmutableArray.CreateBuilder<string>(parameters.Count);
        for (var i = 0; i < parameters.Count; i++)
        {
            builder.Add(parameters[i].Type?.ToString() ?? GetArgumentType(invocation, capturedArguments[i]));
        }

        return builder.MoveToImmutable();
    }

    private static string GetArgumentType(NaxlDoInvocationModel invocation, ArgumentSyntax argument)
    {
        var type = invocation.SemanticModel.GetTypeInfo(argument.Expression).ConvertedType
            ?? invocation.SemanticModel.GetTypeInfo(argument.Expression).Type;

        return type?.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)
            ?? throw new InvalidOperationException("Cannot infer lambda parameter type from arguments");
    }

    private static string GetArgumentName(ArgumentSyntax argument, int index) =>
        argument.Expression switch
        {
            IdentifierNameSyntax identifier => identifier.Identifier.Text,
            _ => $"arg{index + 1}"
        };
}
