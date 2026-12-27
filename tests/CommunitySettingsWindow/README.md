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

The test-only `CommunitySettingsPerfProbe` is compiled into the temporary community application. The build script
temporarily injects timing scopes into the production `SettingsWindow.xaml.cs` and restores the exact original file
bytes in a `finally` block, including when a build or sample fails.

The benchmark records:

- `settingsWindowInitializeComponent` — only the production synchronous `InitializeComponent()` call. The resource dictionary/key/implicit-style inventory scans that run immediately before and after it are timed separately (`ResourceInventoryBeforeCaptureMs` / `ResourceInventoryAfterCaptureMs`) and are not charged to the XAML duration.
- `navigateToPage` — page cache lookup/instantiation, plugin-page setup, and the `Frame.Navigate` call.
- `onRootFrameNavigated` — the navigation callback, including NavigationView selection traversal, smooth-scrolling setup, and SettingsCard input-handler binding. The event detail records the `_isNavigating` flag so early-return callbacks are distinguishable from the full post-navigation path.
- `preloadAllPagesAsync` — end-to-end async duration, including its intentional initial one-second delay, page construction, and dispatcher yields.
- Preload Dispatcher contention — a 16ms `DispatcherPriority.Input` heartbeat runs during preloading. Average, P95, and maximum heartbeat lateness estimate how long UI-thread work delays input-priority dispatch. Probe events are buffered in memory and written by a ThreadPool worker only after window ContentRendered, the target page's second Rendering frame, and preload completion; the harness waits for `probeEventsFlushed`. No synchronous file append runs inside the Dispatcher heartbeat.
- `preloadInitialWait` — elapsed time from entering the preload method until the continuation after `Task.Delay(1000)` actually resumes. It includes unrelated `Loaded` callbacks and any Dispatcher queue delay before the continuation can run.
- Dispatcher operation attribution — `Dispatcher.Hooks` records operation posted, priority-changed, started, completed, and aborted timestamps. Active queue wait is measured only while an operation has an eligible priority; time held at `DispatcherPriority.Inactive` is reported separately as `InactiveDeferredMs`. Execution is measured from operation start to completion only when the matching `OperationStarted` hook was observed; completed operations without that hook are counted separately and their execution time is excluded. Posted and started phases and a per-operation identity are retained so callbacks queued in one phase but resumed in another can be distinguished. For a bounded number of `Send`, `Normal`, `Input`, `Loaded`, and `DataBind` operations, the probe captures a posting stack as a caller-side clue. The sampling quota is scoped independently to each posted phase and Dispatcher priority, so startup callbacks cannot consume the entire stack budget before later page constructors run. During the initial delay, explicit startup scopes (`startupNavigateHomePage`, plugin-page loading, badge updates, localization, and window placement) become sticky posted-phase labels until the next startup scope or the delay continuation. This also catches WPF Frame / Binding / rendering operations posted asynchronously just after the synchronous startup callback has returned. WPF's public hook event does not expose the operation delegate's method name, so a posting stack is not a direct delegate identity; known startup callbacks keep their explicit timing scopes.
- Existing window/page milestones: `settingsWindowLoaded`, `settingsWindowContentRendered`, `targetPageLoaded`, first `LayoutUpdated`, and first two `CompositionTarget.Rendering` callbacks.

The preload measurement is deliberately awaited before a sample is terminated. Its total duration must not be interpreted as continuous UI-thread blocking: the heartbeat lag metrics distinguish async wall time from dispatcher responsiveness. The heartbeat is a lightweight diagnostic sampler and adds a small, consistent amount of work to both variants.

Times are measured from probe module initialization inside the ICC process. Every measured sample uses a fresh process. The run order alternates between official NuGet and repository source to reduce file-cache and execution-order bias. The report includes median, mean, minimum, maximum, raw samples, and source-minus-official deltas. A negative delta means the repository source completed that metric sooner.

The script resolves the latest **stable** `iNKORE.UI.WPF.Modern` version from NuGet.org at run time and records the exact
version in the report. To pin a comparison, pass `-OfficialVersion 0.11.0` (or another exact version).

## Isolation

