using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading.Tasks;

namespace jasMIN.ParenStyleAnalyzer;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(OneItemPerLineCodeFix)), Shared]
public sealed class OneItemPerLineCodeFix : CodeFixProvider {
    private const string _title = "Format the list item";
    private static readonly FixAllProvider _fixAllProvider = FixAllProvider.Create(FixAllAsync);

    public override ImmutableArray<string> FixableDiagnosticIds =>
        ImmutableArray.Create(OneItemPerLineAnalyzer._invocationId, OneItemPerLineAnalyzer._declarationId);

    public override FixAllProvider GetFixAllProvider() => _fixAllProvider;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context) {
        var document = context.Document;
        var root = await document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var text = await document.GetTextAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null) {
            return;
        }

        var options = document.Project.AnalyzerOptions.AnalyzerConfigOptionsProvider.GetOptions(root.SyntaxTree);
        var indentation = new ItemIndentation(options);
        foreach (var diagnostic in context.Diagnostics) {
            int position = diagnostic.Location.SourceSpan.Start;
            var changes = GetChanges(root.FindToken(position), text, options, indentation).ToArray();
            if (changes.Length > 0) {
                context.RegisterCodeFix(CodeAction.Create(_title,
                    _ => Task.FromResult(document.WithText(text.WithChanges(changes))), _title), diagnostic);
            }
        }
    }

    private static async Task<Document?> FixAllAsync(FixAllContext context, Document document,
        ImmutableArray<Diagnostic> diagnostics) {
        var root = await document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var text = await document.GetTextAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null) {
            return document;
        }

        var options = document.Project.AnalyzerOptions.AnalyzerConfigOptionsProvider.GetOptions(root.SyntaxTree);
        var indentation = new ItemIndentation(options);
        var pending = diagnostics.Select(diagnostic => diagnostic.Location.SourceSpan.Start)
            .Distinct()
            .OrderBy(position => position)
            .Select(position => (
                Position: position,
                Depth: root.FindToken(position).Parent?.Ancestors()
                    .Count(node => node is ArgumentSyntax or ParameterSyntax) ?? 0))
            .ToArray();

        // Format outer items first so nested lists see their opening line's final indentation.
        foreach (int depth in pending.Select(item => item.Depth).Distinct().OrderBy(depth => depth)) {
            context.CancellationToken.ThrowIfCancellationRequested();

            var changes = pending
                .Where(item => item.Depth == depth)
                .SelectMany(item => GetChanges(root.FindToken(item.Position), text, options, indentation))
                .OrderBy(change => change.Span.Start)
                .ToArray();

            if (changes.Length == 0) {
                continue;
            }

            int nextChange = 0;
            int offset = 0;
            for (int i = 0; i < pending.Length; i++) {
                int position = pending[i].Position;
                while (nextChange < changes.Length && changes[nextChange].Span.End <= position) {
                    var change = changes[nextChange++];
                    offset += (change.NewText?.Length ?? 0) - change.Span.Length;
                }

                pending[i].Position += offset;
            }

            text = text.WithChanges(changes);
            root = await root.SyntaxTree.WithChangedText(text).GetRootAsync(context.CancellationToken).ConfigureAwait(false);
        }

        return document.WithText(text);
    }

    private static IEnumerable<TextChange> GetChanges(SyntaxToken precedingToken, SourceText text,
        AnalyzerConfigOptions options, ItemIndentation indentation) {
        var list = precedingToken.Parent;
        if (list is not (ArgumentListSyntax or ParameterListSyntax)) {
            yield break;
        }

        var nextToken = precedingToken.GetNextToken(includeZeroWidth: true);
        var item = nextToken.Parent?.AncestorsAndSelf().FirstOrDefault(node => node.Parent == list);
        if (item is not (ArgumentSyntax or ParameterSyntax) || item.IsMissing || item.Span.IsEmpty) {
            yield break;
        }

        var openingLine = text.Lines.GetLineFromPosition(list.SpanStart);
        var itemLine = text.Lines.GetLineFromPosition(item.SpanStart);
        int targetColumn = indentation.GetItemColumn(text, openingLine);
        int delta = targetColumn - indentation.GetColumn(text, itemLine);
        string indent = indentation.CreateIndent(targetColumn);

        if (GetFirstLineChange(precedingToken, item, text, options, itemLine, delta, indent) is { } firstLineChange) {
            yield return firstLineChange;
        }

        foreach (var change in GetContinuationChanges(item, text, indentation, itemLine, targetColumn, delta)) {
            yield return change;
        }
    }

    private static TextChange? GetFirstLineChange(SyntaxToken precedingToken, SyntaxNode item, SourceText text,
        AnalyzerConfigOptions options, TextLine itemLine, int delta, string indent) {
        if (OneItemPerLineAnalyzer.TryGetBreak(text, precedingToken, out var gap)) {
            return new TextChange(gap, GetLineBreak(text, itemLine, options) + indent);
        }

        if (delta == 0) {
            return null;
        }

        int indentEnd = ParenthesizedList.FindIndentEnd(text, itemLine);
        var trivia = item.Parent!.FindTrivia(indentEnd);
        if (trivia.SpanStart >= indentEnd || !trivia.Span.Contains(indentEnd)) {
            return new TextChange(TextSpan.FromBounds(itemLine.Start, indentEnd), indent);
        }

        // The line starts inside a block comment, so move the item without editing the comment.
        int start = item.SpanStart;
        while (start > indentEnd && text[start - 1] is ' ' or '\t') {
            start--;
        }

        return new TextChange(TextSpan.FromBounds(start, item.SpanStart),
            GetLineBreak(text, itemLine, options) + indent);
    }

    private static IEnumerable<TextChange> GetContinuationChanges(SyntaxNode item, SourceText text,
        ItemIndentation indentation, TextLine itemLine, int targetColumn, int delta) {
        int continuationDelta = indentation.GetContinuationDelta(item, text, targetColumn, delta);
        var braceBodyAdjustments = indentation
            .GetBraceBodyAdjustments(item, text, targetColumn, continuationDelta).ToArray();
        if (continuationDelta == 0 && braceBodyAdjustments.Length == 0) {
            yield break;
        }

        int adjustmentIndex = 0;
        int lastLine = text.Lines.GetLineFromPosition(item.Span.End - 1).LineNumber;
        for (int lineNumber = itemLine.LineNumber + 1; lineNumber <= lastLine; lineNumber++) {
            while (adjustmentIndex < braceBodyAdjustments.Length &&
                braceBodyAdjustments[adjustmentIndex].LastLine < lineNumber) {
                adjustmentIndex++;
            }

            int lineDelta = adjustmentIndex < braceBodyAdjustments.Length &&
                braceBodyAdjustments[adjustmentIndex].FirstLine <= lineNumber
                ? braceBodyAdjustments[adjustmentIndex].Delta
                : continuationDelta;
            if (lineDelta != 0 &&
                GetShiftedLineChange(item, text, indentation, text.Lines[lineNumber], lineDelta) is { } change) {
                yield return change;
            }
        }
    }

    private static TextChange? GetShiftedLineChange(SyntaxNode item, SourceText text, ItemIndentation indentation,
        TextLine line, int lineDelta) {
        int indentEnd = ParenthesizedList.FindIndentEnd(text, line);
        if (indentEnd == line.End || IsInsideMultilineContent(item, indentEnd)) {
            return null;
        }

        int column = indentation.GetColumn(text, line);
        int shiftedColumn = Math.Max(0, column + lineDelta);
        return shiftedColumn != column
            ? new TextChange(TextSpan.FromBounds(line.Start, indentEnd), indentation.CreateIndent(shiftedColumn))
            : null;
    }

    private static bool IsInsideMultilineContent(SyntaxNode item, int position) {
        var trivia = item.FindTrivia(position, findInsideTrivia: true);
        var token = item.FindToken(position, findInsideTrivia: true);
        return (trivia.SpanStart < position && trivia.Span.Contains(position)) ||
            token.SpanStart < position && token.Span.Contains(position) ||
            token.Parent?.AncestorsAndSelf().Any(node =>
                node is InterpolatedStringExpressionSyntax && node.SpanStart < position) == true;
    }

    private static string GetLineBreak(SourceText text, TextLine line, AnalyzerConfigOptions options) {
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
