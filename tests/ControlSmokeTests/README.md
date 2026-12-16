# Control smoke tests

This is a real VSTest/xUnit project. It runs on Windows with an STA WPF dispatcher and is intended to catch regressions that a compile-only build cannot detect.

The test loads `XamlControlsResources`, exercises the built-in controls with styles in the library's theme dictionaries, discovers public parameterless `FrameworkElement` controls in both library assemblies, then constructs, applies templates to, measures, and arranges them.

Run locally:

```powershell
dotnet test tests/ControlSmokeTests/ControlSmokeTests.csproj -c Release
```

The inventory deliberately discovers controls from the assemblies instead of maintaining only a manually curated list. Controls that require constructor arguments are not covered by this smoke test and should receive dedicated scenario tests.

The ListView runtime diagnostic warms both styles, collects three measured samples in alternating order, and reports median elapsed time plus UI-thread allocations, retained managed heap delta, working-set delta, and realized containers. It uses a fixed 5,000-item data source and enforces a 64-container virtualization budget; timing and memory values are diagnostic, not machine-specific pass/fail thresholds.
