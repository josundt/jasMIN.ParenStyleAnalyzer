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
    internal const string _headerId = "PAREN004";
    private static readonly DiagnosticDescriptor _rule = new(
        _id,
        "Use configured line breaks inside parentheses",
        "{0}",
        "Formatting",
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "Apply the configured line breaks immediately inside the parentheses of an already-wrapped call or declaration."
    );

    private static readonly DiagnosticDescriptor _headerRule = new(
        _headerId,
        "Wrap inside statement header parentheses",
        "{0}",
        "Formatting",
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "Add line breaks inside parentheses of already-wrapped statement headers."
    );

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [_rule, _headerRule];

    public override void Initialize(AnalysisContext context) {
        if (context is null) {
            throw new ArgumentNullException(nameof(context));
        }

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.ArgumentList, SyntaxKind.ParameterList);
        context.RegisterSyntaxNodeAction(
            AnalyzeHeader,
            SyntaxKind.IfStatement,
            SyntaxKind.WhileStatement,
            SyntaxKind.DoStatement,
            SyntaxKind.ForStatement,
            SyntaxKind.ForEachStatement,
            SyntaxKind.ForEachVariableStatement,
            SyntaxKind.SwitchStatement,
            SyntaxKind.UsingStatement,
            SyntaxKind.LockStatement,
            SyntaxKind.FixedStatement,
            SyntaxKind.CatchDeclaration,
            SyntaxKind.CatchFilterClause
        );
    }

    private static void Analyze(SyntaxNodeAnalysisContext context) {
        var options = context.Options.AnalyzerConfigOptionsProvider.GetOptions(context.Node.SyntaxTree);
        var text = context.Node.SyntaxTree.GetText(context.CancellationToken);
        if (GetPlacement(context.Node, text, options) is not { } placement) {
            return;
        }

        string item = context.Node is ArgumentListSyntax ? "argument" : "parameter";
        string message = GetMessage(item, placement.WrapFirstItem, placement.ClosingChange, text);
        context.ReportDiagnostic(Diagnostic.Create(_rule, placement.Anchor.GetLocation(), message));
    }

    private static string GetMessage(string item, bool wrapFirstItem, TextChange? closingChange, SourceText text) {
        if (closingChange is { } change &&
            text.Lines.GetLineFromPosition(change.Span.Start).LineNumber ==
                text.Lines.GetLineFromPosition(change.Span.End).LineNumber &&
            (change.NewText ?? "").IndexOfAny(['\r', '\n']) < 0) {
            return wrapFirstItem
                ? "Add a line break after '(' and align ')'"
                : "Align ')' with the opening line";
        }

        if (wrapFirstItem) {
            return closingChange.HasValue
                ? "Add line breaks after '(' and before ')'"
                : $"Move the first {item} to a new line";
        }

        return string.IsNullOrEmpty(closingChange?.NewText)
            ? $"Move ')' to the last {item}'s line"
            : "Move ')' to its own line";
    }

    internal static (SyntaxToken Anchor, bool WrapFirstItem, TextChange? ClosingChange)? GetPlacement(
        SyntaxNode node,
        SourceText text,
        AnalyzerConfigOptions options
    ) {
        SyntaxToken open;
        SyntaxToken close;
        string key;
        switch (node) {
            case ArgumentListSyntax arguments when arguments.Arguments.Count > 0 &&
                ParenthesizedList.IsInvocation(arguments):
                open = arguments.OpenParenToken;
                close = arguments.CloseParenToken;
                key = "paren_style_wrap_inside_invocation";
                break;
            case ParameterListSyntax parameters when parameters.Parameters.Count > 0 &&
                ParenthesizedList.IsDeclaration(parameters):
                open = parameters.OpenParenToken;
                close = parameters.CloseParenToken;
                key = "paren_style_wrap_inside_declaration";
                break;
            default:
                return null;
        }

        if (
            open.IsMissing || close.IsMissing ||
            ParenthesizedList.GetStyleOption(options, key) is not bool wrap
        ) {
            return null;
        }

        var openingLine = text.Lines.GetLineFromPosition(open.SpanStart);
        var closingLine = text.Lines.GetLineFromPosition(close.SpanStart);
        if (openingLine.LineNumber == closingLine.LineNumber) {
            return null;
        }

        bool wrapFirstItem = wrap && ParenthesizedList.TryGetBreak(text, open, out _);
        var closingChange = GetClosingChange(text, open, close, openingLine, closingLine, wrap);
        if (!wrapFirstItem && closingChange is null) {
            return null;
        }

        return (wrapFirstItem ? open : close, wrapFirstItem, closingChange);
    }

    private static void AnalyzeHeader(SyntaxNodeAnalysisContext context) {
        var options = context.Options.AnalyzerConfigOptionsProvider.GetOptions(context.Node.SyntaxTree);
        var text = context.Node.SyntaxTree.GetText(context.CancellationToken);
        if (GetHeaderPlacement(context.Node, text, options) is not { } placement) {
            return;
        }

        string message = placement.OpeningGap.HasValue && !placement.ClosingChange.HasValue
            ? "Add a line break after '('"
            : GetMessage("header", placement.OpeningGap.HasValue, placement.ClosingChange, text);
        context.ReportDiagnostic(Diagnostic.Create(_headerRule, placement.Anchor.GetLocation(), message));
    }

    internal static (SyntaxToken Anchor, TextSpan? OpeningGap, TextChange? ClosingChange)? GetHeaderPlacement(
        SyntaxNode node,
        SourceText text,
        AnalyzerConfigOptions options
    ) {
        if (ParenthesizedList.GetStyleOption(options, "paren_style_wrap_inside_statement") != true) {
            return null;
        }

        var (open, close) = node switch {
            IfStatementSyntax statement => (statement.OpenParenToken, statement.CloseParenToken),
            WhileStatementSyntax statement => (statement.OpenParenToken, statement.CloseParenToken),
            DoStatementSyntax statement => (statement.OpenParenToken, statement.CloseParenToken),
            ForStatementSyntax statement => (statement.OpenParenToken, statement.CloseParenToken),
            CommonForEachStatementSyntax statement => (statement.OpenParenToken, statement.CloseParenToken),
            SwitchStatementSyntax statement => (statement.OpenParenToken, statement.CloseParenToken),
            UsingStatementSyntax statement => (statement.OpenParenToken, statement.CloseParenToken),
            LockStatementSyntax statement => (statement.OpenParenToken, statement.CloseParenToken),
            FixedStatementSyntax statement => (statement.OpenParenToken, statement.CloseParenToken),
            CatchDeclarationSyntax clause => (clause.OpenParenToken, clause.CloseParenToken),
            CatchFilterClauseSyntax clause => (clause.OpenParenToken, clause.CloseParenToken),
            _ => default
        };
        if (open.RawKind == 0 || open.IsMissing || close.IsMissing) {
            return null;
        }

        var openingLine = text.Lines.GetLineFromPosition(open.SpanStart);
        var closingLine = text.Lines.GetLineFromPosition(close.SpanStart);
        if (openingLine.LineNumber == closingLine.LineNumber) {
            return null;
        }

        TextSpan? openingGap = ParenthesizedList.TryGetBreak(text, open, out var gap)
            ? gap
            : null;
        var closingChange = GetClosingChange(text, open, close, openingLine, closingLine, wrap: true);
        if (!openingGap.HasValue && !closingChange.HasValue) {
            return null;
        }

        return (openingGap.HasValue ? open : close, openingGap, closingChange);
    }

    private static TextChange? GetClosingChange(
        SourceText text,
        SyntaxToken open,
        SyntaxToken close,
        TextLine openingLine,
        TextLine closingLine,
        bool wrap
    ) {
        var last = close.GetPreviousToken(includeZeroWidth: true);
        if (last == open || last.IsMissing) {
            return null;
        }

        var lastLine = text.Lines.GetLineFromPosition(last.Span.End);
        bool hasClosingBreak = lastLine.LineNumber != closingLine.LineNumber;
        if (wrap && hasClosingBreak) {
            return GetClosingIndentationChange(text, open, close, openingLine, closingLine);
        }

        if (wrap == hasClosingBreak) {
            return null;
        }

        // A comment or directive in the gap can make changing its line break unsafe.
        var gap = TextSpan.FromBounds(last.Span.End, close.SpanStart);
        if (!string.IsNullOrWhiteSpace(text.ToString(gap))) {
            return null;
        }

        if (!wrap) {
            return new TextChange(gap, "");
        }

        int indentEnd = ParenthesizedList.FindIndentEnd(text, openingLine);
        string indent = text.ToString(TextSpan.FromBounds(openingLine.Start, indentEnd));
        string eol = text.ToString(TextSpan.FromBounds(openingLine.End, openingLine.EndIncludingLineBreak));
        return new TextChange(gap, eol + indent);
    }

    private static TextChange? GetClosingIndentationChange(
        SourceText text,
        SyntaxToken open,
        SyntaxToken close,
        TextLine openingLine,
        TextLine closingLine
    ) {
        if (ParenthesizedList.FindIndentEnd(text, closingLine) != close.SpanStart) {
            return null;
        }

        var trivia = open.Parent!.FindTrivia(closingLine.Start);
        if (trivia.SpanStart < closingLine.Start && trivia.Span.Contains(closingLine.Start)) {
            return null;
        }

        int indentEnd = ParenthesizedList.FindIndentEnd(text, openingLine);
        string indent = text.ToString(TextSpan.FromBounds(openingLine.Start, indentEnd));
        var closingIndent = TextSpan.FromBounds(closingLine.Start, close.SpanStart);
        return text.ToString(closingIndent) == indent ? null : new TextChange(closingIndent, indent);
    }
}
