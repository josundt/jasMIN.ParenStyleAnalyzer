# jasMIN.ParenStyleAnalyzer

jasMIN.ParenStyleAnalyzer is a Roslyn analyzer and code fix for placing the closing parenthesis in wrapped C# calls and declarations. It reports diagnostic `PAREN001`.

## Configure

Add these settings to your repository's `.editorconfig`.

```ini
[*.cs]
paren_layout_wrap_before_invocation_rpar = true
paren_layout_wrap_before_declaration_rpar = true
dotnet_diagnostic.PAREN001.severity = warning
```

With `true`, the closing parenthesis gets its own line. With `false`, it goes on the last item's line. Omitting a setting leaves that category alone. The rule preserves single-line lists, existing opening-parenthesis placement, and breaks between items. It skips empty lists and whitespace gaps containing comments or directives.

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

The invocation setting covers method and constructor calls. The declaration setting covers methods, constructors, local functions, delegates, operators, and primary constructors. The rule applies to nonempty lists with explicit parentheses.

## Build from source

Run `pwsh -File ./Build-Packages.ps1` from this directory. It restores Roslyn packages from your configured NuGet sources and writes `jasMIN.ParenStyleAnalyzer.vsix` and `jasMIN.ParenStyleAnalyzer.1.0.0.nupkg` to `artifacts/`. The VSIX targets x64 Visual Studio 2022 17.8 or later and Visual Studio 2026.

## Use in Visual Studio

Install the VSIX for editor-wide availability or add the NuGet package to the projects you want checked. Use one installation path in Visual Studio to avoid duplicate analyzer registration. In the editor, put the caret on a diagnostic and use **Quick Actions** (**Ctrl+.**) to apply **Place closing parenthesis** or **Fix all**.

For projects with the NuGet package, configure a **Code Cleanup** profile that includes **Fix all warnings and errors set in EditorConfig**, and run that profile. You can configure Visual Studio to run the profile on save. The built-in **Format Document** command (**Ctrl+K, Ctrl+D**) runs the whitespace formatter and does not invoke this code fix.

## Use from the CLI

Add the NuGet package to each project that should enforce the rule. For a local feed, add the full path to the generated `artifacts` directory to your NuGet sources and run `dotnet add package jasMIN.ParenStyleAnalyzer --version 1.0.0` in the consumer project.

```powershell
dotnet format analyzers --diagnostics PAREN001
dotnet format analyzers --diagnostics PAREN001 --verify-no-changes
```

The first command applies the fix. The second exits nonzero when changes are needed, so it can run in CI. Run the commands from the consumer project or solution directory, or supply the path explicitly. Plain `dotnet format` includes the analyzer pass. The VSIX is an editor installation, while the project package supplies the analyzer to the CLI.

[Microsoft's dotnet format documentation](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-format)
