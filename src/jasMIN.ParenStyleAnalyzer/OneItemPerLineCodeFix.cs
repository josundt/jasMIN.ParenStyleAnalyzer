using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using System.Collections.Immutable;
using System.Composition;
using System.Globalization;
using System.Threading.Tasks;

namespace jasMIN.ParenStyleAnalyzer;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(OneItemPerLineCodeFix)), Shared]
public sealed class OneItemPerLineCodeFix : CodeFixProvider {
    private const string _title = "Put the next item on a new line";

    public override ImmutableArray<string> FixableDiagnosticIds =>
        ImmutableArray.Create(OneItemPerLineAnalyzer._invocationId, OneItemPerLineAnalyzer._declarationId);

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
            var precedingToken = root.FindToken(diagnostic.Location.SourceSpan.Start);
            if (precedingToken.Parent is not { } list || precedingToken.Span != diagnostic.Location.SourceSpan ||
                !OneItemPerLineAnalyzer.TryGetBreak(text, precedingToken, out var gap)) {
                continue;
            }

            var openingLine = text.Lines.GetLineFromPosition(list.SpanStart);
            var itemLine = text.Lines.GetLineFromPosition(gap.End);
            string indent = GetIndent(text, openingLine, itemLine, options);
            string lineBreak = GetLineBreak(text, itemLine, options);
            var change = new TextChange(gap, lineBreak + indent);
            context.RegisterCodeFix(CodeAction.Create(_title,
                _ => Task.FromResult(document.WithText(text.WithChanges(change))), _title), diagnostic);
        }
    }

    private static string GetIndent(SourceText text, TextLine openingLine, TextLine itemLine,
        AnalyzerConfigOptions options) {
        int openingIndentEnd = ParenthesizedList.FindIndentEnd(text, openingLine);
        if (itemLine.LineNumber != openingLine.LineNumber) {
            int itemIndentEnd = ParenthesizedList.FindIndentEnd(text, itemLine);
            if (itemIndentEnd - itemLine.Start > openingIndentEnd - openingLine.Start) {
                return text.ToString(TextSpan.FromBounds(itemLine.Start, itemIndentEnd));
            }
        }

        string baseIndent = text.ToString(TextSpan.FromBounds(openingLine.Start, openingIndentEnd));
        if (options.TryGetValue("indent_style", out var style) && style == "tab") {
            return baseIndent + "\t";
        }

        int size = options.TryGetValue("indent_size", out var value) &&
            int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) &&
            parsed is > 0 and <= 256 ? parsed : 4;
        return baseIndent + new string(' ', size);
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