The production URI route is opt-in. Each benchmark process runs from a unique directory under
`%TEMP%\UI.WPF.Modern\CommunitySettingsWindowBenchmark\`. The script enables URI navigation and marks the first-run OOBE as already completed only in that disposable
copy's `Settings.json`; this prevents a modal `OobeWindow.ShowDialog()` from contaminating Dispatcher measurements. It does not change installed ICC settings or tracked files in the community checkout.
The benchmark waits for the target page's second rendering callback and for `PreloadAllPagesAsync` to complete, then stops the test process. The temporary source instrumentation is restored byte-for-byte.

Results are written under the UI.WPF.Modern repository's `artifacts/` folder:

- `community-settings-window-performance.json` — complete machine-readable report.
- `community-settings-window-performance.md` — comparison summary.
- `official-*-events.jsonl` and `source-*-events.jsonl` — per-run lifecycle samples.

The Windows Actions workflow runs the same comparison with three samples per variant and uploads the reports as an artifact.


## Observed Dispatcher long-tail sources (Windows CI sample)

The OOBE-suppressed seven-sample run against the merged `community/net6` candidate observed a source median preload-wait of about 1004 ms (the intentional one-second delay plus Dispatcher resume). Source heartbeat P95 median was about 38 ms and maximum-lag median about 145 ms.

In the same run, the per-sample `Input` operation queue-wait P95 median was about 3 ms, although one sample contained an isolated queue-wait maximum of about 440 ms. Caller-side stacks associated those Input operations mainly with WPF `Frame.PostContentRendered` and `MediaContext.ScheduleNextRenderOp`. This points to initial Frame content-render completion and WPF media/render scheduling as intermittent contributors; it is not evidence that the one-second timer itself blocked the Dispatcher.

A separate `Loaded` queue outlier was associated with ICC `AutoFontSizeHelper.OnIsEnabledChanged` and `ToolbarRegistry.ApplyComponentSettings`. `Normal` queue samples included `PPTTimeCapsule.CountdownUpdateTimer_Elapsed` and startup unread-notification dispatch. XAML/DataBind stacks included WPF `BindingExpression.AttachOverride` / `DataBindEngine.RequestRun`, including template work from pages being preloaded.

`ContextIdle` / `ApplicationIdle` queue waits occasionally reached several hundred milliseconds, but their measured execution durations were generally sub-millisecond (apart from the small scheduled continuation). These are low-priority scheduling delays and should not be treated as equivalent to Input-priority blocking. The largest explicit synchronous startup scope in this sample was `startupSetMaxSizeAndCenter` (median about 32 ms); other measured startup callbacks were around 1 ms or less.

These values are a diagnostic snapshot, not a controlled before/after claim. CI runner load varied between runs, and posting stacks are caller-side clues rather than direct delegate identity.

## InitializeComponent measurement interpretation

The production `InitializeComponent()` timer now stops immediately when the XAML method returns. Resource inventory is scanned outside that interval and reported separately, so key enumeration is not charged to XAML construction.

In the latest seven-sample run against `community/net6` (run #52035103222), the median pure `InitializeComponent` time was approximately 343 ms with the official 0.11.0 package and 446 ms with repository source. The resource inventory scans themselves were small: approximately 0.87 / 0.30 ms (before / after) for the official package and 0.89 / 0.32 ms for source. The inventory changed from 92 to 93 dictionaries and 3269 to 3273 keys; implicit-style count remained 62.

The SettingsWindow XAML is a roughly 34 KB object tree containing about 190 markup elements, including 45 `NavigationViewItem` nodes and 45 `FontIcon` nodes, a `NavigationView`, `AutoSuggestBox`, content `Frame`, and `InfoBar`. This makes control-tree construction a more plausible optimization target than resource dictionary enumeration. These counts do not isolate which individual control accounts for the measured duration, and the official NuGet 0.11.0 / repository-source comparison also spans different library revisions.

## Per-page preload attribution

Each synchronous page construction inside `PreloadAllPagesAsync` is recorded as
`preloadPageCreateCompleted`, keyed by navigation tag and CLR type. The JSON report includes
`PreloadPageSummary` (median/mean/max across runs) and per-sample values. Dispatcher heartbeat
delays of at least 24ms are emitted as `preloadDispatcherLag` events and attributed to the most
recently constructed page. This is a correlation signal: constructor duration is exact synchronous
wall time; heartbeat delay is observed on the next dispatcher tick and may include scheduling noise.

Navigation is split into cache-miss page construction (`navigatePageCreate`) and
`Frame.Navigate` (`navigateFrame`) scopes. `InitializeComponent` also records resource
dictionary/key/implicit-style counts before and after SettingsWindow XAML loading. These counts
are an inventory of the resulting resource graph, not per-resource timing.


The community preload policy is tiered by expected usage frequency. `HotkeyPage`, `ToolbarPage`,
`AppearancePage`, `CanvasPage`, `StartupPage`, and `WindowPage` are warmed first. Common
feature pages are warmed in the second tier, then lower-frequency and heavier pages (including
plugin marketplace, notification, and about pages) are warmed at a lower cadence. Each page still
yields to `ApplicationIdle`; lower tiers add longer gaps between batches. `UpdatePage` and
`AutomationWorkflowPage` remain lazy because their measured constructors were the most expensive;
first navigation still creates and caches them.

The `preload-after:<page>` label associates the next Dispatcher heartbeat with the constructor
that just completed; it is a correlation signal rather than proof that the constructor alone
caused the delay. Dispatcher operation events add priority-based queue/execution measurements
without claiming to identify the delegate behind each WPF operation.


Dispatcher operation summaries accumulate only eligible-priority queue wait. `OperationPriorityChanged` splits active queue intervals from time held at `DispatcherPriority.Inactive` (`InactiveDeferredMs`). Execution is `OperationStarted` to `OperationCompleted` only for matched start/completion pairs. Operations that complete without a matched `OperationStarted` hook are recorded with their operation ID and posting stack, but excluded from execution-time percentiles. The report also includes per-sample posted/started/completed/unmatched/aborted/pending counters so hook-pairing gaps are visible. Operations completed without an observed `OperationStarted` hook are counted separately and excluded from execution-time calculations, preventing a missing start event from being interpreted as a long-running callback.
