# UI control inventory and test coverage

This inventory is generated from the repository tree on the `main` branch. It records the XAML resources that define control templates/styles and the control-specific dictionaries merged by `iNKORE.UI.WPF.Modern.Controls/Themes/Generic.xaml`.

## WPF theme dictionaries (45)

These dictionaries supply Fluent styles for the built-in WPF control surface and related primitives:

- AutoSuggestBox
- Button
- Calendar
- CheckBox
- ComboBox
- CommandBar
- ContextMenu
- DataGrid
- DatePicker
- Expander
- GridSplitter
- GroupBox
- GroupItem
- Hyperlink
- InfoBar
- Label
- ListBox
- ListView
- Menu
- MenuItem
- NavigationBackButton
- NavigationView
- PasswordBox
- PipsPager
- Pivot
- ProgressBar
- RadioButton
- RatingControl
- RepeatButton
- ResizeGrip
- RichTextBox
- ScrollBar
- ScrollViewer
- Slider
- StatusBar
- TabControl
- TeachingTip
- TextBox
- TextStyles
- TimePicker
- ToggleButton
- ToolBar
- ToolTip
- TreeView
- Window

## Library-owned control dictionaries (41)

These are merged from `iNKORE.UI.WPF.Modern.Controls/Themes/Generic.xaml`:

- Community: SettingsCard, SettingsExpander
- Extended: MessageBox
- Windows: AutoSuggestBox
- Windows: CommandBar (AppBarButton, AppBarElementContainer, AppBarRepeatButton, AppBarSeparator, AppBarToggleButton, CommandBar)
- Windows: CommandBarFlyout
- Windows: ContentDialog
- Windows: DropDownButton
- Windows: FlipView
- Windows: FlyoutPresenter
- Windows: HyperlinkButton
- Windows: InfoBadge
- Windows: InfoBar
- Windows: InputBoxContent
- Windows: ListView and GridView
- Windows: MediaPlayerElement and MediaTransportControls
- Windows: MenuFlyout
- Windows: NavigationView
- Windows: NumberBox
- Windows: ParallaxView
- Windows: PersonPicture
- Windows: PipsPager
- Windows: ProgressBar
- Windows: ProgressRing
- Windows: RadioButtons
- Windows: RadioMenuItem
- Windows: RatingControl
- Windows: SplitButton
- Windows: SplitView
- Windows: TeachingTip
- Windows: TimePicker
- Windows: ToggleSwitch
- Windows: TransitioningContentControl
- Windows: TwoPaneView

## CI coverage

`ControlSmokeTests` is a VSTest project executed with `dotnet test` on Windows. It:

1. Loads `XamlControlsResources` and checks the implicit styles for the built-in WPF control types.
2. Discovers public, non-abstract `FrameworkElement` types with public parameterless constructors in both UI assemblies.
3. Constructs each discovered type and exercises `ApplyTemplate`, measure, arrange and layout on an STA thread.
4. Verifies the implicit ListView style enables virtualization, recycling, and logical scrolling without local attached-property overrides; enforces a 64-container realization budget.
5. Exercises a ListView with 4,000 rows, header and footer; counts realized containers and checks the footer at the end of the scroll extent, with the same 64-container budget.
6. Exercises GridView Header/Footer layout and grouped ListView virtualization using an explicit `VirtualizingStackPanel` with 200 groups; enforces 32 realized groups and 64 realized items.
7. Checks the basic ListViewItem visual-tree budget (one Grid after template flattening), verifies the multiple-selection affordance is collapsed for single selection and enabled for multiple selection, and toggles PressHelper attachment.
8. Verifies per-control and process-wide scroll-animation switches, including disabling an animation in progress, immediate non-animated scrolling, rapid wheel-input convergence, completion state, and nested-scroll boundary bubbling.
9. Exercises DataGrid row and column virtualization with 4,000 rows and 32 columns using the control's own virtualization defaults, enforces a 64-row realization budget, then checks selected/focused visual state does not add Rectangle visuals to the cell tree.\n10. Runs paired WPF-baseline/Modern ListView runtime measurements at 1,000, 5,000, 10,000, and 50,000 items (three measured rounds per style and size, with warm-up and alternating order); reports P50/P95 layout time, UI-thread allocations, retained managed-heap delta, process working-set delta, and realized-container counts.

Coverage mapped to the optimization plan:

