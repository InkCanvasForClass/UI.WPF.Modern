# ListView performance harness

A manual WPF benchmark application for comparing the platform ListView baseline with the implicit ListView style supplied by iNKORE.UI.WPF.Modern.

## Run

On Windows with the .NET 6 SDK and Windows Desktop targeting pack:

```powershell
dotnet run --project tests/Performance/ListViewPerformance.csproj -c Release
```

Choose 1k, 5k, 10k, or 50k items and run the comparison. The harness reports first-population/layout elapsed time, realized ListViewItem container count, and process managed memory. It also supports appending batches of 1,000 items.

## Interpretation

- Run each size several times and compare medians; close unrelated applications first.
- A virtualized list should realize a small number of containers relative to the total item count (roughly the visible viewport plus cache).
- The two panes share the same data objects and item template. The baseline pane uses the WPF default theme style; the modern pane receives the library's implicit styles from `XamlControlsResources`.
- This is a diagnostic harness, not a pass/fail microbenchmark. Results depend on machine, DPI, window size, runtime, and warm-up state.
