# jasMIN.ParenStyleAnalyzer

jasMIN.ParenStyleAnalyzer provides Roslyn analyzers and code fixes for line breaks inside parentheses in C# calls, declarations, and statement headers.

**Only already-wrapped parentheses are checked.** The applicable opening `(` and closing `)` must be on different lines. A call, declaration, or statement header with both parentheses on the same line stays as written, even when its body spans multiple lines.

## Configure

Add these settings to your repository's `.editorconfig`.

```ini
[*.cs]
#########################################################
#      jasMIN.ParenStyleAnalyzer configuration
#  The commented out lines below contain default values
#  Uncomment and edit a line to override its default
#########################################################
# paren_style_wrap_inside_invocation = true
# paren_style_wrap_inside_declaration = true
# paren_style_wrap_inside_statement = true
# paren_style_one_argument_per_line = true
# paren_style_one_parameter_per_line = true
# dotnet_diagnostic.PAREN001.severity = suggestion
# dotnet_diagnostic.PAREN002.severity = suggestion
# dotnet_diagnostic.PAREN003.severity = suggestion
# dotnet_diagnostic.PAREN004.severity = suggestion
```

- **PAREN001** controls breaks at the parentheses. Set `paren_style_wrap_inside_invocation` for calls or `paren_style_wrap_inside_declaration` for declarations. With `true`, the first item starts on a new line after `(` and the closing `)` gets its own line. With `false`, the closing `)` moves to the last item's line and any existing opening break is preserved. Set `dotnet_diagnostic.PAREN001.severity = none` to disable this diagnostic for both calls and declarations.
- **PAREN002** separates arguments onto their own lines when `paren_style_one_argument_per_line` is `true`.
- **PAREN003** separates parameters onto their own lines when `paren_style_one_parameter_per_line` is `true`.
- **PAREN004** wraps inside statement header parentheses when `paren_style_wrap_inside_statement` is `true`.

The one-item-per-line settings are independent. Set either to `false` to disable that rule. They apply to nonempty lists when `(` and `)` are on different lines. A first item on the opening line stays there with these rules alone. Items on separate lines start one indentation level deeper than the line containing `(`, using the configured `indent_style`, `indent_size`, and `tab_width`. When a multiline item moves, its continuation lines shift together. A method chain with leading dots gets at least one continuation indent beyond the item. Object initializer members and statements in lambda or anonymous method bodies start one level deeper than the expression that owns the braces. A closing brace on its own line aligns with that expression. Whitespace inside multiline strings and comments is preserved.

```csharp
void Write(
    string message,
    int count,
    string category
) {
    Record(
        message,
        count,
        category
    );
}
```

The invocation settings cover method and constructor calls. The declaration settings cover methods, constructors, local functions, delegates, operators, and primary constructors. The call and declaration rules apply to nonempty lists with explicit parentheses.

With `paren_style_wrap_inside_invocation = false`, `Record(message, count, category)` stays on one line. An already-wrapped call like this:

```csharp
Record(message, count,
    category);
```

becomes:

```csharp
Record(message,
    count,
    category);
```

With the default `paren_style_wrap_inside_invocation = true`, both the first argument and the closing parenthesis move to their own lines.

```csharp
Record(
    message,
    count,
    category
);
```

By default, wrapped declaration parameter lists use the same opening and closing breaks.

### Statement headers

`paren_style_wrap_inside_statement = true` puts the contents of a wrapped header on a new line after `(` and moves `)` to its own line. Set the option to `false` to disable the rule.

The rule covers `if` (including `else if`), `while`, `do ... while`, `for`, `foreach` (including deconstruction and `await foreach`), `switch` statements, `lock`, `using` and `await using` statements, `fixed`, and both the exception declaration and the `when` filter of a `catch` clause. Parenthesized expressions, casts, and patterns are outside the scope of this setting.

For example, these already-wrapped headers:

```csharp
while (hasWork &&
    canContinue) {
    Process();
}

if (hasWork &&
    canContinue) {
    Process();
}
```

become:

```csharp
while (
    hasWork &&
    canContinue
) {
    Process();
}

if (
    hasWork &&
    canContinue
) {
    Process();
}
```

## Build from source

Set build dependency versions in `src/Directory.Packages.props`.

Set the release version once in the `<Version>` property in `src/Directory.Build.props`. The build uses it for both the NuGet package and the VSIX.

Run `pwsh -File ./src/Build-Packages.ps1` from the repository root. It restores Roslyn packages from your configured NuGet sources and writes the VSIX and NuGet package to the analyzer project's `artifacts/` directory. The VSIX targets x64 Visual Studio 2022 17.8 or later and Visual Studio 2026.

## Use in Visual Studio

Install the VSIX for editor-wide availability or add the NuGet package to the projects you want checked. Use one installation path in Visual Studio to avoid duplicate analyzer registration. In the editor, put the caret on a diagnostic and use **Quick Actions** (**Ctrl+.**). The action describes the specific fix, such as **Add line breaks after '(' and before ')'**, **Move the argument to its own line and indent it**, or **Correct the parameter indentation**. Use **Fix all** to apply the rule across a file, project, or solution.

For projects with the NuGet package, set the PAREN diagnostics to `warning` or `error` to include them in a **Code Cleanup** profile with **Fix all warnings and errors set in EditorConfig** enabled. You can configure Visual Studio to run the profile on save. The built-in **Format Document** command (**Ctrl+K, Ctrl+D**) runs the whitespace formatter and does not invoke this code fix.

## Use from the CLI

Add the NuGet package to each project that should enforce the rules. For a local feed, add the full path to the generated `artifacts` directory to your NuGet sources and run `dotnet add package jasMIN.ParenStyleAnalyzer --version 1.0.0` in the consumer project.

```powershell
dotnet format analyzers --severity info --diagnostics PAREN002 PAREN003
dotnet format analyzers --severity info --diagnostics PAREN001 PAREN004
dotnet format analyzers --severity info --diagnostics PAREN001 PAREN002 PAREN003 PAREN004 --verify-no-changes
```

The first command formats items in already-wrapped lists, and the second applies the parenthesis line-break settings. The last command exits nonzero when changes are needed, so it can run in CI. Run the commands from the consumer project or solution directory, or supply the path explicitly. Use `--severity info` to include diagnostics configured as `suggestion`. To run the full formatter and include suggestions, use `dotnet format --severity info`. The VSIX is an editor installation, while the project package supplies the analyzer to the CLI.

[Microsoft's dotnet format documentation](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-format)
