using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using System.Collections.Immutable;
using System.Composition;
using System.Threading.Tasks;

namespace jasMIN.ParenStyleAnalyzer;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ClosingParenthesisCodeFix)), Shared]
public sealed class ClosingParenthesisCodeFix : CodeFixProvider {
    private const string _title = "Place closing parenthesis";

    public override ImmutableArray<string> FixableDiagnosticIds =>
        ImmutableArray.Create(ClosingParenthesisAnalyzer._id);

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context) {
        var document = context.Document;
        var root = await document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var text = await document.GetTextAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null) {
            return;
        }

        var options = document.Project.AnalyzerOptions.AnalyzerConfigOptionsProvider.GetOptions(root.SyntaxTree);
        foreach (var diagnostic in context.Diagnostics) {
            var node = root.FindToken(diagnostic.Location.SourceSpan.Start).Parent;
            if (node is null ||
                !ClosingParenthesisAnalyzer.TryGetChange(node, text, options, out var close, out var change) ||
                close.Span != diagnostic.Location.SourceSpan) {
                continue;
            }

            context.RegisterCodeFix(CodeAction.Create(_title,
                _ => Task.FromResult(document.WithText(text.WithChanges(change))), _title), diagnostic);
        }
    }
}
