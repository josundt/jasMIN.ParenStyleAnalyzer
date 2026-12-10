using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace jasMIN.ParenStyleAnalyzer;

internal static class ParenthesizedList {
    internal static bool IsInvocation(ArgumentListSyntax list) =>
        list.Parent is InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax
            or ConstructorInitializerSyntax or PrimaryConstructorBaseTypeSyntax;

    internal static bool IsDeclaration(ParameterListSyntax list) =>
        list.Parent is BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax
            or DelegateDeclarationSyntax or TypeDeclarationSyntax;

    internal static int FindIndentEnd(SourceText text, TextLine line) {
        int position = line.Start;
        while (position < line.End && text[position] is ' ' or '\t') {
            position++;
        }

        return position;
    }
}
