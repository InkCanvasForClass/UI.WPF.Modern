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
4. Includes a nested-scroll regression test that verifies wheel input bubbles at a scroll boundary and does not leave the animation state stuck.

This is the automatic smoke-test baseline, not a replacement for scenario tests. Types requiring constructor parameters, a live Window/Popup/Media/Office host, or special data sources are recorded as not covered by reflection discovery and need focused tests. The manual performance harness remains separate and is not counted as a CI test.

## Conditional-branch review

The first code review pass focused on high-frequency and stateful paths: `ScrollViewerEx`, `ScrollInfoAdapter`, `ItemsRepeater` layout/recycling, `ViewManager`, `DataGridHelper`, and `NavigationView`.

The scroll-wheel boundary defect and its regression test are documented in the PR description. The remaining branches in ItemsRepeater and NavigationView primarily guard reentrancy, virtualization ownership, template lifecycle, optional template parts, and navigation state transitions; these are state-machine guards and should not be mechanically collapsed. The legacy `ScrollInfoAdapter` smooth-scroll path is currently not wired into `ScrollViewerEx.OnLoaded` (its hookup block is commented out), so its repeated `ScrollOwner.CanContentScroll` checks are not on the active ListView scroll path.
