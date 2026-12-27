# NavigationView virtualization experiment

This is a test-only, controlled A/B harness. It does not change production control defaults.

## Question

Does enabling `StackLayout.DisableVirtualization = false` on the five NavigationView template repeaters reduce the realized visual tree and improve expansion cost without breaking the behaviors that currently motivate disabling virtualization?

The production control sets this property to `true` on `MenuItemsHost`, `FooterMenuItemsHost`, `TopNavMenuItemsHost`, `TopNavMenuItemsOverflowHost`, and `TopFooterMenuItemsHost`. The harness changes only those named repeaters. Nested `NavigationViewItem` repeaters keep their normal default, isolating the exact production switch.

## Protocol

- Uses the same NavigationView control, templates, item factory, repeaters, and StackLayout implementation as the library.
- Runs each mode in a fresh NavigationView instance.
- Tests 24×20, 80×30, and 200×40 top-level group/child workloads.
- Runs five measured repetitions per workload and alternates A/B order on each repetition.
- Measures initial realized containers, expansion through the third composition frame, nested expansion, realized containers after scrolling, and total sample time.
- Forces the nested item's template to apply before expansion, records whether it is loaded and has its own repeater, and verifies that nested child containers are actually realized.
- Exercises keyboard focus, selected-item propagation, UI Automation peer creation/child enumeration, and expansion with the pane closed in `LeftCompact` mode.
- Writes raw samples to `artifacts/navigationview-virtualization-experiment.json`.
- Fails fast if composition frames stop arriving; no sample can wait indefinitely.

`VirtualizationEnabled=true` means `DisableVirtualization=false`; `false` means the current production behavior, `DisableVirtualization=true`.

## Run

On Windows with the .NET 6 SDK and Windows Desktop runtime:

```powershell
msbuild tests/NavigationViewVirtualizationExperiment/NavigationViewVirtualizationExperiment.csproj -restore -p:Configuration=Release
./tests/NavigationViewVirtualizationExperiment/bin/Release/net6.0-windows10.0.18362.0/NavigationViewVirtualizationExperiment.exe
```

The app exits after the experiment. Results are written next to the executable under `artifacts`.

## Interpretation

Compare medians by workload and mode; do not compare a single best sample. A virtualization win is not sufficient by itself: focus, selection, automation, nested expansion, scrolling, and closed-pane expansion must also remain successful. The experiment deliberately leaves production behavior unchanged. A separate follow-up should be proposed only if the A/B results are repeatable and all behavior checks pass.
