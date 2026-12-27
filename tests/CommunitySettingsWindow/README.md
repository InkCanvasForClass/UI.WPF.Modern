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
- Dispatcher operation attribution — `Dispatcher.Hooks` records operation posted, priority-changed, started, completed, and aborted timestamps. Active queue wait is measured only while an operation has an eligible priority; time held at `DispatcherPriority.Inactive` is reported separately as `InactiveDeferredMs`. Execution is measured from operation start to completion only when the matching `OperationStarted` hook was observed; completed operations without that hook are counted separately and their execution time is excluded. Posted and started phases and a per-operation identity are retained so callbacks queued in one phase but resumed in another can be distinguished. For a bounded number of `Send`, `Normal`, `Input`, `Loaded`, `DataBind`, and `Render` operations, the probe captures a posting stack as a caller-side clue; Render stacks are included specifically to distinguish Frame content-render scheduling from other media/layout work. The sampling quota is scoped independently to each posted phase and Dispatcher priority, so startup callbacks cannot consume the entire stack budget before later page constructors run. During the initial delay, explicit startup scopes (`startupNavigateHomePage`, plugin-page loading, badge updates, localization, and window placement) become sticky posted-phase labels until the next startup scope or the delay continuation. The harness also temporarily wraps `App.RunDeferredStartupTasksAsync` stages (IACore extraction, IPC helper startup, file association, IPC listener, upload helper, plugin service initialization/load, toolbar rebuild, telemetry) and startup-URI NavigationView group expansion/selection with `BeginScope` measurements. These scopes distinguish each synchronous/awaited startup stage from Dispatcher queue wait; App and URI-handler source files are restored byte-for-byte in `finally`. This also catches WPF Frame / Binding / rendering operations posted asynchronously just after the synchronous startup callback has returned. WPF's public hook event does not expose the operation delegate's method name, so a posting stack is not a direct delegate identity; known startup callbacks keep their explicit timing scopes.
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


## Buffered Dispatcher findings (Windows CI, seven samples per variant)

The first version of the probe synchronously appended every event from Dispatcher callbacks. That could perturb the queue being measured, so those earlier Dispatcher queue/execution numbers are superseded. The current probe buffers JSON lines in memory and flushes from a ThreadPool worker only after ContentRendered, the target page's second Rendering frame, and preload completion; the harness waits for `probeEventsFlushed`.

