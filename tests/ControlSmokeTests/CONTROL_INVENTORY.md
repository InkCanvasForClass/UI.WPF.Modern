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
4. Verifies the implicit ListView style enables virtualization, grouping virtualization, recycling, and logical scrolling without local attached-property overrides; enforces a 64-container realization budget.
5. Exercises a ListView with 4,000 rows, header and footer; counts realized containers and checks the footer at the end of the scroll extent, with the same 64-container budget.
6. Exercises GridView and grouped ListView virtualization with a 64-container realization budget.
7. Checks the basic ListViewItem visual-tree budget, verifies the multiple-selection affordance is collapsed for single selection and enabled for multiple selection, and toggles PressHelper attachment.
8. Verifies per-control and process-wide scroll-animation switches, including disabling an animation in progress, immediate non-animated scrolling, rapid wheel-input convergence, completion state, and nested-scroll boundary bubbling.
9. Exercises DataGrid row and column virtualization with 4,000 rows and 32 columns, enforces a 64-row realization budget, then checks selected/focused visual state does not inflate the realized cell tree.

Coverage mapped to the optimization plan:

| Area | Regression coverage |
| --- | --- |
| P0 — ListView virtualization | Implicit-style defaults, recycling, 64-container realization limit, Header/Footer rendering, grouped virtualization, logical scrolling |
| P1 — item-template cost | Simple-row visual-tree budget, multi-select visual state, PressHelper enable/disable lifecycle |
| P2 — scrolling | Per-viewer and process-wide animation switches, mid-animation disable, duplicate-target suppression, rapid wheel retargeting, completion, boundary bubbling |
| P3 — DataGrid | Realized row/cell limits, row selection state, no extra cell-tree creation on selection |

The test covers both the per-viewer `IsScrollAnimationEnabled` option and the process-wide `ScrollViewerEx.IsGlobalScrollAnimationEnabled` switch.

This is the automatic smoke/regression baseline, not a replacement for scenario tests. Types requiring constructor parameters, a live Window/Popup/Media/Office host, or special data sources still need focused tests. The manual performance harness remains separate and is not counted as a CI test.

## Conditional-branch and loop review

The review focused on high-frequency and stateful paths: `ScrollViewerEx`, `ScrollInfoAdapter`, `ItemsRepeater` layout/recycling, `ViewManager`, `DataGridHelper`, and `NavigationView`.

- The performance harness and regression helper no longer iterate through every item index to count realized containers. They traverse the visual tree, whose size is bounded by realized UI elements under virtualization, instead of making the diagnostic O(total items).
- `ScrollViewerEx.ChangeView` now skips a new animation when the requested destination already matches the active animation target (and still honors an explicit `disableAnimation` request). The wheel animation reuses one frozen `CubicEase` rather than allocating a new Freezable for every retarget, and caches completion delegates instead of allocating a closure for every wheel retarget.
- The high-frequency `ScrollViewerEx` paths were checked for conditions inside per-item loops; no such item-scanning loop remains in the measured scroll path. Guards for invalid offsets, axis selection, animation ownership/completion, scroll boundaries, and dispatcher/template lifecycle remain intentional.
- `ViewManager` loops walk the realized child collection or pinned-element pool while applying collection-change index remapping, recycling, and ownership transitions. These collections are bounded by realized/pinned UI elements under virtualization; paired `if` checks protect ownership and recycling invariants, so flattening them would not remove total-data scans.
- `NavigationView` loops in the reviewed paths either walk the visual/parent chain to resolve a nested navigation container or copy a footer data source when it changes. `DataGridHelper` enumerates columns on column collection changes. They are not per-row/per-frame render scans, and their null/type/index checks protect optional templates and collection state.
- The remaining branches in ItemsRepeater and NavigationView primarily guard reentrancy, virtualization ownership, template lifecycle, optional template parts, and navigation state transitions; these are state-machine guards and should not be mechanically collapsed.
- The legacy `ScrollInfoAdapter` smooth-scroll path is currently not wired into `ScrollViewerEx.OnLoaded` (its hookup block is commented out), so its repeated `ScrollOwner.CanContentScroll` checks are not on the active ListView scroll path.
