# jasMIN.ParenStyleAnalyzer

jasMIN.ParenStyleAnalyzer provides Roslyn analyzers and code fixes for closing parenthesis placement and line breaks between arguments and parameters in C#.

**Only already-wrapped argument and parameter lists are checked.** All three rules apply only when a call or declaration has a nonempty list with its opening `(` and closing `)` on different lines. A list with both parentheses on the same line stays as written, even if the declaration body or the rest of the statement spans multiple lines.

## Configure

Add these settings to your repository's `.editorconfig`.

```ini
[*.cs]
paren_style_wrap_before_invocation_endpar = true
paren_style_wrap_before_declaration_endpar = true
paren_style_one_argument_per_line = true
paren_style_one_parameter_per_line = true
dotnet_diagnostic.PAREN001.severity = warning
dotnet_diagnostic.PAREN002.severity = warning
dotnet_diagnostic.PAREN003.severity = warning
```

- **PAREN001** controls closing parenthesis placement in wrapped lists. With `true`, the closing parenthesis gets its own line. With `false`, it goes on the last item's line. Omitting the corresponding setting leaves that category alone. This rule preserves single-line lists and skips whitespace gaps containing comments or directives.
- **PAREN002** starts each argument on a new line when `paren_style_one_argument_per_line` is `true`.
- **PAREN003** starts each parameter on a new line when `paren_style_one_parameter_per_line` is `true`.

The last two settings are independent. Set either to `false` or omit it to disable that rule. They apply to nonempty lists when `(` and `)` are on different lines. This includes a line break before the first argument or parameter, even in a list with only one item. Existing line breaks and comments are preserved. Each item starts one indentation level deeper than the line containing `(`, using the configured `indent_style`, `indent_size`, and `tab_width`. When a multiline item moves, its continuation lines shift together. A method chain with leading dots gets at least one continuation indent beyond the item. Object initializer members and statements in lambda or anonymous method bodies start one level deeper than the expression that owns the braces. A closing brace on its own line aligns with that expression. Whitespace inside multiline strings and comments is preserved.

```csharp
void Write(
    string message,
    int count
) {
    Log(
        message,
        count
    );
}
```

The invocation settings cover method and constructor calls. The declaration settings cover methods, constructors, local functions, delegates, operators, and primary constructors. All three rules apply to nonempty lists with explicit parentheses.

With the one-argument-per-line setting enabled, `Log(message, count)` stays on one line. An already-wrapped call like this:

```csharp
Log(message,
    count);
```

becomes:

```csharp
Log(
    message,
    count);
```

With `paren_style_wrap_before_invocation_endpar = true` also enabled, the closing parenthesis moves to its own line:

```csharp
Log(
    message,
    count
);
```

Set `paren_style_wrap_before_declaration_endpar = true` to apply the same closing-parenthesis style to wrapped parameter lists in declarations.

## Build from source

Run `pwsh -File ./src/jasMIN.ParenStyleAnalyzer/Build-Packages.ps1` from the repository root. It restores Roslyn packages from your configured NuGet sources and writes the VSIX and NuGet package to the analyzer project's `artifacts/` directory. The VSIX targets x64 Visual Studio 2022 17.8 or later and Visual Studio 2026.

## Use in Visual Studio

Install the VSIX for editor-wide availability or add the NuGet package to the projects you want checked. Use one installation path in Visual Studio to avoid duplicate analyzer registration. In the editor, put the caret on a diagnostic and use **Quick Actions** (**Ctrl+.**) to apply **Place closing parenthesis**, **Format the list item**, or **Fix all**.

For projects with the NuGet package, configure a **Code Cleanup** profile that includes **Fix all warnings and errors set in EditorConfig**, and run that profile. You can configure Visual Studio to run the profile on save. The built-in **Format Document** command (**Ctrl+K, Ctrl+D**) runs the whitespace formatter and does not invoke this code fix.

## Use from the CLI

Add the NuGet package to each project that should enforce the rules. For a local feed, add the full path to the generated `artifacts` directory to your NuGet sources and run `dotnet add package jasMIN.ParenStyleAnalyzer --version 1.0.0` in the consumer project.

```powershell
dotnet format analyzers --diagnostics PAREN002 PAREN003
dotnet format analyzers --diagnostics PAREN001
dotnet format analyzers --diagnostics PAREN001 PAREN002 PAREN003 --verify-no-changes
```

The first command formats items in already-wrapped lists, and the second applies the closing-parenthesis preference. The last command exits nonzero when changes are needed, so it can run in CI. Run the commands from the consumer project or solution directory, or supply the path explicitly. Plain `dotnet format` includes the analyzer pass. The VSIX is an editor installation, while the project package supplies the analyzer to the CLI.

[Microsoft's dotnet format documentation](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-format)
