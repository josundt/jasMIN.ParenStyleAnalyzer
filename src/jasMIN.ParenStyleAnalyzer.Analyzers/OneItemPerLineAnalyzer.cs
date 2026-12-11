using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using System;
using System.Collections.Immutable;
using System.Linq;

namespace jasMIN.ParenStyleAnalyzer;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class OneItemPerLineAnalyzer : DiagnosticAnalyzer {
    internal const string _invocationId = "PAREN002";
    internal const string _declarationId = "PAREN003";

    private static readonly DiagnosticDescriptor _invocationRule = new(
        _invocationId,
        "Separate and indent arguments in wrapped calls",
        "{0}",
        "Formatting",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Separate subsequent arguments and align their indentation in already-wrapped calls."
    );
    private static readonly DiagnosticDescriptor _declarationRule = new(
        _declarationId,
        "Separate and indent parameters in wrapped declarations",
        "{0}",
        "Formatting",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Separate subsequent parameters and align their indentation in already-wrapped declarations."
    );

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [_invocationRule, _declarationRule];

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
                ReportViolations(
                    context,
                    arguments.Arguments,
                    arguments.OpenParenToken,
                    arguments.CloseParenToken,
                    _invocationRule,
                    "argument",
                    options
                );
                break;
            case ParameterListSyntax parameters when ParenthesizedList.IsDeclaration(parameters) &&
                IsEnabled(options, "paren_style_one_parameter_per_line"):
                ReportViolations(
                    context,
                    parameters.Parameters,
                    parameters.OpenParenToken,
                    parameters.CloseParenToken,
                    _declarationRule,
                    "parameter",
                    options
                );
                break;
            default:
                break;
        }
    }

    private static bool IsEnabled(AnalyzerConfigOptions options, string key) =>
        options.TryGetValue(key, out var value) && bool.TryParse(value, out bool enabled) && enabled;

    private static void ReportViolations<T>(
        SyntaxNodeAnalysisContext context,
        SeparatedSyntaxList<T> items,
        SyntaxToken open,
        SyntaxToken close,
        DiagnosticDescriptor rule,
        string itemKind,
        AnalyzerConfigOptions options
    ) where T : SyntaxNode {
        if (items.Count == 0 || open.IsMissing || close.IsMissing) {
            return;
        }

        var text = context.Node.SyntaxTree.GetText(context.CancellationToken);
        var openingLine = text.Lines.GetLineFromPosition(open.SpanStart);
        if (openingLine.LineNumber == text.Lines.GetLineFromPosition(close.SpanStart).LineNumber) {
            return;
        }

        var indentation = new ItemIndentation(options);
        int targetColumn = indentation.GetItemColumn(text, openingLine);
        for (int i = 0; i < items.Count; i++) {
            var item = items[i];
            var precedingToken = i == 0 ? open : items.GetSeparator(i - 1);
            if (item.IsMissing || item.Span.IsEmpty || precedingToken.IsMissing) {
                continue;
            }

            var itemLine = text.Lines.GetLineFromPosition(item.SpanStart);
            int itemColumn = i == 0 && itemLine.LineNumber == openingLine.LineNumber
                ? indentation.GetColumn(text, openingLine)
                : targetColumn;
            string? message = GetMessage(
                item,
                itemKind,
                text,
                itemLine,
                itemColumn,
                indentation,
                i > 0 && ParenthesizedList.TryGetBreak(text, precedingToken, out _)
            );
            if (message is not null) {
                context.ReportDiagnostic(Diagnostic.Create(rule, precedingToken.GetLocation(), message));
            }
        }
    }

    private static string? GetMessage(
        SyntaxNode item,
        string itemKind,
        SourceText text,
        TextLine itemLine,
        int itemColumn,
        ItemIndentation indentation,
        bool needsLineBreak
    ) {
        if (needsLineBreak) {
            return $"Move the {itemKind} to its own line and indent it";
        }

        if (indentation.GetColumn(text, itemLine) != itemColumn) {
            return $"Correct the {itemKind} indentation";
        }

        if (
            indentation.GetContinuationDelta(item, text, itemColumn, 0) != 0 ||
            indentation.GetBraceBodyAdjustments(item, text, itemColumn, 0).Any()
        ) {
            return $"Correct the indentation inside the {itemKind}";
        }

        return null;
    }
}
