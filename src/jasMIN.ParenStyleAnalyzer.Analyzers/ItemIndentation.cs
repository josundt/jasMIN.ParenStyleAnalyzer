using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace jasMIN.ParenStyleAnalyzer;

internal sealed class ItemIndentation {
    private readonly bool _useTabs;
    private readonly int _indentSize;
    private readonly int _tabWidth;

    internal ItemIndentation(AnalyzerConfigOptions options) {
        this._useTabs = options.TryGetValue("indent_style", out var style) && style == "tab";
        int size = ReadSize(options, "indent_size", 0);
        this._tabWidth = ReadSize(options, "tab_width", size > 0 ? size : 4);
        this._indentSize = size > 0 ? size : this._tabWidth;
    }

    internal int GetItemColumn(SourceText text, TextLine openingLine) =>
        this.GetColumn(text, openingLine) + this._indentSize;

    internal int GetContinuationDelta(SyntaxNode item, SourceText text, int targetColumn, int itemDelta) {
        var expression = GetItemExpression(item);
        if (expression is AnonymousFunctionExpressionSyntax lambda) {
            expression = lambda.ExpressionBody;
        }

        // A leading dot needs a continuation level even if moving the item's first line
        // leaves its indentation unchanged, such as when splitting two inline arguments.
        int delta = itemDelta;
        while (expression is not null) {
            switch (expression) {
                case InvocationExpressionSyntax invocation:
                    expression = invocation.Expression;
                    break;
                case MemberAccessExpressionSyntax member:
                    var line = text.Lines.GetLineFromPosition(member.OperatorToken.SpanStart);
                    if (member.OperatorToken.SpanStart == ParenthesizedList.FindIndentEnd(text, line)) {
                        delta = Math.Max(delta, targetColumn + this._indentSize - this.GetColumn(text, line));
                    }

                    expression = member.Expression;
                    break;
                case ParenthesizedExpressionSyntax parenthesized:
                    expression = parenthesized.Expression;
                    break;
                default:
                    return delta;
            }
        }

        return delta;
    }

    internal IEnumerable<(int FirstLine, int LastLine, int Delta)> GetBraceBodyAdjustments(
        SyntaxNode item,
        SourceText text,
        int targetColumn,
        int continuationDelta
    ) {
        if (GetBraceBody(item) is not { } body || body.Open.IsMissing || body.Close.IsMissing) {
            yield break;
        }

        var itemLine = text.Lines.GetLineFromPosition(item.SpanStart);
        var ownerLine = text.Lines.GetLineFromPosition(body.Owner.SpanStart);
        int braceLineNumber = text.Lines.GetLineFromPosition(body.Open.SpanStart).LineNumber;
        int baseColumn = ownerLine.LineNumber == itemLine.LineNumber
            ? targetColumn
            : Math.Max(0, this.GetColumn(text, ownerLine) + continuationDelta);

        foreach (
            var adjustment in this.GetBraceMemberAdjustments(
                body.Body,
                text,
                braceLineNumber,
                baseColumn + this._indentSize,
                continuationDelta
            )
        ) {
            yield return adjustment;
        }

        var closeLine = text.Lines.GetLineFromPosition(body.Close.SpanStart);
        if (
            this.TryGetBraceLineDelta(
                text,
                closeLine,
                body.Close.SpanStart,
                braceLineNumber,
                baseColumn,
                continuationDelta,
                out int delta
            )
        ) {
            yield return (closeLine.LineNumber, closeLine.LineNumber, delta);
        }
    }

    private static (SyntaxNode Owner, SyntaxNode Body, SyntaxToken Open, SyntaxToken Close)? GetBraceBody(SyntaxNode item) {
        var expression = GetItemExpression(item);
        if (expression is AnonymousFunctionExpressionSyntax { ExpressionBody: { } expressionBody }) {
            expression = expressionBody;
        }

        return expression switch {
            BaseObjectCreationExpressionSyntax { Initializer: { } initializer } creation =>
                (creation, initializer, initializer.OpenBraceToken, initializer.CloseBraceToken),
            AnonymousFunctionExpressionSyntax { Block: { } block } function =>
                (function, block, block.OpenBraceToken, block.CloseBraceToken),
            _ => null
        };
    }

    private IEnumerable<(int FirstLine, int LastLine, int Delta)> GetBraceMemberAdjustments(
        SyntaxNode body,
        SourceText text,
        int braceLineNumber,
        int memberColumn,
        int continuationDelta
    ) {
        foreach (var member in body.ChildNodes()) {
            if (member.Span.IsEmpty) {
                continue;
            }

            var firstLine = text.Lines.GetLineFromPosition(member.SpanStart);
            if (
                this.TryGetBraceLineDelta(
                    text,
                    firstLine,
                    member.SpanStart,
                    braceLineNumber,
                    memberColumn,
                    continuationDelta,
                    out int delta
            )
            ) {
                int lastLine = text.Lines.GetLineFromPosition(member.Span.End - 1).LineNumber;
                yield return (firstLine.LineNumber, lastLine, delta);
            }
        }
    }

    private bool TryGetBraceLineDelta(
        SourceText text,
        TextLine line,
        int position,
        int braceLineNumber,
        int targetColumn,
        int continuationDelta,
        out int delta
    ) {
        delta = 0;
        if (line.LineNumber <= braceLineNumber || position != ParenthesizedList.FindIndentEnd(text, line)) {
            return false;
        }

        delta = targetColumn - this.GetColumn(text, line);
        return delta != continuationDelta;
    }

    private static ExpressionSyntax? GetItemExpression(SyntaxNode item) => item switch {
        ArgumentSyntax argument => argument.Expression,
        ParameterSyntax parameter => parameter.Default?.Value,
        _ => null
    };

    internal int GetColumn(SourceText text, TextLine line) {
        int end = ParenthesizedList.FindIndentEnd(text, line);
        int column = 0;
        for (int position = line.Start; position < end; position++) {
            column += text[position] == '\t' ? this._tabWidth - column % this._tabWidth : 1;
        }

        return column;
    }

    internal string CreateIndent(int column) => this._useTabs
        ? new string('\t', column / this._tabWidth) + new string(' ', column % this._tabWidth)
        : new string(' ', column);

    private static int ReadSize(AnalyzerConfigOptions options, string key, int fallback) =>
        options.TryGetValue(key, out var value) &&
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int size) &&
        size is > 0 and <= 256 ? size : fallback;
}
