# ListView performance harness

A manual Windows WPF benchmark application comparing the platform ListView baseline with the implicit ListView style supplied by iNKORE.UI.WPF.Modern.

## Run

On Windows with the .NET 6 SDK and Windows Desktop targeting pack:

```powershell
dotnet run --project tests/Performance/ListViewPerformance.csproj -c Release
```

Choose an item count (1k, 5k, 10k, or 50k) and a repeat count (3, 5, or 10), then run the comparison. Each style is measured independently: its previous item source is cleared, the UI is allowed to release realized containers, and a full GC is performed before collecting the next sample. The measurement order alternates on each round to reduce first/second-run bias. One unreported warm-up pass is performed for each style.

## Measurements

For both the WPF baseline and the Modern implicit style, the harness reports:

- **Population + first layout time:** time from assigning the data source until the loaded and application-idle layout passes have completed.
- **UI-thread allocations:** `GC.GetAllocatedBytesForCurrentThread()` over the population/layout interval.
- **Retained managed heap delta:** managed heap size before and after loading, with a full collection before the post-load snapshot.
- **Process working-set delta:** process working set before and after loading. This is process-wide and should be treated as a noisy diagnostic, not an exact per-control allocation count.
- **GC collections:** Gen 0/1/2 collection counts during the measured population/layout interval.
- **Realized containers:** counts only the `ListViewItem` elements in the realized visual tree. It does not walk all 50,000 item indices.
- **Wheel response:** time from a wheel input to the first non-zero `ScrollChanged` event, plus total time until scrolling/animation settles.

The report shows P50 and P95 across measured rounds. Raw samples are also written as a CSV file under `Documents\UI.WPF.Modern.Performance`. Data-object creation time and its UI-thread allocation count are reported separately from list population/layout.

The `Append 1,000` button additionally measures the cost of incremental `ObservableCollection` additions across both panes, including layout and UI-thread allocations. This is intentionally a different workload from initial population.

## Independent window, theme, and page-navigation benchmarks

The top toolbar has three independent benchmark buttons. Run each suite separately so unrelated window creation, resource invalidation, or navigation work does not contaminate the other measurements.

### Window startup / backdrop

Use **Window startup / backdrop**.

- **WPF baseline:** default WPF window style, no Modern window chrome, with the same 500-row ListBox content.
- **Modern startup:** construction and backdrop/style configuration, `Show`, `Loaded`, and the first WPF layout through `ApplicationIdle`. It includes Modern / None plus each distinct effective backdrop supported by the current OS.
- **Backdrop switching:** five transitions per target material. The harness establishes a different source material outside the timed interval before timing the target change. This avoids measuring P14's fast no-op path when the same effective material is requested repeatedly.
- Unsupported materials are reported and skipped. Alias values that resolve to the same native material are de-duplicated for this test.

### Theme switching

Use **Theme switching**. The harness keeps one Modern-free WPF window loaded with 48 rows of Buttons, TextBlocks, TextBoxes, and ComboBoxes. It warms up both Light -> Dark and Dark -> Light, then records five samples for each direction. Each sample includes the `RequestedTheme` update and the following WPF layout/`ApplicationIdle` pass.

### Page navigation

Use **Page navigation**. The harness hosts the library's Modern `Frame` in a loaded window, warms up the Frame and three page shapes, then records five navigation samples per page shape. Each sample includes page construction, `Frame.Navigate`, the destination page's `Loaded` event, and the first WPF layout/`ApplicationIdle` pass. The page shapes contain 24, 36, or 48 representative rows made from mixed WPF controls.

### Reports and interpretation

Each suite writes its own raw CSV under `Documents\\UI.WPF.Modern.Performance`: `WindowStartupBackdrop_*.csv`, `ThemeSwitch_*.csv`, or `PageNavigation_*.csv`. The on-screen report includes P50 and nearest-rank P95, OS version, .NET runtime, and logical processor count. The 5-sample P95 is effectively the maximum of five values; use more rounds when collecting release evidence.

These are **WPF dispatcher/layout baselines**, not true process-cold-start or compositor-presentation timings. Window startup does not include launching the Gallery process or its asynchronous data-source initialization. Theme and page-navigation samples do not wait for DWM presentation or the full completion of visual transition animations. For Acrylic10, run on a representative Windows 10 machine; for Mica, Acrylic11, and Tabbed, run on a representative Windows 11 desktop. Keep build configuration, display scale/DPI, window dimensions, power mode, and machine constant when comparing revisions. Never compare timings across different machines or claim numeric wins from CI build time.

## Interpretation and limitations

- Use Release builds, the same machine/window size/DPI, and close unrelated heavy applications before comparing revisions.
- Run more than one item count. A virtualized list should realize a small number of containers relative to the total item count.
- The two panes use the same item template and the same already-created data objects. Each style is loaded alone during the measurement; both panes are repopulated only after all isolated measurements finish.
- Wheel response includes the actual style's scroll viewer behavior. A smooth-scroll animation can have a noticeably later settled time than its first visible response; these are reported separately.
- Managed heap delta and process working-set delta answer different questions. Working-set results can be affected by WPF, the CLR, native allocations, and OS memory policy.
- This is a manual diagnostic harness, not a flaky CI pass/fail threshold. CI builds the harness and runs the control regression tests; performance values should be captured on a representative Windows machine and compared using repeated medians/P95s.
