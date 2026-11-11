using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Naxl.Generator;

internal static class OptimizedMethodRenderer
{
    public static string Render(
        NaxlOptimizeMethodModel model,
        IReadOnlyList<InterceptableLocation> locations)
    {
        var sb = new StringBuilder();

        var usings = new SortedSet<string>(model.Usings, System.StringComparer.Ordinal)
        {
            "using System;",
            "using System.Collections.Generic;",
            "using System.Linq;",
            "using Naxl.Core;"
        };

        foreach (var usingDirective in usings)
            sb.AppendLine(usingDirective);

        sb.AppendLine();
        AppendInterceptsLocationAttribute(sb);

        var hasNamespace = !string.IsNullOrWhiteSpace(model.ContainingNamespace)
            && model.ContainingNamespace != "<global namespace>";

        if (hasNamespace)
        {
            sb.Append("namespace ").Append(model.ContainingNamespace).AppendLine();
            sb.AppendLine("{");
        }

        sb.Append("    ").Append(model.Accessibility).Append(' ')
            .Append(model.ContainingTypeDeclaration).Append(' ')
            .AppendLine(model.ContainingTypeName);
        sb.AppendLine("    {");

        foreach (var location in locations)
        {
            sb.Append("        [global::System.Runtime.CompilerServices.InterceptsLocation(version: ")
                .Append(location.Version)
                .Append(", data: ")
                .Append(Literal(location.Data).ToString())
                .AppendLine(")]");
        }

        sb.Append("        internal static ")
            .Append(model.ReturnType)
            .Append(' ')
            .Append(model.OptimizedMethodName)
            .Append(model.ParameterList)
            .Append(" => ")
            .Append(model.Body.Trim())
            .AppendLine(";");

        sb.AppendLine("    }");

        if (hasNamespace)
            sb.AppendLine("}");

        return sb.ToString();
    }

    private static void AppendInterceptsLocationAttribute(StringBuilder sb)
    {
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
    }
}