The buffered run (#52036856767, source revision `c75198274a82d1628a047744dccded088ed44519`) reports:

- Source Input-priority queue-wait P95 median across the seven samples: about 5.3 ms during `preload-wait`; maximum observed Input queue wait: about 92.5 ms. The corresponding Input operation execution was at most about 1.3 ms. Across all source phases, the median per-phase Input queue-wait P95 was about 0.8 ms.
- Source Dispatcher heartbeat P95 median: about 37.2 ms; maximum-lag median: about 103.9 ms. This is a responsiveness signal, not a direct measurement of one individual callback.
- During `preload-wait`, Render-priority operations had an execution maximum of about 57.2 ms; Render queue wait itself peaked around 45 ms. This is consistent with WPF rendering/layout work contributing to the heartbeat long tail, although the public hook does not identify the exact delegate.
- `ContextIdle` / `ApplicationIdle` work in `preload-wait` waited roughly 113–116 ms at the median per-phase P95 and up to about 152 ms, while its measured execution was generally sub-millisecond (ApplicationIdle's small continuation reached about 1.8 ms). These are low-priority backlog delays, not equivalent to input blocking.
- The strongest page-specific finding is `ToolbarPage`: its constructor median was about 28.4 ms (max 36.4 ms), and three of seven source samples recorded a DataBind operation taking about 47–51 ms. Posting stacks show `BindingExpression.AttachOverride`, `StyleHelper` invalidation and `ToolbarPage.InitializeComponent` / `PreloadAllPagesAsync`. Input and Loaded operations posted during that phase sometimes waited about 70–97 ms before starting, but their own execution was short. This correlation motivates moving ToolbarPage to a later preload tier; it does not prove that the page alone caused the full queue wait. A proposed follow-up tier adjustment was submitted as community PR #909, then closed without merge; it is not part of the current `net6` baseline, and its performance impact remains unverified.
- `CanvasPage` constructor median was about 24.9 ms. `HotkeyPage` was about 20.6 ms; it remains in the first tier because it is a frequent destination and no comparable high-priority DataBind execution outlier was attributed to it in this sample.

The initial `Task.Delay(1000)` continuation resumed at about 1008 ms median, close to its intended delay. The wait phase's long tails therefore come from work posted while the delay is pending (especially rendering and queued lower-priority operations), not from a timer that itself blocks the Dispatcher.

These are diagnostic observations from a Windows CI runner, not a controlled before/after claim. Queue wait, operation execution, and heartbeat lag are separate measures. Caller-side stacks are clues, not proof of delegate identity.

## Deferred startup and startup-URI attribution (run #52049810937)

The harness now wraps App deferred-startup stages and URI NavigationView selection/expansion in temporary `BeginScope` timers. On the repository-source variant (seven samples), the median stage durations were:

| Stage | Median |
|---|---:|
| `startupDeferredTelemetry` (launch stats, system version, device ID, usage/update metadata) | 126.6 ms |
| `startupDeferredToolbarRebuild` | 83.1 ms |
| `startupSetMaxSizeAndCenter` | 54.9 ms |
| `startupDeferredIACoreExtraction` | 51.2 ms |
| `startupUriSelectNavigationItem` | 27.4 ms |
| `startupDeferredPluginLoad` | 18.8 ms |
| `startupDeferredFileAssociation` | 18.7 ms |
| `startupDeferredPluginServiceInit` | 6.8 ms |
| `startupDeferredUploadHelper` | 3.4 ms |
| `startupUriExpandNavigationGroup` | 2.1 ms |

The most actionable render attribution is now reproducible: in six of seven source samples, a Render operation was posted during `startupUriExpandNavigationGroup`, then started during `startupUriSelectNavigationItem`, and executed for about 70.8–76.2 ms. Its posting stack starts at `MediaContext.PostRender` and `Visual.PropagateFlags` / `Visual.set_VisualOpacity`, originating from `NavigationViewItem.ShowHideChildren` as the URI handler expands the target navigation group. The synchronous `IsExpanded` setter itself is only about 2.1 ms median; the expensive work is the deferred visual propagation/render operation.

`startupUriSelectNavigationItem` itself costs about 27.4 ms median. `startupDeferredToolbarRebuild` costs about 83.1 ms and is posted at `DispatcherPriority.Loaded`; this is a separate UI-thread burst that can compete with initial settings navigation. `startupDeferredTelemetry` is about 126.6 ms median and consists of launch-stat recording plus system/device/usage/update metadata reads and logging. IACore extraction is about 51.2 ms median on source, though it varies significantly by runtime/package variant.

The overall one-second preload wait remains about 1007.6 ms median, so the timer is not the bottleneck. These explicit scopes now distinguish synchronous/awaited method durations from queue wait and from the follow-up Render operation. They do not yet prove which nested WPF visual delegate consumes every millisecond.

## Four-tier preload candidate benchmark (community PR #911)

UI.WPF.Modern run #52047044334 passed the build, package-consumer tests, and seven fresh-process SettingsWindow samples per variant against community candidate revision `e3f04f144f8433662e8cf3e52d258437ad6b7e34`.

Source-variant medians:
- `PreloadAllPagesAsyncMs`: 5125.9 ms; `PreloadInitialWaitMs`: 1011.1 ms.
- Dispatcher heartbeat average / P95 / max: 14.94 / 36.94 / 106.44 ms.
- `InitializeComponentMs`: 253.6 ms; resource inventory scans before / after: 0.73 / 0.23 ms.
- `NavigateToPageMs`: 16.32 ms; page construction 15.63 ms; `Frame.Navigate` 0.60 ms; navigation callback 1.49 ms.

Compared with the previous seven-sample net6 baseline run #52045506710 (source medians: total preload 4529.3 ms; heartbeat average / P95 / max 18.16 / 47.49 / 159.98 ms), this separate run shows lower heartbeat P95 and maximum but adds about 597 ms to total preload. These are separate CI runs, not a controlled paired before/after experiment; runner load differs. The extra tier gaps are an intentional responsiveness-vs-preload-completion trade-off, not free optimization.

The `preload-wait` phase remains largely independent of page preloading: its one-second timer resumes at about 1011 ms. The new candidate's source samples show Render execution maximum median about 52.1 ms, `Loaded` work posted by `App.RunDeferredStartupTasksAsync` reaching about 60 ms, and `Normal` work from `MainWindow.ViewboxFloatingBarMarginAnimationAsync` reaching about 36.6 ms. A few `Send` operations around 157.9 ms include generic Dispatcher task-continuation completion stacks (`DispatcherOperationTaskSource.SetResult` / `Task.RunContinuations`); the public hook cannot identify the continuation delegate, so do not attribute that duration to a specific page or method.

The slowest constructors in this candidate source run were HotkeyPage (31.7 ms), ToolbarPage (29.3 ms), CanvasPage (25.3 ms), StartupPage (24.2 ms), and ToolbarAppearancePage (21.4 ms). The four-tier policy delays CanvasPage until tier 1 and serializes ToolbarPage / PowerPointPage / InkRecognitionPage / PPTPageFlipPreviewPage in the final tier. The benchmark validates the code path but does not prove a controlled performance win.

## Follow-up Render-priority stack trace (separate community PR #910 sample)

A second seven-sample run (#52043422831) against community PR #910 head `b38ed5e67b2691592686d6209fad844fdb723425` added bounded Render-priority posting stacks. This is a separate candidate revision and must not be numerically merged with the `net6` baseline above. It identifies concrete work behind the `preload-wait` tail:

- In three of seven source samples, a Render-priority operation executed for about 83–88 ms. Its posting stack is `MediaContext.PostRender` → `Visual.PropagateFlags` / `Visual.set_VisualOpacity` → `UIElement.Visibility` → `NavigationViewItem.ShowHideChildren` → `NavigationView.ShowHideChildrenItemsRepeater` → `NavigationViewItem.IsExpanded` → `MainWindow.HandleUriSettingsNavigation`. The initial `icc://settings/AppearancePage` route expands the Settings NavigationView group; this visibility/opacity propagation is a concrete source of render work during the initial delay.
- Four Input-priority operations in the same phase executed for about 93–97 ms with the same NavigationView visibility/opacity stack. Separately, an Input operation posted by `Frame.PostContentRendered` waited as long as about 535 ms but executed in only about 0.06 ms. The latter is queue starvation/backlog, not a 535 ms callback.
- Another Input operation posted by `MediaContext.PostRender` / `ContextLayoutManager.NeedsRecalc` while `MainWindow.RebuildToolbar` ran; its queue wait reached about 382 ms, while the operation itself executed in about 1.2 ms.
- A `Loaded` operation from `App.RunDeferredStartupTasksAsync` executed for about 77.5 ms. This confirms that deferred startup work also overlaps the initial preload delay.
- `ToolbarPage` still schedules one expensive DataBind operation per source sample (about 62–69 ms in the latest run), through `BindingExpression.AttachOverride` / `StyleHelper` work. This is a remaining page-specific target even after moving ToolbarPage into tier 1.

The one-second delay continuation still resumed at about 1011 ms median in this candidate run. The long tail is therefore not a slow timer: it is a mixture of initial NavigationView group expansion, deferred toolbar/startup work, and XAML binding/template work queued while the timer is pending. The next production optimization should target the NavigationView expansion/visibility propagation and startup callback overlap, while keeping the user-visible selected/expanded navigation state correct.

## Confirmed on the merged net6 baseline (run #52045506710)

After community PR #910 was merged, a fresh seven-sample run against `community/net6` revision `820aea6ebf7a9d3fb7f9524936064843cfe926de` confirmed and refined the attribution:

- `PreloadInitialWaitMs` median remained about 1008 ms, so the one-second delay itself is not the long tail.
- In source samples, a Render operation in `preload-wait` executed for up to about 89.5 ms. Its stack is `ViewportManagerDownLevel.OnCacheBuildActionCompleted` → `UIElement.InvalidateMeasure` → `ContextLayoutManager.NeedsRecalc` → `MediaContext.PostRender`. This is NavigationView / ItemsRepeater viewport-cache completion causing layout invalidation and render work.
- Input-priority execution reached about 87.7 ms in the same phase. The stack identifies `MainWindow.HandleUriSettingsNavigation` setting `NavigationViewItem.IsExpanded`, followed by `NavigationViewItem.ShowHideChildren` and visibility/opacity propagation. The earlier PR #910 candidate run showed the same path at up to about 97 ms.
- A Normal-priority operation in `preload-wait` executed for about 71.6 ms through `MainWindow.RebuildToolbar` → `ApplyCompactFloatingBarMode` → `ApplyRawFloatingBarScale` → `ShowFloatingBar` → `ViewboxFloatingBarMarginAnimationAsync`. This is deferred startup toolbar placement/animation overlapping the preload delay.
- ToolbarPage remains a distinct later source: DataBind operations reached about 72.7 ms, with stacks through `BindingExpression.AttachOverride`, `StyleHelper` invalidation and `ToolbarPage.InitializeComponent`.
- Input queue wait reached about 543 ms, but some of the largest waits were for `Frame.PostContentRendered` operations whose own execution was below 0.1 ms. These are operations waiting behind other Dispatcher work, not 543 ms callbacks.
- `ContextIdle` / `ApplicationIdle` waits reached about 665 / 872 ms, while their execution was usually short. This is lower-priority backlog and should not be conflated with input-priority execution.

This separates the preload-wait tail into three concrete startup sources: NavigationView group expansion, NavigationView viewport-cache/layout completion, and deferred toolbar rebuild/placement animation. ToolbarPage's binding work is a separate page-preload source. The next production optimization should preserve selected/expanded navigation state while avoiding synchronous expansion/layout work during the initial navigation burst, and move toolbar rebuild/placement work out of the same Dispatcher window where safe.

## InitializeComponent measurement interpretation

The production `InitializeComponent()` timer stops immediately when the XAML method returns. Resource inventory is scanned outside that interval and reported separately.

In buffered run #52036856767, pure `InitializeComponent` medians were about 202.4 ms with the official `iNKORE.UI.WPF.Modern 0.11.0` package and 231.6 ms with repository source. Resource inventory scans were about 0.78 / 0.27 ms (before / after) for official and 0.72 / 0.27 ms for source. Inventory changed from 92 to 93 dictionaries and 3269 to 3273 keys; implicit-style count remained 62. Resource enumeration is therefore not the material part of the measured XAML cost.

The SettingsWindow XAML is roughly 34 KB and contains about 190 markup elements, including 45 `NavigationViewItem` nodes and 45 `FontIcon` nodes, a `NavigationView`, `AutoSuggestBox`, content `Frame`, and `InfoBar`. This identifies the control tree as the next XAML investigation target, but does not isolate a single expensive control. The official NuGet / repository-source comparison also spans different library revisions.

## LabeledSettingsCard binding reduction experiment

Community PR #910 removes three per-instance `RelativeSource` bindings from `LabeledSettingsCard` and synchronizes Header / Description / IsOn through dependency-property callbacks, while retaining the public `IsOn` binding semantics and `ToggleSwitchControl` API.

A seven-sample UI benchmark against PR #910 head (`b38ed5e`, run #52043422831) recorded 18 DataBind-priority Dispatcher operations per source sample, compared with 26 in the earlier buffered net6 baseline (run #52036856767), a reduction of 8 operations per sample (about 31%). The `WhiteboardTipsPage` DataBind phase observed in every baseline sample no longer appeared in the candidate samples.

This does not establish a global Dispatcher responsiveness improvement: `ToolbarPage` still had one DataBind operation per sample with about 62–69 ms execution in the candidate run, and the source heartbeat P95 varied from about 37 ms in baseline to about 47 ms in the separate candidate run. The comparison spans separate CI runs, so it should be treated as directional evidence. The benchmark workflow has since been restored to checkout the merged `community/net6` branch rather than an unmerged PR head.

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


The merged `community/net6` preload policy is tiered by usage frequency:
- Tier 0: `HotkeyPage`, `AppearancePage`, `CanvasPage`, `StartupPage`, and `WindowPage`.
- Tier 1: `ToolbarPage` plus common feature pages. ToolbarPage was moved out of tier 0 because its XAML/DataBind work is heavier, but it remains in background preload.
- Tier 2: lower-frequency or heavier pages, including `InkRecognitionPage`, `PowerPointPage`, `WhiteboardTipsPage`, plugin marketplace, notification, and about pages.
Each page yields to `ApplicationIdle`; lower tiers add longer gaps between batches. `UpdatePage` and `AutomationWorkflowPage` remain lazy because their measured constructors were the most expensive; first navigation still creates and caches them.

The ToolbarPage tier adjustment was merged in community PR #908; the additional final-tier classification for InkRecognition / PowerPoint / WhiteboardTips was merged in PR #906.

The `preload-after:<page>` label associates the next Dispatcher heartbeat with the constructor
that just completed; it is a correlation signal rather than proof that the constructor alone
caused the delay. Dispatcher operation events add priority-based queue/execution measurements
without claiming to identify the delegate behind each WPF operation.


Dispatcher operation summaries accumulate only eligible-priority queue wait. `OperationPriorityChanged` splits active queue intervals from time held at `DispatcherPriority.Inactive` (`InactiveDeferredMs`). Execution is `OperationStarted` to `OperationCompleted` only for matched start/completion pairs. Operations that complete without a matched `OperationStarted` hook are recorded with their operation ID and posting stack, but excluded from execution-time percentiles. The report also includes per-sample posted/started/completed/unmatched/aborted/pending counters so hook-pairing gaps are visible. Operations completed without an observed `OperationStarted` hook are counted separately and excluded from execution-time calculations, preventing a missing start event from being interpreted as a long-running callback.
