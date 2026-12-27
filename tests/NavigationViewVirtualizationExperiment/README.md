# NavigationView virtualization experiment

This is a test-only, controlled A/B harness. It does not change production control defaults.

## Question

Does enabling `StackLayout.DisableVirtualization = false` reduce NavigationView's realized visual tree and improve expansion cost without breaking the behaviors that currently motivate disabling virtualization?

The production control currently forces `DisableVirtualization = true` on its left menu, top menu, overflow, and footer repeaters. The harness overrides every realized NavigationView `StackLayout` after template application, then reapplies the selected mode after expansion creates nested repeaters. No production source is patched.

## Protocol

- Uses the same NavigationView control, templates, item factory, repeaters, and StackLayout implementation as the library.
- Runs each mode in a fresh NavigationView instance.
- Tests 4 × 20, 8 × 50, and 12 × 100 top-level group/child workloads.
- Runs five measured repetitions per workload and alternates A/B order on each repetition.
- Measures initial realized containers, expansion through the third composition frame, nested expansion, realized containers after scrolling, and total sample duration.
- Exercises keyboard focus, selected-item propagation, UI Automation peer creation/child enumeration, and expansion with the pane closed (flyout path).
- Writes raw samples to `artifacts/navigationview-virtualization-experiment.json`.

`VirtualizationEnabled=true` means `DisableVirtualization=false`; `false` means the current production behavior, `DisableVirtualization=true`.

## Run

On Windows with the .NET 6 SDK and Windows Desktop runtime:

```powershell
msbuild tests/NavigationViewVirtualizationExperiment/NavigationViewVirtualizationExperiment.csproj -restore -p:Configuration=Release
.	estsNavigationViewVirtualizationExperimentinRelease
et6.0-windows10.0.18362.0NavigationViewVirtualizationExperiment.exe
```

The app exits after the experiment. Results are written next to the executable under `artifacts`.

## Interpretation

Compare medians by workload and mode; do not compare a single best sample. A virtualization win is not sufficient by itself: focus, selection, automation, nested expansion, scrolling, and closed-pane expansion must remain successful. The experiment deliberately leaves production behavior unchanged. A separate follow-up should be proposed only if the A/B results are repeatable and all behavior checks pass.
