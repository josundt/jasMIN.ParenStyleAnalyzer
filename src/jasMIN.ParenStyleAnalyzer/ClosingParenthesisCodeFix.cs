using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace jasMIN.ParenStyleAnalyzer;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ClosingParenthesisCodeFix)), Shared]
public sealed class ClosingParenthesisCodeFix : CodeFixProvider {
    private const string _equivalenceKey = "Place list parentheses";
    private static readonly FixAllProvider _fixAllProvider = ListFixAll.Create(GetChanges);

    public override ImmutableArray<string> FixableDiagnosticIds =>
        [ClosingParenthesisAnalyzer._id, ClosingParenthesisAnalyzer._headerId];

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
            var token = root.FindToken(diagnostic.Location.SourceSpan.Start);
            var changes = GetChanges(token, text, options, indentation).ToArray();
            if (changes.Length > 0) {
                context.RegisterCodeFix(
                    CodeAction.Create(
                        diagnostic.GetMessage(CultureInfo.InvariantCulture),
                        _ => Task.FromResult(document.WithText(text.WithChanges(changes))),
                        _equivalenceKey
                    ),
                    diagnostic
                );
            }
        }
    }

    private static IEnumerable<TextChange> GetChanges(
        SyntaxToken token,
        SourceText text,
        AnalyzerConfigOptions options,
        ItemIndentation indentation
    ) {
        if (token.Parent is not { } list) {
            yield break;
        }

        if (ClosingParenthesisAnalyzer.GetHeaderPlacement(list, text, options) is { } header) {
            if (header.OpeningGap is { } gap) {
                var line = text.Lines.GetLineFromPosition(header.Anchor.SpanStart);
                int targetColumn = indentation.GetItemColumn(text, line);
                string indent = indentation.CreateIndent(targetColumn);
                yield return new TextChange(gap, ParenthesizedList.GetLineBreak(text, line, options) + indent);

                foreach (var change in ShiftNestedLists(list, text, indentation, line, gap.End, targetColumn)) {
                    yield return change;
                }
            }

            if (header.ClosingChange is { } headerClosingChange) {
                yield return headerClosingChange;
            }

            yield break;
        }

        if (ClosingParenthesisAnalyzer.GetPlacement(list, text, options) is not { } placement) {
            yield break;
        }

        if (placement.WrapFirstItem) {
            foreach (
                var change in OneItemPerLineCodeFix.GetItemChanges(
                    placement.Anchor,
                    text,
                    options,
                    indentation,
                    wrapFirstItem: true
                )
            ) {
                yield return change;
            }
        }

        if (placement.ClosingChange is { } closingChange) {
            yield return closingChange;
        }
    }

    private static IEnumerable<TextChange> ShiftNestedLists(
        SyntaxNode header,
        SourceText text,
        ItemIndentation indentation,
        TextLine openingLine,
        int firstMovedPosition,
        int targetColumn
    ) {
        // Lists beginning on the moved line keep their relative indentation.
        int lastLine = openingLine.LineNumber;
        var movedText = TextSpan.FromBounds(firstMovedPosition, openingLine.End);
        foreach (var node in header.DescendantNodes(movedText)) {
            var (open, close) = node switch {
                ArgumentListSyntax arguments => (arguments.OpenParenToken, arguments.CloseParenToken),
                ParameterListSyntax parameters => (parameters.OpenParenToken, parameters.CloseParenToken),
                _ => default
            };
            if (open.RawKind != 0 && !open.IsMissing && !close.IsMissing && movedText.Contains(open.SpanStart)) {
                lastLine = System.Math.Max(lastLine, text.Lines.GetLineFromPosition(close.SpanStart).LineNumber);
            }
        }

        int delta = targetColumn - indentation.GetColumn(text, openingLine);
        for (int line = openingLine.LineNumber + 1; line <= lastLine; line++) {
            if (OneItemPerLineCodeFix.GetShiftedLineChange(header, text, indentation, text.Lines[line], delta) is { } change) {
                yield return change;
            }
        }
    }
}
