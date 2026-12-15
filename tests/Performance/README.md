# ListView performance harness

A manual Windows WPF benchmark application comparing the platform ListView baseline with the implicit ListView style supplied by iNKORE.UI.WPF.Modern.

## Run

On Windows with the .NET 6 SDK and Windows Desktop targeting pack:

\`\`\`powershell
dotnet run --project tests/Performance/ListViewPerformance.csproj -c Release
\`\`\`

Choose an item count (1k, 5k, 10k, or 50k) and a repeat count (3, 5, or 10), then run the comparison. Each style is measured independently: its previous item source is cleared, the UI is allowed to release realized containers, and a full GC is performed before collecting the next sample. The measurement order alternates on each round to reduce first/second-run bias. One unreported warm-up pass is performed for each style.

## Measurements

For both the WPF baseline and the Modern implicit style, the harness reports:

- **Population + first layout time:** time from assigning the data source until the loaded and application-idle layout passes have completed.
- **UI-thread allocations:** \`GC.GetAllocatedBytesForCurrentThread()\` over the population/layout interval.
- **Retained managed heap delta:** managed heap size before and after loading, with a full collection before the post-load snapshot.
- **Process working-set delta:** process working set before and after loading. This is process-wide and should be treated as a noisy diagnostic, not an exact per-control allocation count.
- **GC collections:** Gen 0/1/2 collection counts during the measured population/layout interval.
- **Realized containers:** counts only the \`ListViewItem\` elements in the realized visual tree. It does not walk all 50,000 item indices.
- **Wheel response:** time from a wheel input to the first non-zero \`ScrollChanged\` event, plus total time until scrolling/animation settles.

The report shows P50 and P95 across measured rounds. Raw samples are also written as a CSV file under \`Documents\\UI.WPF.Modern.Performance\`. Data-object creation time and its UI-thread allocation count are reported separately from list population/layout.

The \`Append 1,000\` button additionally measures the cost of incremental \`ObservableCollection\` additions across both panes, including layout and UI-thread allocations. This is intentionally a different workload from initial population.

## Interpretation and limitations

- Use Release builds, the same machine/window size/DPI, and close unrelated heavy applications before comparing revisions.
- Run more than one item count. A virtualized list should realize a small number of containers relative to the total item count.
- The two panes use the same item template and the same already-created data objects. Each style is loaded alone during the measurement; both panes are repopulated only after all isolated measurements finish.
- Wheel response includes the actual style's scroll viewer behavior. A smooth-scroll animation can have a noticeably later settled time than its first visible response; these are reported separately.
- Managed heap delta and process working-set delta answer different questions. Working-set results can be affected by WPF, the CLR, native allocations, and OS memory policy.
- This is a manual diagnostic harness, not a flaky CI pass/fail threshold. CI builds the harness and runs the control regression tests; performance values should be captured on a representative Windows machine and compared using repeated medians/P95s.