| Area | Regression coverage |
| --- | --- |
| P0 — ListView virtualization | DockPanel Header/Footer layout, ScrollContentPresenter viewport cell, implicit-style defaults, recycling, 64-container realization limit, GridView and grouped virtualization |
| P1 — item-template cost | One-Grid ListViewItem template, lightweight StackPanel benchmark template, multi-select visual state, preview-event PressHelper lifecycle |
| P2 — scrolling | Per-viewer and process-wide animation switches, mid-animation disable, duplicate-target suppression, same-dispatcher-frame wheel coalescing, completion, boundary bubbling |
| P3 — DataGrid | Default row/column virtualization, realized row/cell limits, one custom presenter per cell, OnRender selection/focus decorations, no extra rectangle visuals on selection |

The test covers both the per-viewer `IsScrollAnimationEnabled` option and the process-wide `ScrollViewerEx.IsGlobalScrollAnimationEnabled` switch.

This is the automatic smoke/regression baseline, not a replacement for scenario tests. Types requiring constructor parameters, a live Window/Popup/Media/Office host, or special data sources still need focused tests. The interactive manual performance harness remains available for longer 5/10-round measurements and CSV export. CI also runs a bounded 3-round runtime matrix at 1k/5k/10k/50k items; the P95 of three samples is a diagnostic nearest-rank maximum, not a statistically strong tail-latency estimate.

## Conditional-branch and loop review

The review focused on high-frequency and stateful paths: `ScrollViewerEx`, `ScrollInfoAdapter`, `ItemsRepeater` layout/recycling, `ViewManager`, `DataGridHelper`, and `NavigationView`.

- The performance harness and regression helper no longer iterate through every item index to count realized containers. They traverse the visual tree, whose size is bounded by realized UI elements under virtualization, instead of making the diagnostic O(total items).
- `PressHelper` shares static mouse-event delegates across item containers and uses preview button events so nested content does not prevent the owning item from observing a press; disabling the helper still detaches all four handlers.
- `ScrollViewerEx.ChangeView` now skips a new animation when the requested destination already matches the active animation target (and still honors an explicit `disableAnimation` request). The wheel path coalesces queued input at dispatcher Background priority before retargeting, reuses one frozen `CubicEase`, and caches completion delegates rather than allocating a closure for each retarget.
- ListView and GridView templates place Header/Footer outside the scrollable viewport and use a DockPanel with the ScrollViewerEx as the fill child. The default ScrollViewer template keeps the ScrollContentPresenter in the actual scrollable Grid cell rather than spanning scrollbar rows/columns, and lets ScrollContentPresenter use the bound logical-scrolling mode.
- ListViewItem's content presenter and pressed indicator now share one Grid; the former nested content/indicator Grids are removed. PressHelper listens to preview mouse-button events so presses originating from nested content reach the item root.
- DataGridCellPresenter caches only the three drawing Pens, creates them lazily when the corresponding visual is needed, and invalidates them when the theme brush or thickness changes. The expanded cell style reuses the same single-presenter template.
- The high-frequency `ScrollViewerEx` paths were checked for conditions inside per-item loops; no such item-scanning loop remains in the measured scroll path. Guards for invalid offsets, axis selection, animation ownership/completion, scroll boundaries, and dispatcher/template lifecycle remain intentional.
- `ViewManager` loops walk the realized child collection or pinned-element pool while applying collection-change index remapping, recycling, and ownership transitions. These collections are bounded by realized/pinned UI elements under virtualization; paired `if` checks protect ownership and recycling invariants, so flattening them would not remove total-data scans.
- `NavigationView` loops in the reviewed paths either walk the visual/parent chain to resolve a nested navigation container or copy a footer data source when it changes. `DataGridHelper` enumerates columns on column collection changes. They are not per-row/per-frame render scans, and their null/type/index checks protect optional templates and collection state.
- The remaining branches in ItemsRepeater and NavigationView primarily guard reentrancy, virtualization ownership, template lifecycle, optional template parts, and navigation state transitions; these are state-machine guards and should not be mechanically collapsed.
- The legacy `ScrollInfoAdapter` smooth-scroll path is currently not wired into `ScrollViewerEx.OnLoaded` (its hookup block is commented out), so its repeated `ScrollOwner.CanContentScroll` checks are not on the active ListView scroll path.
