using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;

namespace jasMIN.ParenStyleAnalyzer;

internal static class ListFixAll {
    internal delegate IEnumerable<TextChange> GetListChanges(
        SyntaxToken token,
        SourceText text,
        AnalyzerConfigOptions options,
        ItemIndentation indentation
    );

    internal static FixAllProvider Create(GetListChanges getChanges) =>
        FixAllProvider.Create(
            (context, document, diagnostics) =>
                FixAllAsync(context, document, diagnostics, getChanges)
        );

    private static async Task<Document?> FixAllAsync(
        FixAllContext context,
        Document document,
        ImmutableArray<Diagnostic> diagnostics,
        GetListChanges getChanges
    ) {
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
            .Select(
                position => (
                    Position: position,
                    Depth: root.FindToken(position).Parent?.AncestorsAndSelf().Count(
                        node =>
                            node is ArgumentSyntax or ParameterSyntax or StatementSyntax or CatchFilterClauseSyntax
                    ) ?? 0)
            )
            .ToArray();

        // Format outer edits first so nested headers use their final indentation.
        // A catch filter runs after its declaration because the declaration can move the when clause.
        foreach (int depth in pending.Select(item => item.Depth).Distinct().OrderBy(depth => depth)) {
            context.CancellationToken.ThrowIfCancellationRequested();

            var changes = pending
                .Where(item => item.Depth == depth)
                .SelectMany(item => getChanges(root.FindToken(item.Position), text, options, indentation))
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
}
