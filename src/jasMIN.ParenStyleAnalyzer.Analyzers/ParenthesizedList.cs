using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace jasMIN.ParenStyleAnalyzer;

internal static class ParenthesizedList {
    internal static bool IsInvocation(ArgumentListSyntax list) =>
        list.Parent is InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax
            or ConstructorInitializerSyntax or PrimaryConstructorBaseTypeSyntax;

    internal static bool IsDeclaration(ParameterListSyntax list) =>
        list.Parent is BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax
            or DelegateDeclarationSyntax or TypeDeclarationSyntax;

    internal static bool? GetStyleOption(AnalyzerConfigOptions options, string key) {
        if (!options.TryGetValue(key, out var value)) {
            return true;
        }

        return bool.TryParse(value, out bool enabled) ? enabled : null;
    }

    internal static int FindIndentEnd(SourceText text, TextLine line) {
        int position = line.Start;
        while (position < line.End && text[position] is ' ' or '\t') {
            position++;
        }

        return position;
    }

    internal static bool TryGetBreak(SourceText text, SyntaxToken precedingToken, out TextSpan gap) {
        gap = default;
        if (
            precedingToken.IsMissing ||
            precedingToken.Kind() is not (SyntaxKind.OpenParenToken or SyntaxKind.CommaToken)
        ) {
            return false;
        }

        var previous = precedingToken.IsKind(SyntaxKind.OpenParenToken)
            ? precedingToken
            : precedingToken.GetPreviousToken(includeZeroWidth: true);
        var next = precedingToken.GetNextToken(includeZeroWidth: true);
        if (
            previous.IsMissing || next.IsMissing || next.IsKind(SyntaxKind.CloseParenToken) ||
            text.Lines.GetLineFromPosition(previous.Span.End).LineNumber !=
            text.Lines.GetLineFromPosition(next.SpanStart).LineNumber
        ) {
            return false;
        }

        // Insert after any inline comment before the following item.
        int start = next.SpanStart;
        while (start > precedingToken.Span.End && text[start - 1] is ' ' or '\t') {
            start--;
        }

        gap = TextSpan.FromBounds(start, next.SpanStart);
        return true;
    }

    internal static string GetLineBreak(SourceText text, TextLine line, AnalyzerConfigOptions options) {
        if (options.TryGetValue("end_of_line", out var value)) {
            switch (value) {
                case "lf":
                    return "\n";
                case "crlf":
                    return "\r\n";
                case "cr":
                    return "\r";
                default:
                    break;
            }
        }

        if (line.End == line.EndIncludingLineBreak && line.LineNumber > 0) {
            line = text.Lines[line.LineNumber - 1];
        }

        return line.End == line.EndIncludingLineBreak
            ? "\n"
            : text.ToString(TextSpan.FromBounds(line.End, line.EndIncludingLineBreak));
    }
}
