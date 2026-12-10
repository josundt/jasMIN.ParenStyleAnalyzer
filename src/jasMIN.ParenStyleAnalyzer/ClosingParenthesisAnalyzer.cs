using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using System;
using System.Collections.Immutable;

namespace jasMIN.ParenStyleAnalyzer;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ClosingParenthesisAnalyzer : DiagnosticAnalyzer {
    internal const string _id = "PAREN001";
    private static readonly DiagnosticDescriptor _rule = new(
        _id, "Place closing parenthesis", "Put ')' {0}",
        "Formatting", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(_rule);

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
        var text = context.Node.SyntaxTree.GetText(context.CancellationToken);
        if (TryGetChange(context.Node, text, options, out var close, out var change)) {
            context.ReportDiagnostic(Diagnostic.Create(_rule, close.GetLocation(),
                string.IsNullOrEmpty(change.NewText) ? "on the last item's line" : "on its own line"));
        }
    }

    internal static bool TryGetChange(SyntaxNode node, SourceText text, AnalyzerConfigOptions options,
        out SyntaxToken close, out TextChange change) {
        close = default;
        change = default;
        SyntaxToken open;
        string key;
        switch (node) {
            case ArgumentListSyntax arguments when arguments.Arguments.Count > 0 &&
                arguments.Parent is InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax
                    or ConstructorInitializerSyntax or PrimaryConstructorBaseTypeSyntax:
                open = arguments.OpenParenToken;
                close = arguments.CloseParenToken;
                key = "paren_layout_wrap_before_invocation_rpar";
                break;
            case ParameterListSyntax parameters when parameters.Parameters.Count > 0 &&
                parameters.Parent is BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax
                    or DelegateDeclarationSyntax or TypeDeclarationSyntax:
                open = parameters.OpenParenToken;
                close = parameters.CloseParenToken;
                key = "paren_layout_wrap_before_declaration_rpar";
                break;
            default:
                return false;
        }

        if (open.IsMissing || close.IsMissing ||
            !options.TryGetValue(key, out var value) || !bool.TryParse(value, out bool wrap)) {
            return false;
        }

        var last = close.GetPreviousToken(includeZeroWidth: true);
        if (last == open || last.IsMissing) {
            return false;
        }

        var openingLine = text.Lines.GetLineFromPosition(open.SpanStart);
        var closingLine = text.Lines.GetLineFromPosition(close.SpanStart);
        var lastLine = text.Lines.GetLineFromPosition(last.Span.End);
        bool hasClosingBreak = lastLine.LineNumber != closingLine.LineNumber;
        if (openingLine.LineNumber == closingLine.LineNumber || wrap == hasClosingBreak) {
            return false;
        }

        // A comment or directive in the gap can make changing its line break unsafe.
        var gap = TextSpan.FromBounds(last.Span.End, close.SpanStart);
        if (!string.IsNullOrWhiteSpace(text.ToString(gap))) {
            return false;
        }

        if (!wrap) {
            change = new TextChange(gap, "");
            return true;
        }

        int indentEnd = openingLine.Start;
        while (indentEnd < open.SpanStart && (text[indentEnd] == ' ' || text[indentEnd] == '\t')) {
            indentEnd++;
        }

        string indent = text.ToString(TextSpan.FromBounds(openingLine.Start, indentEnd));
        string eol = text.ToString(TextSpan.FromBounds(openingLine.End, openingLine.EndIncludingLineBreak));
        change = new TextChange(gap, eol + indent);
        return true;
    }
}
