# Community SettingsWindow integration and performance test

This project exercises the **production** `Ink_Canvas.Windows.SettingsViews.SettingsWindow` from
[`InkCanvasForClass/community`, branch `net6`](https://github.com/InkCanvasForClass/community/tree/net6).
It does not copy or recreate the settings XAML.

The benchmark builds the same community application twice:

1. **Official NuGet** — NuGet.org's latest stable `iNKORE.UI.WPF.Modern` package.
2. **Repository source** — the `iNKORE.UI.WPF.Modern.Controls` project from this checkout.

Both variants use the same `community/net6` source tree, Debug / AnyCPU configuration, target page, and startup URI.
The test-specific MSBuild targets replace only the community app's `InkCanvasForClass.UI.WPF.Modern` fork package reference
with either the official package or the source project. The community csproj and package lock files are not edited.

## Run it locally

1. Check out `InkCanvasForClass/community` on its `net6` branch, or choose its root folder in the launcher.
2. Open and run `tests/CommunitySettingsWindow/CommunitySettingsWindowTest.csproj`.
3. Choose a real settings page (for example, Appearance), set the number of measured runs, and click
   **Compare official NuGet vs repository source**.

The launcher can also be started with:

```powershell
dotnet run --project tests/CommunitySettingsWindow/CommunitySettingsWindowTest.csproj
```

The PowerShell script builds each variant and starts fresh copies of the resulting ICC application. It uses the existing
production `icc://settings/<PageTag>` navigation route, so the actual SettingsWindow, resource dictionaries, settings model,
and page XAML are exercised.

## Measurements

The test-only `CommunitySettingsPerfProbe` is compiled into the temporary community application. It observes the real WPF
window and page lifecycle and records:

- `settingsWindowLoaded`
- `settingsWindowContentRendered`
- `targetPageLoaded`
- `targetPageSettled` (after the target page reaches Dispatcher ApplicationIdle)

Times are measured from probe module initialization inside the ICC process. Every measured sample uses a fresh process.
The run order alternates between official NuGet and repository source to reduce file-cache and execution-order bias.
The report includes median, mean, minimum, maximum, raw samples, and source-minus-official deltas. A negative delta means
the repository source completed that metric sooner.

The script resolves the latest **stable** `iNKORE.UI.WPF.Modern` version from NuGet.org at run time and records the exact
version in the report. To pin a comparison, pass `-OfficialVersion 0.11.0` (or another exact version).

## Isolation

The production URI route is opt-in. Each benchmark process runs from a unique directory under
`%TEMP%\UI.WPF.Modern\CommunitySettingsWindowBenchmark\`. The script enables URI navigation only in that disposable
copy's `Settings.json`; it does not change installed ICC settings or tracked files in the community checkout.
The test process is stopped after the target settings page has settled.

Results are written under the UI.WPF.Modern repository's `artifacts/` folder:

- `community-settings-window-performance.json` — complete machine-readable report.
- `community-settings-window-performance.md` — comparison summary.
- `official-*-events.jsonl` and `source-*-events.jsonl` — per-run lifecycle samples.

The Windows Actions workflow runs the same comparison with three samples per variant and uploads the reports as an artifact.
