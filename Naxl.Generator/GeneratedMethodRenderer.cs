using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Naxl.Generator;

internal static class GeneratedMethodRenderer
{
    public static string Render(
        NaxlDoInvocationModel invocation,
        NaxlDoInvocationSignature signature,
        string generatedBody)
    {
        var containingNamespace = invocation.ContainingType.ContainingNamespace?.ToDisplayString();
        var containingTypeName = invocation.ContainingType.Name;
        var interceptorParams = signature.InterceptorParameters;

        var sb = new StringBuilder();
        var sourceUsings = new HashSet<string>(
            invocation.Invocation.SyntaxTree.GetCompilationUnitRoot().Usings
                .Select(static directive => directive.ToFullString().Trim())
                .Where(static directive => !string.IsNullOrWhiteSpace(directive)),
            StringComparer.Ordinal)
        {
            "using System;",
            "using System.Collections.Generic;",
            "using System.Linq;",
            "using Naxl.Core;"
        };

        foreach (var usingDirective in sourceUsings.OrderBy(static directive => directive))
            sb.AppendLine(usingDirective);

        sb.AppendLine();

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

        var hasNamespace = !string.IsNullOrWhiteSpace(containingNamespace)
            && containingNamespace != "<global namespace>";

        if (hasNamespace)
        {
            sb.Append("namespace ").Append(containingNamespace).AppendLine();
            sb.AppendLine("{");
        }

        sb.Append("    ").Append(GetAccessibility(invocation.ContainingType)).Append(" static partial class ").AppendLine(containingTypeName);
        sb.AppendLine("    {");

        if (invocation.InterceptableLocation is not null)
        {
            sb.Append("        [global::System.Runtime.CompilerServices.InterceptsLocation(version: ")
                .Append(invocation.InterceptableLocation.Version)
                .Append(", data: ")
                .Append(Literal(invocation.InterceptableLocation.Data).ToString())
                .AppendLine(")]");
        }

        sb.Append("        internal static ")
            .Append(signature.ReturnType)
            .Append(' ')
            .Append(signature.OptimizedMethodName)
            .Append('(')
            .Append(interceptorParams)
            .Append(") => ")
            .Append(generatedBody.Trim())
            .AppendLine(";");

        sb.AppendLine("    }");

        if (hasNamespace)
            sb.AppendLine("}");

        return sb.ToString();
    }

    private static string GetAccessibility(ITypeSymbol type) =>
        type.DeclaredAccessibility switch
        {
            Accessibility.Public => "public",
            Accessibility.Internal => "internal",
            Accessibility.Private => "private",
            Accessibility.Protected => "protected",
            Accessibility.ProtectedOrInternal => "protected internal",
            Accessibility.ProtectedAndInternal => "private protected",
            _ => "internal"
        };
}
