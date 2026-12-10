using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using System;
using System.Collections.Immutable;

namespace jasMIN.ParenStyleAnalyzer;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class OneItemPerLineAnalyzer : DiagnosticAnalyzer {
    internal const string _invocationId = "PAREN002";
    internal const string _declarationId = "PAREN003";

    private static readonly DiagnosticDescriptor _invocationRule = new(
        _invocationId, "Use one argument per line", "Put the next argument on a new line",
        "Formatting", DiagnosticSeverity.Warning, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor _declarationRule = new(
        _declarationId, "Use one parameter per line", "Put the next parameter on a new line",
        "Formatting", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(_invocationRule, _declarationRule);

    public override void Initialize(AnalysisContext context) {
        if (context is null) {
            throw new ArgumentNullException(nameof(context));
        }

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.ArgumentList, SyntaxKind.ParameterList);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context) {
        var options = context.Options.AnalyzerConfigOptionsProvider.GetOptions(context.Node.SyntaxTree);
        switch (context.Node) {
            case ArgumentListSyntax arguments when ParenthesizedList.IsInvocation(arguments) &&
                IsEnabled(options, "paren_style_one_argument_per_line"):
                ReportViolations(context, arguments.Arguments, arguments.OpenParenToken,
                    arguments.CloseParenToken, _invocationRule);
                break;
            case ParameterListSyntax parameters when ParenthesizedList.IsDeclaration(parameters) &&
                IsEnabled(options, "paren_style_one_parameter_per_line"):
                ReportViolations(context, parameters.Parameters, parameters.OpenParenToken,
                    parameters.CloseParenToken, _declarationRule);
                break;
        }
    }

    private static bool IsEnabled(AnalyzerConfigOptions options, string key) =>
        options.TryGetValue(key, out var value) && bool.TryParse(value, out bool enabled) && enabled;

    private static void ReportViolations<T>(SyntaxNodeAnalysisContext context, SeparatedSyntaxList<T> items,
        SyntaxToken open, SyntaxToken close, DiagnosticDescriptor rule) where T : SyntaxNode {
        if (items.Count == 0 || open.IsMissing || close.IsMissing) {
            return;
        }

        var text = context.Node.SyntaxTree.GetText(context.CancellationToken);
        if (text.Lines.GetLineFromPosition(open.SpanStart).LineNumber ==
            text.Lines.GetLineFromPosition(close.SpanStart).LineNumber) {
            return;
        }

        if (TryGetBreak(text, open, out _)) {
            context.ReportDiagnostic(Diagnostic.Create(rule, open.GetLocation()));
        }

        for (int i = 0; i < items.Count - 1; i++) {
            var separator = items.GetSeparator(i);
            if (TryGetBreak(text, separator, out _)) {
                context.ReportDiagnostic(Diagnostic.Create(rule, separator.GetLocation()));
            }
        }
    }

    internal static bool TryGetBreak(SourceText text, SyntaxToken precedingToken, out TextSpan gap) {
        gap = default;
        if (precedingToken.IsMissing ||
            precedingToken.Kind() is not (SyntaxKind.OpenParenToken or SyntaxKind.CommaToken)) {
            return false;
        }

        var previous = precedingToken.IsKind(SyntaxKind.OpenParenToken)
            ? precedingToken
            : precedingToken.GetPreviousToken(includeZeroWidth: true);
        var next = precedingToken.GetNextToken(includeZeroWidth: true);
        if (previous.IsMissing || next.IsMissing || next.IsKind(SyntaxKind.CloseParenToken) ||
            text.Lines.GetLineFromPosition(previous.Span.End).LineNumber !=
            text.Lines.GetLineFromPosition(next.SpanStart).LineNumber) {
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
}
