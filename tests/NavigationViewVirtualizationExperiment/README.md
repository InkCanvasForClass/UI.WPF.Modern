# NavigationView virtualization matrix

This is a test-only, controlled A/B harness. It does not change production control behavior.

## Question

Does enabling `StackLayout.DisableVirtualization = false` on one NavigationView template repeater at a time reduce realized containers and expansion cost without breaking the behaviors that currently motivate disabling virtualization?

The production control currently disables virtualization on five template repeaters:
- Left menu: `MenuItemsHost`
- Left footer: `FooterMenuItemsHost`
- Top primary: `TopNavMenuItemsHost`
- Top overflow: `TopNavMenuItemsOverflowHost`
- Top footer: `TopFooterMenuItemsHost`

The harness changes exactly one named repeater per sample. All other hosts retain the production setting. Nested `NavigationViewItem` repeaters retain their normal default.

## Matrix

- Pane modes: `Left`, `LeftCompact`, `LeftMinimal`, and `Top`.
- Left modes: menu and footer repeaters are tested independently.
- Top mode: primary, overflow, and footer repeaters are tested independently.
- Footer items are populated explicitly. Each scenario fails if its target repeater has no data, preventing an empty footer/overflow host from being reported as a successful test.
- Workloads: 24×20 and 80×30 groups/children.
- Three measured repetitions per scenario, alternating A/B order.
- Each sample uses a fresh NavigationView instance.
- The report records pane mode, target repeater, target item count, initial and post-expansion realized containers, expansion through the third composition frame, nested expansion, scrolling, and total sample time.
- Exercises keyboard focus, selected-item propagation, UI Automation peer creation/child enumeration, and closed-pane expansion.
- Writes raw samples to `artifacts/navigationview-virtualization-experiment.json`.
- Fails fast if composition frames stop arriving; no sample can wait indefinitely.

`VirtualizationEnabled=true` means `DisableVirtualization=false`; `false` means the current production behavior, `DisableVirtualization=true`.

## Run

On Windows with the .NET 6 SDK and Windows Desktop runtime:

```powershell
msbuild tests/NavigationViewVirtualizationExperiment/NavigationViewVirtualizationExperiment.csproj -restore -p:Configuration=Release
./tests/NavigationViewVirtualizationExperiment/bin/Any CPU/Release/net6.0-windows10.0.18362.0/NavigationViewVirtualizationExperiment.exe
```

The app exits after the experiment. Results are written next to the executable under `artifacts`.

## Interpretation and production gate

Compare medians by **pane mode + target repeater + workload**; do not pool results across hosts. A virtualization win is not sufficient by itself: focus, selection, automation, nested expansion, scrolling, and closed-pane expansion must remain successful for that specific scenario.

This PR intentionally remains test-only. Production defaults should be changed only for the exact host/mode combinations that show repeatable gains and pass the behavior checks. In particular, results from the left menu do not authorize changing Top primary, overflow, or footer behavior.
