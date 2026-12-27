using System.ComponentModel;
using System.Diagnostics;
using System.Collections.ObjectModel;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Windows.Shell;
using iNKORE.UI.WPF.Modern;
using iNKORE.UI.WPF.Modern.Controls;
using iNKORE.UI.WPF.Modern.Controls.Helpers;
using iNKORE.UI.WPF.Modern.Controls.Primitives;
using iNKORE.UI.WPF.Modern.Helpers.Styles;
using Xunit;
using WpfListViewItem = System.Windows.Controls.ListViewItem;
using WpfListView = System.Windows.Controls.ListView;
using WpfProgressBar = System.Windows.Controls.ProgressBar;

namespace iNKORE.UI.WPF.Modern.ControlSmokeTests;

public sealed class ThemeAndControlSmokeTests
{
    [Fact]
    public void Theme_resources_and_public_controls_load_on_sta()
    {
        RunOnSta(() =>
        {
            var failures = new List<string>();
            RunScenario("Theme/control loading", VerifyThemeResourcesAndControls, failures);
            RunScenario("Acrylic tint update avoids window style reset", VerifyAcrylicTintUpdateDoesNotResetWindowStyle, failures);
            RunScenario("Backdrop changes reuse initialized window style and chrome", VerifyBackdropChangesReuseWindowStyleAndChrome, failures);
            RunScenario("Requested theme switching updates a loaded window", VerifyRequestedThemeSwitching, failures);
            RunScenario("Nested scroll boundary", VerifyWheelAtBoundaryBubblesWithoutStickingAnimation, failures);
            RunScenario("ScrollViewer unload cancels pending wheel work", VerifyScrollViewerUnloadedCancelsPendingWheelWork, failures);
            RunScenario("ScrollViewer content viewport cell", VerifyScrollViewerPresenterUsesViewportCell, failures);
            RunScenario("ListView virtualization defaults", VerifyListViewStyleEnablesVirtualizationByDefault, failures);
            RunScenario("ListView virtualization with header/footer", VerifyListViewVirtualizationWithHeaderAndFooter, failures);
            RunScenario("GridView ListView virtualization", VerifyGridViewStyleKeepsListVirtualized, failures);
            RunScenario("Grouped ListView virtualization", VerifyGroupedListViewKeepsVirtualizationEnabled, failures);
            RunScenario("ListView template and multi-select", VerifyListViewTemplateBudgetAndMultiSelectState, failures);
            RunScenario("Scroll animation and rapid wheel input", VerifyScrollAnimationCanBeDisabledAndRapidWheelInputConverges, failures);
            RunScenario("Duplicate ChangeView destination", VerifyDuplicateChangeViewDoesNotRestartAnimation, failures);
            RunScenario("DataGrid row/column virtualization", VerifyDataGridRowAndColumnVirtualization, failures);
            RunScenario("ItemsRepeater realized-index cache and collection changes", VerifyItemsRepeaterRealizedIndexCache, failures);
            RunScenario("ItemsRepeaterScrollHost anchor candidate indexing", VerifyItemsRepeaterScrollHostAnchorCandidateIndex, failures);
            RunScenario("RecyclePool owner-aware lookup order", VerifyRecyclePoolOwnerAwareLookup, failures);
            RunScenario("NavigationView split-vector index mapping", VerifyNavigationViewSplitVectorIndexMapping, failures);
            RunScenario("NavigationView left-menu virtualization policy", VerifyNavigationViewLeftMenuVirtualizationPolicy, failures);
            RunScenario("NavigationView bulk split-vector initialization", VerifyNavigationViewBulkInitialization, failures);
            RunScenario("Frame back stack depth tracks incremental journal changes", VerifyFrameBackStackDepth, failures);
            RunScenario("InfoBarPanel horizontal and vertical layout", VerifyInfoBarPanelLayout, failures);
            RunScenario("ListView runtime elapsed time and memory", VerifyListViewRuntimePerformanceDiagnostics, failures);

            Assert.True(failures.Count == 0,
                "One or more control regression scenarios failed:" + Environment.NewLine + string.Join(Environment.NewLine, failures));
        });
    }

    private static void RunScenario(string name, Action scenario, ICollection<string> failures)
    {
        try
        {
            scenario();
        }
        catch (Exception exception)
        {
            failures.Add($"{name}: {exception}");
        }
    }

    private static void VerifyBackdropChangesReuseWindowStyleAndChrome()
    {
        var window = new Window
        {
            Width = 420,
            Height = 280,
            Content = new Grid(),
            ShowInTaskbar = false,
            ShowActivated = false
        };

        try
        {
            WindowHelper.SetUseModernWindowStyle(window, true);
            window.Show();
            PumpDispatcher(window.Dispatcher, 100);

            var initializedStyle = window.Style;
            var initializedChrome = WindowChrome.GetWindowChrome(window);
            Assert.NotNull(initializedChrome);

            WindowHelper.SetSystemBackdropType(window, BackdropType.Acrylic10);
            PumpDispatcher(window.Dispatcher, 50);

            Assert.Same(initializedStyle, window.Style);
            Assert.Same(initializedChrome, WindowChrome.GetWindowChrome(window));
            Assert.Equal(new Thickness(0, 1, 0, 0), initializedChrome.GlassFrameThickness);

            WindowHelper.SetSystemBackdropType(window, BackdropType.Mica);
            PumpDispatcher(window.Dispatcher, 50);
            Assert.Equal(new Thickness(-1), initializedChrome.GlassFrameThickness);

            // Exercise every supported backdrop selection through the same live window.
            // Switching materials must update native chrome without replacing the WPF style
            // or allocating a new WindowChrome instance.
            var backdropTypes = new[]
            {
                BackdropType.None,
                BackdropType.Mica,
                BackdropType.Acrylic10,
                BackdropType.Acrylic11,
                BackdropType.Acrylic,
                BackdropType.Tabbed
            };

            foreach (var backdropType in backdropTypes)
            {
                WindowHelper.SetSystemBackdropType(window, backdropType);
                PumpDispatcher(window.Dispatcher, 25);

                Assert.Same(initializedStyle, window.Style);
                Assert.Same(initializedChrome, WindowChrome.GetWindowChrome(window));

                var actualBackdrop = backdropType.GetActualBackdropType();
                var expectedGlassFrame = actualBackdrop == BackdropType.Acrylic10
                    ? new Thickness(0, 1, 0, 0)
                    : new Thickness(-1);
                Assert.Equal(expectedGlassFrame, initializedChrome.GlassFrameThickness);
            }
        }
        finally
        {
            if (window.IsVisible)
            {
                window.Close();
                PumpDispatcher(Application.Current.Dispatcher, 50);
            }
        }
    }

    private static void VerifyAcrylicTintUpdateDoesNotResetWindowStyle()
    {
        var window = new Window();
        var existingStyle = new Style(typeof(Window));
        window.Style = existingStyle;

        // A tint value has no effect while the window is using the default backdrop.
        // It must not clear a caller-provided style or trigger a full style reapplication.
        WindowHelper.SetAcrylic10Color(window, Colors.CornflowerBlue);

        Assert.Same(existingStyle, window.Style);
    }

    private static void VerifyRequestedThemeSwitching()
    {
        var window = new Window
        {
            Width = 360,
            Height = 240,
            Content = new StackPanel
            {
                Children =
                {
                    new Button { Content = "Theme-aware button" },
                    new TextBlock { Text = "Theme-aware text" },
                    new TextBox { Text = "Theme-aware input" }
                }
            },
            ShowInTaskbar = false,
            ShowActivated = false
        };

        try
        {
            ThemeManager.SetRequestedTheme(window, ElementTheme.Light);
            window.Show();
            PumpDispatcher(window.Dispatcher, 50);

            ThemeManager.SetRequestedTheme(window, ElementTheme.Dark);
            PumpDispatcher(window.Dispatcher, 50);
            Assert.Equal(ElementTheme.Dark, ThemeManager.GetRequestedTheme(window));
            Assert.Equal(ElementTheme.Dark, ThemeManager.GetActualTheme(window));

            ThemeManager.SetRequestedTheme(window, ElementTheme.Light);
            PumpDispatcher(window.Dispatcher, 50);
            Assert.Equal(ElementTheme.Light, ThemeManager.GetActualTheme(window));
        }
        finally
        {
            if (window.IsVisible)
            {
                window.Close();
                PumpDispatcher(Application.Current.Dispatcher, 50);
            }
        }
    }

    private static void VerifyFrameBackStackDepth()
    {
        var frame = new iNKORE.UI.WPF.Modern.Controls.Frame();
        var window = new Window
        {
            Width = 320,
            Height = 240,
            Content = frame,
            ShowInTaskbar = false,
            ShowActivated = false
        };

        try
        {
            window.Show();
            PumpDispatcher(window.Dispatcher, 50);

            Assert.True(frame.Navigate(new iNKORE.UI.WPF.Modern.Controls.Page()));
            PumpDispatcher(window.Dispatcher, 50);
            Assert.Equal(0, frame.BackStackDepth);

            Assert.True(frame.Navigate(new iNKORE.UI.WPF.Modern.Controls.Page()));
            PumpDispatcher(window.Dispatcher, 50);
            Assert.Equal(1, frame.BackStackDepth);

            Assert.True(frame.Navigate(new iNKORE.UI.WPF.Modern.Controls.Page()));
            PumpDispatcher(window.Dispatcher, 50);
            Assert.Equal(2, frame.BackStackDepth);

            frame.GoBack();
            PumpDispatcher(window.Dispatcher, 50);
            Assert.Equal(1, frame.BackStackDepth);

            frame.Navigate(new iNKORE.UI.WPF.Modern.Controls.Page());
            PumpDispatcher(window.Dispatcher, 50);
            Assert.Equal(2, frame.BackStackDepth);
        }
        finally
        {
            if (window.IsVisible)
            {
                window.Close();
                PumpDispatcher(Application.Current.Dispatcher, 50);
            }
        }
    }

    private static void VerifyInfoBarPanelLayout()
    {
        var horizontal = new InfoBarPanel
        {
            HorizontalOrientationPadding = new Thickness(2, 1, 4, 2)
        };
        var firstHorizontal = new FixedSizeElement(30, 10);
        var secondHorizontal = new FixedSizeElement(40, 15);
        InfoBarPanel.SetHorizontalOrientationMargin(firstHorizontal, new Thickness(1, 2, 3, 4));
        InfoBarPanel.SetHorizontalOrientationMargin(secondHorizontal, new Thickness(5, 6, 7, 8));
        horizontal.Children.Add(firstHorizontal);
        horizontal.Children.Add(secondHorizontal);

        horizontal.Measure(new Size(200, 100));
        Assert.Equal(new Size(84, 18), horizontal.DesiredSize);
        horizontal.Arrange(new Rect(0, 0, 120, 40));

        var firstHorizontalSlot = LayoutInformation.GetLayoutSlot(firstHorizontal);
        var secondHorizontalSlot = LayoutInformation.GetLayoutSlot(secondHorizontal);
        Assert.Equal(new Rect(2, 3, 30, 10), firstHorizontalSlot);
        Assert.Equal(new Rect(40, 7, 80, 15), secondHorizontalSlot);

        var vertical = new InfoBarPanel
        {
            ForceVertical = true,
            VerticalOrientationPadding = new Thickness(1, 3, 2, 4)
        };
        var firstVertical = new FixedSizeElement(30, 10);
        var secondVertical = new FixedSizeElement(40, 15);
        InfoBarPanel.SetVerticalOrientationMargin(firstVertical, new Thickness(2, 8, 0, 3));
        InfoBarPanel.SetVerticalOrientationMargin(secondVertical, new Thickness(4, 5, 0, 9));
        vertical.Children.Add(firstVertical);
        vertical.Children.Add(secondVertical);

        vertical.Measure(new Size(200, 100));
        Assert.Equal(new Size(43, 40), vertical.DesiredSize);
        vertical.Arrange(new Rect(0, 0, 80, 80));

        Assert.Equal(new Rect(3, 3, 30, 10), LayoutInformation.GetLayoutSlot(firstVertical));
        Assert.Equal(new Rect(5, 21, 40, 15), LayoutInformation.GetLayoutSlot(secondVertical));
    }

    private static void VerifyThemeResourcesAndControls()
    {
        var application = Application.Current ?? new Application();
        application.ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var themeResources = new ThemeResources();
        ((ISupportInitialize)themeResources).BeginInit();
        ((ISupportInitialize)themeResources).EndInit();
        application.Resources.MergedDictionaries.Add(themeResources);
        application.Resources.MergedDictionaries.Add(new XamlControlsResources());

        var themeControlTypes = new[]
        {
            typeof(Button),
            typeof(CheckBox),
            typeof(ComboBox),
            typeof(DataGrid),
            typeof(DatePicker),
            typeof(Calendar),
            typeof(Expander),
            typeof(GridSplitter),
            typeof(GroupBox),
            typeof(GroupItem),
            typeof(Label),
            typeof(ListBox),
            typeof(WpfListView),
            typeof(Menu),
            typeof(MenuItem),
            typeof(PasswordBox),
            typeof(WpfProgressBar),
            typeof(RadioButton),
            typeof(RepeatButton),
            typeof(ResizeGrip),
            typeof(RichTextBox),
            typeof(ScrollBar),
            typeof(ScrollViewer),
            typeof(Slider),
            typeof(StatusBar),
            typeof(StatusBarItem),
            typeof(TabControl),
            typeof(TextBlock),
            typeof(TextBox),
            typeof(ToggleButton),
            typeof(ToolBar),
            typeof(ToolTip),
            typeof(TreeView)
        };

        var failures = new List<string>();
        var tested = new HashSet<Type>();

        foreach (var type in themeControlTypes)
        {
            TryCreateAndLayout(type, failures, tested);
        }

        var customControlAssemblies = new[]
        {
            typeof(XamlControlsResources).Assembly,
            typeof(NumberBox).Assembly
        }.Distinct();

        var customControlTypes = customControlAssemblies
            .SelectMany(GetLoadableTypes)
            .Where(type => type.IsClass && !type.IsAbstract && !type.ContainsGenericParameters)
            // This toolbar requires a CommandBarFlyout templated parent and cannot be laid out standalone.
            .Where(type => type != typeof(CommandBarFlyoutToolBar))
            .Where(type => type.Namespace?.StartsWith("iNKORE.UI.WPF.Modern", StringComparison.Ordinal) == true)
            .Where(type => typeof(FrameworkElement).IsAssignableFrom(type))
            .Where(type => type.GetConstructor(Type.EmptyTypes) is not null)
            .Distinct()
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .ToArray();

        foreach (var type in customControlTypes)
        {
            TryCreateAndLayout(type, failures, tested);
        }

        Assert.True(themeControlTypes.Length >= 30, "The built-in theme control inventory unexpectedly shrank.");
        Assert.True(customControlTypes.Length >= 20,
            $"Expected broad custom-control discovery, but found only {customControlTypes.Length} public parameterless FrameworkElement types.");

        Console.WriteLine($"Theme controls checked: {themeControlTypes.Length}");
        Console.WriteLine($"Public custom controls checked: {customControlTypes.Length}");
        Console.WriteLine($"Unique control types exercised: {tested.Count}");

        Assert.True(failures.Count == 0,
            "Control construction/template/layout failures:" + Environment.NewLine + string.Join(Environment.NewLine, failures));
    }

    private static void VerifyWheelAtBoundaryBubblesWithoutStickingAnimation()
    {
        var inner = new ScrollViewerEx
        {
            Width = 120,
            Height = 120,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            IsScrollAnimationEnabled = true,
            Content = new Border
            {
                Width = 100,
                Height = 600
            }
        };

        var parent = new Border { Child = inner };
        parent.Measure(new Size(140, 140));
        parent.Arrange(new Rect(0, 0, 140, 140));
        parent.UpdateLayout();

        Assert.True(inner.ScrollableHeight > 0, "The inner ScrollViewer must have a scrollable range.");

        inner.ScrollToVerticalOffset(inner.ScrollableHeight);
        parent.UpdateLayout();
        Assert.Equal(inner.ScrollableHeight, inner.VerticalOffset, 2);

        var parentReceivedWheel = false;
        parent.AddHandler(
            Mouse.MouseWheelEvent,
            new MouseWheelEventHandler((_, _) => parentReceivedWheel = true));

        var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120)
        {
            RoutedEvent = Mouse.MouseWheelEvent
        };

        inner.RaiseEvent(args);

        Assert.False(args.Handled, "A viewer at its lower boundary must not mark the wheel event handled.");
        Assert.True(parentReceivedWheel, "The wheel event must bubble to the parent when the inner viewer cannot scroll further.");
        Assert.False(
            ScrollViewerBehavior.GetIsAnimating(inner),
            "A wheel event that produces no movement must not leave the viewer in the animating state.");
    }


    private static void VerifyScrollViewerUnloadedCancelsPendingWheelWork()
    {
        var viewer = new ScrollViewerEx
        {
            Width = 180,
            Height = 120,
            IsScrollAnimationEnabled = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new Border { Width = 160, Height = 800 }
        };

        var window = ShowInWindow(viewer, 240, 180);
        try
        {
            // Keep this test independent from static setting changes made by other scenarios.
            ScrollViewerEx.IsGlobalScrollAnimationEnabled = true;
            Assert.True(viewer.ScrollableHeight > 0);
            RaiseMouseWheel(viewer, -120);

            // Unload before the coalesced Background dispatcher callback can run.
            window.Close();
            PumpDispatcher(viewer.Dispatcher, 50);

            Assert.Equal(0, viewer.VerticalOffset, 1);
            Assert.False(ScrollViewerBehavior.GetIsAnimating(viewer),
                "A pending wheel update must not animate a ScrollViewer after it is unloaded.");
        }
        finally
        {
            if (window.IsVisible)
            {
                window.Close();
            }

            PumpDispatcher(Application.Current.Dispatcher, 50);
        }
    }

    private static void VerifyScrollViewerPresenterUsesViewportCell()
    {
        var viewer = new ScrollViewerEx
        {
            Width = 320,
            Height = 220,
            CanContentScroll = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new Border { Width = 640, Height = 1200 }
        };

        var window = ShowInWindow(viewer, 360, 260);
        try
        {
            var presenter = Assert.IsAssignableFrom<ScrollContentPresenter>(
                FindVisualDescendant<ScrollContentPresenter>(viewer));
            Assert.True(presenter.CanContentScroll);
            Assert.Equal(0, Grid.GetRow(presenter));
            Assert.Equal(0, Grid.GetColumn(presenter));
            Assert.Equal(1, Grid.GetRowSpan(presenter));
            Assert.Equal(1, Grid.GetColumnSpan(presenter));
            Assert.True(viewer.ScrollableHeight > 0);
            Assert.True(viewer.ScrollableWidth > 0);
        }
        finally
        {
            window.Close();
            PumpDispatcher(Application.Current.Dispatcher, 50);
        }
    }

    private static void VerifyListViewStyleEnablesVirtualizationByDefault()
    {
        var items = Enumerable.Range(0, 4000).ToArray();
        var listView = new WpfListView
        {
            ItemsSource = items,
            SelectionMode = SelectionMode.Single
        };

        // Do not set virtualization attached properties locally: this verifies the implicit style defaults.
        var window = ShowInWindow(listView, 680, 440);
        try
        {
            Assert.True(VirtualizingPanel.GetIsVirtualizing(listView));
            Assert.True(VirtualizingPanel.GetIsVirtualizingWhenGrouping(listView));
            Assert.Equal(VirtualizationMode.Recycling, VirtualizingPanel.GetVirtualizationMode(listView));
            Assert.True(ScrollViewer.GetCanContentScroll(listView));

            Assert.InRange(CountVisualDescendants<WpfListViewItem>(listView), 1, 64);
        }
        finally
        {
            window.Close();
            PumpDispatcher(Application.Current.Dispatcher, 50);
        }
    }

    private static void VerifyListViewVirtualizationWithHeaderAndFooter()
    {
        var items = Enumerable.Range(0, 4000)
            .Select(index => new VirtualizedRow(index, $"Group {index % 20:D2}"))
            .ToArray();

        var listView = new WpfListView
        {
            ItemsSource = items,
            SelectionMode = SelectionMode.Single
        };
        ListViewHelper.SetHeader(listView, new TextBlock { Text = "LIST HEADER MARKER" });
        ListViewHelper.SetFooter(listView, new TextBlock { Text = "LIST FOOTER MARKER" });

        var window = ShowInWindow(listView, 680, 440);
        try
        {
            Assert.True(VirtualizingPanel.GetIsVirtualizing(listView));
            Assert.Equal(VirtualizationMode.Recycling, VirtualizingPanel.GetVirtualizationMode(listView));
            Assert.True(ScrollViewer.GetCanContentScroll(listView));
            var realized = CountGeneratedContainers<WpfListViewItem>(listView);
            Assert.InRange(realized, 1, 64);
            Assert.True(ContainsText(listView, "LIST HEADER MARKER"), "ListView header content must remain visible.");

            var scrollViewer = FindVisualDescendant<ScrollViewer>(listView);
            Assert.NotNull(scrollViewer);
            scrollViewer!.ScrollToEnd();
            PumpDispatcher(listView.Dispatcher, 100);
            Assert.True(ContainsText(listView, "LIST FOOTER MARKER"), "ListView footer content must remain visible at the end of the list.");
            Assert.True(ScrollViewer.GetCanContentScroll(listView), "ListView must retain logical scrolling for virtualization.");
        }
        finally
        {
            window.Close();
            PumpDispatcher(Application.Current.Dispatcher, 50);
        }
    }

    private static void VerifyGridViewStyleKeepsListVirtualized()
    {
        var items = Enumerable.Range(0, 3000)
            .Select(index => new VirtualizedRow(index, $"Group {index % 20:D2}"))
            .ToArray();

        var view = new System.Windows.Controls.GridView();
        view.Columns.Add(new System.Windows.Controls.GridViewColumn
        {
            Header = "Index",
            DisplayMemberBinding = new Binding(nameof(VirtualizedRow.Index)),
            Width = 120
        });
        view.Columns.Add(new System.Windows.Controls.GridViewColumn
        {
            Header = "Group",
            DisplayMemberBinding = new Binding(nameof(VirtualizedRow.Group)),
            Width = 180
        });

        var listView = new WpfListView
        {
            ItemsSource = items,
            SelectionMode = SelectionMode.Single,
            View = view
        };
        // Rely on the GridView implicit style's virtualization defaults.
        ListViewHelper.SetHeader(listView, new TextBlock { Text = "GRID VIEW HEADER MARKER" });
        ListViewHelper.SetFooter(listView, new TextBlock { Text = "GRID VIEW FOOTER MARKER" });

        var window = ShowInWindow(listView, 680, 440);
        try
        {
            Assert.True(VirtualizingPanel.GetIsVirtualizing(listView));
            Assert.Equal(VirtualizationMode.Recycling, VirtualizingPanel.GetVirtualizationMode(listView));
            Assert.True(ScrollViewer.GetCanContentScroll(listView));
            var realized = CountGeneratedContainers<WpfListViewItem>(listView);
            Assert.InRange(realized, 1, 64);
            Assert.True(ContainsText(listView, "GRID VIEW HEADER MARKER"));

            var scrollViewer = FindVisualDescendant<ScrollViewer>(listView);
            Assert.NotNull(scrollViewer);
            scrollViewer!.ScrollToEnd();
            PumpDispatcher(listView.Dispatcher, 100);
            Assert.True(ContainsText(listView, "GRID VIEW FOOTER MARKER"));
        }
        finally
        {
            window.Close();
            PumpDispatcher(Application.Current.Dispatcher, 50);
        }
    }

    private static void VerifyGroupedListViewKeepsVirtualizationEnabled()
    {
        var items = Enumerable.Range(0, 4000)
            .Select(index => new VirtualizedRow(index, $"Group {index % 200:D3}"))
            .ToArray();
        var view = new ListCollectionView(items);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(VirtualizedRow.Group)));

        var listView = new WpfListView
        {
            ItemsSource = view,
            SelectionMode = SelectionMode.Single
        };
        var groupPanelFactory = new FrameworkElementFactory(typeof(VirtualizingStackPanel));
        listView.GroupStyle.Add(new GroupStyle
        {
            Panel = new ItemsPanelTemplate(groupPanelFactory)
        });

        var window = ShowInWindow(listView, 680, 440);
        try
        {
            Assert.True(VirtualizingPanel.GetIsVirtualizing(listView));
            Assert.True(VirtualizingPanel.GetIsVirtualizingWhenGrouping(listView));
            Assert.Equal(VirtualizationMode.Recycling, VirtualizingPanel.GetVirtualizationMode(listView));
            Assert.True(ScrollViewer.GetCanContentScroll(listView),
                "Grouped ListView must retain logical scrolling with the implicit style defaults.");

            var realizedGroups = CountVisualDescendants<GroupItem>(listView);
            var realizedItems = CountVisualDescendants<WpfListViewItem>(listView);
            Assert.InRange(realizedGroups, 1, 32);
            Assert.InRange(realizedItems, 1, 64);
        }
        finally
        {
            window.Close();
            PumpDispatcher(Application.Current.Dispatcher, 50);
        }
    }

    private static void VerifyListViewTemplateBudgetAndMultiSelectState()
    {
        var single = new WpfListView
        {
            ItemsSource = new[] { "One simple row" },
            SelectionMode = SelectionMode.Single
        };
        var singleWindow = ShowInWindow(single, 500, 240);
        try
        {
            // The disabled-state storyboard keeps the checkbox visible during its exit transition.
            PumpDispatcher(single.Dispatcher, 400);
            var item = Assert.IsType<WpfListViewItem>(single.ItemContainerGenerator.ContainerFromIndex(0));
            item.ApplyTemplate();
            var multiSelectSquare = Assert.IsAssignableFrom<FrameworkElement>(
                item.Template.FindName("MultiSelectSquare", item));
            Assert.Equal(Visibility.Collapsed, multiSelectSquare.Visibility);

            var layoutRoot = Assert.IsAssignableFrom<FrameworkElement>(item.Template.FindName("LayoutRoot", item));
            Assert.True(PressHelper.GetIsEnabled(layoutRoot), "PressHelper should be attached to the item root.");
            PressHelper.SetIsEnabled(layoutRoot, false);
            Assert.False(PressHelper.GetIsEnabled(layoutRoot));
            PressHelper.SetIsEnabled(layoutRoot, true);
            Assert.True(PressHelper.GetIsEnabled(layoutRoot));

            var visualCount = CountVisualDescendants<DependencyObject>(item);
            Assert.InRange(visualCount, 1, 80);
            Assert.InRange(CountVisualDescendants<Grid>(item), 1, 2);
        }
        finally
        {
            singleWindow.Close();
            PumpDispatcher(Application.Current.Dispatcher, 50);
        }

        var multiple = new WpfListView
        {
            ItemsSource = new[] { "One simple row" },
            SelectionMode = SelectionMode.Multiple
        };
        var multipleWindow = ShowInWindow(multiple, 500, 240);
        try
        {
            var item = Assert.IsType<WpfListViewItem>(multiple.ItemContainerGenerator.ContainerFromIndex(0));
            item.ApplyTemplate();
            var multiSelectSquare = Assert.IsAssignableFrom<FrameworkElement>(
                item.Template.FindName("MultiSelectSquare", item));
            Assert.Equal(Visibility.Visible, multiSelectSquare.Visibility);
        }
        finally
        {
            multipleWindow.Close();
            PumpDispatcher(Application.Current.Dispatcher, 50);
        }
    }

    private static void VerifyScrollAnimationCanBeDisabledAndRapidWheelInputConverges()
    {
        bool originalGlobalSetting = ScrollViewerEx.IsGlobalScrollAnimationEnabled;
        var viewer = new ScrollViewerEx
        {
            Width = 300,
            Height = 180,
            IsScrollAnimationEnabled = false,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new Border { Width = 240, Height = 1400 }
        };
        var window = ShowInWindow(viewer, 360, 240);
        try
        {
            Assert.True(viewer.ScrollableHeight > 0);
            RaiseMouseWheel(viewer, -120);
            PumpDispatcher(viewer.Dispatcher, 50);

            Assert.True(viewer.VerticalOffset > 0, "Disabling animation should still apply a wheel scroll immediately.");
            Assert.False(ScrollViewerBehavior.GetIsAnimating(viewer),
                "The non-animated path must not leave the viewer in an animating state.");

            var immediateTarget = Math.Min(viewer.ScrollableHeight, viewer.VerticalOffset + 80);
            Assert.True(viewer.ChangeView(null, immediateTarget, null, disableAnimation: true));
            PumpDispatcher(viewer.Dispatcher, 50);
            Assert.Equal(immediateTarget, viewer.VerticalOffset, 1);

            viewer.IsScrollAnimationEnabled = true;
            var start = viewer.VerticalOffset;
            for (var index = 0; index < 5; index++)
            {
                RaiseMouseWheel(viewer, -120);
            }

            PumpDispatcher(viewer.Dispatcher, 20);
            Assert.True(ScrollViewerBehavior.GetIsAnimating(viewer),
                "Coalesced animated wheel input should expose its in-progress state.");

            var expectedTarget = Math.Min(viewer.ScrollableHeight, start + 600);
            // Animation completion clears the behavior flag before ScrollViewer finishes
            // propagating the final ScrollToVerticalOffset through its scroll presenter.
            // Wait for both conditions so this assertion checks the settled viewport, not
            // an intermediate offset observed in the same dispatcher turn as Completed.
            PumpDispatcherUntil(viewer.Dispatcher,
                () => !ScrollViewerBehavior.GetIsAnimating(viewer)
                    && Math.Abs(viewer.VerticalOffset - expectedTarget) <= 0.1,
                1000);

            Assert.Equal(expectedTarget, viewer.VerticalOffset, 2);
            Assert.False(ScrollViewerBehavior.GetIsAnimating(viewer),
                "A completed animation must clear the in-progress state.");

            double disableDuringAnimationStart = viewer.VerticalOffset;
            double disableDuringAnimationTarget = Math.Min(viewer.ScrollableHeight, disableDuringAnimationStart + 120);
            Assert.True(viewer.ChangeView(null, disableDuringAnimationTarget, null, disableAnimation: false),
                "An explicit animated ChangeView should start the animation synchronously.");
            Assert.True(ScrollViewerBehavior.GetIsAnimating(viewer),
                "The viewer should be animating before the local setting is disabled.");
            viewer.IsScrollAnimationEnabled = false;
            Assert.False(ScrollViewerBehavior.GetIsAnimating(viewer),
                "Disabling the local setting during an animation must finish it immediately.");
            PumpDispatcherUntil(viewer.Dispatcher,
                () => !ScrollViewerBehavior.GetIsAnimating(viewer)
                    && Math.Abs(viewer.VerticalOffset - disableDuringAnimationTarget) <= 0.1,
                1000);
            Assert.Equal(disableDuringAnimationTarget, viewer.VerticalOffset, 2);
            viewer.IsScrollAnimationEnabled = true;

            bool globalSettingBeforeGlobalChecks = ScrollViewerEx.IsGlobalScrollAnimationEnabled;
            try
            {
                ScrollViewerEx.IsGlobalScrollAnimationEnabled = true;
                double globalAnimationStart = viewer.VerticalOffset;
                RaiseMouseWheel(viewer, -120);
                PumpDispatcher(viewer.Dispatcher, 20);
                Assert.True(ScrollViewerBehavior.GetIsAnimating(viewer),
                    "The process-wide setting should permit animation when enabled.");

                double globalAnimationTarget = Math.Min(viewer.ScrollableHeight, globalAnimationStart + 120);
                PumpDispatcherUntil(viewer.Dispatcher,
                    () => !ScrollViewerBehavior.GetIsAnimating(viewer)
                        && Math.Abs(viewer.VerticalOffset - globalAnimationTarget) <= 0.1,
                    1000);
                Assert.Equal(globalAnimationTarget, viewer.VerticalOffset, 2);
                Assert.False(ScrollViewerBehavior.GetIsAnimating(viewer),
                    "The global-enabled animation should finish normally.");

                ScrollViewerEx.IsGlobalScrollAnimationEnabled = false;
                double globalDisabledStart = viewer.VerticalOffset;
                RaiseMouseWheel(viewer, -120);
                PumpDispatcher(viewer.Dispatcher, 50);
                double globalDisabledTarget = Math.Min(viewer.ScrollableHeight, globalDisabledStart + 120);
                Assert.InRange(Math.Abs(globalDisabledTarget - viewer.VerticalOffset), 0, 0.1);
                Assert.False(ScrollViewerBehavior.GetIsAnimating(viewer),
                    "The global setting should disable subsequent wheel animations.");
            }
            finally
            {
                ScrollViewerEx.IsGlobalScrollAnimationEnabled = globalSettingBeforeGlobalChecks;
            }
        }
        finally
        {
            window.Close();
            PumpDispatcher(Application.Current.Dispatcher, 50);
            ScrollViewerEx.IsGlobalScrollAnimationEnabled = originalGlobalSetting;
        }
    }

    private static void VerifyListViewRuntimePerformanceDiagnostics()
    {
        int[] itemCounts = { 1000, 5000, 10000, 50000 };
        const int measuredRounds = 3;
        const int maximumRealizedContainers = 64;

        foreach (int itemCount in itemCounts)
        {
            var items = Enumerable.Range(0, itemCount)
                .Select(index => $"Runtime performance row {index:D5}")
                .ToArray();

            // Warm both styles before collecting samples so JIT and first-use theme costs do not
            // systematically penalize the style that happens to run second.
            _ = MeasureRuntimeListView(items, useModernStyle: false);
            _ = MeasureRuntimeListView(items, useModernStyle: true);

            var baselineMeasurements = new List<RuntimeListViewMeasurement>(measuredRounds);
            var modernMeasurements = new List<RuntimeListViewMeasurement>(measuredRounds);

            for (int round = 1; round <= measuredRounds; round++)
            {
                // Alternate order to reduce systematic first/second measurement bias.
                if ((round & 1) == 1)
                {
                    baselineMeasurements.Add(MeasureRuntimeListView(items, useModernStyle: false));
                    modernMeasurements.Add(MeasureRuntimeListView(items, useModernStyle: true));
                }
                else
                {
                    modernMeasurements.Add(MeasureRuntimeListView(items, useModernStyle: true));
                    baselineMeasurements.Add(MeasureRuntimeListView(items, useModernStyle: false));
                }
            }

            WriteRuntimeMeasurements(itemCount, "WPF baseline", baselineMeasurements);
            WriteRuntimeMeasurements(itemCount, "Modern implicit style", modernMeasurements);

            Assert.All(baselineMeasurements, measurement =>
                Assert.InRange(measurement.RealizedContainers, 1, maximumRealizedContainers));
            Assert.All(modernMeasurements, measurement =>
                Assert.InRange(measurement.RealizedContainers, 1, maximumRealizedContainers));
        }
    }

    private static RuntimeListViewMeasurement MeasureRuntimeListView(string[] items, bool useModernStyle)
    {
        var listView = new WpfListView
        {
            SelectionMode = SelectionMode.Single
        };
        VirtualizingPanel.SetIsVirtualizing(listView, true);
        VirtualizingPanel.SetVirtualizationMode(listView, VirtualizationMode.Recycling);
        ScrollViewer.SetCanContentScroll(listView, true);

        if (!useModernStyle)
        {
            // A local empty style bypasses the Modern implicit style and uses WPF's theme style.
            listView.Style = new Style(typeof(WpfListView));
        }

        var window = new Window
        {
            Width = 680,
            Height = 440,
            Content = listView,
            ShowInTaskbar = false,
            WindowStyle = WindowStyle.ToolWindow,
            ShowActivated = false
        };

        try
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            using var process = Process.GetCurrentProcess();
            process.Refresh();
            long managedBefore = GC.GetTotalMemory(forceFullCollection: true);
            long workingSetBefore = process.WorkingSet64;
            long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();

            var watch = Stopwatch.StartNew();
            listView.ItemsSource = items;
            window.Show();
            WaitForInitialLayout(listView);
            watch.Stop();

            long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
            int realizedContainers = CountVisualDescendants<WpfListViewItem>(listView);
            long managedAfter = GC.GetTotalMemory(forceFullCollection: true);
            process.Refresh();
            long workingSetAfter = process.WorkingSet64;

            return new RuntimeListViewMeasurement(
                watch.Elapsed.TotalMilliseconds,
                allocatedBytes,
                managedAfter - managedBefore,
                workingSetAfter - workingSetBefore,
                realizedContainers);
        }
        finally
        {
            if (window.IsVisible)
            {
                window.Close();
                PumpDispatcher(Application.Current.Dispatcher, 50);
            }
        }
    }

    private static void WaitForInitialLayout(FrameworkElement element)
    {
        var frame = new DispatcherFrame();
        bool completed = false;
        bool timedOut = false;
        var timeout = new DispatcherTimer(DispatcherPriority.Send, element.Dispatcher)
        {
            Interval = TimeSpan.FromSeconds(10)
        };
        timeout.Tick += (_, _) =>
        {
            timedOut = true;
            timeout.Stop();
            frame.Continue = false;
        };
        timeout.Start();

        element.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            element.UpdateLayout();
            element.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                completed = true;
                timeout.Stop();
                frame.Continue = false;
            }));
        }));

        Dispatcher.PushFrame(frame);
        timeout.Stop();
        Assert.True(completed && !timedOut, "ListView did not complete its initial layout within 10 seconds.");
    }

    private static void WriteRuntimeMeasurements(
        int itemCount,
        string name,
        IReadOnlyList<RuntimeListViewMeasurement> measurements)
    {
        double[] layout = measurements.Select(measurement => measurement.ElapsedMilliseconds).ToArray();
        double[] allocated = measurements.Select(measurement => measurement.AllocatedBytes / 1024d).ToArray();
        double[] managed = measurements.Select(measurement => measurement.ManagedDeltaBytes / (1024d * 1024d)).ToArray();
        double[] workingSet = measurements.Select(measurement => measurement.WorkingSetDeltaBytes / (1024d * 1024d)).ToArray();
        double[] realized = measurements.Select(measurement => (double)measurement.RealizedContainers).ToArray();

        Console.WriteLine(
            $"[ListViewRuntimePerf] items={itemCount:N0}; {name}; rounds={measurements.Count}; "
            + $"layout P50/P95={Percentile(layout, 0.50):F2}/{Percentile(layout, 0.95):F2} ms; "
            + $"UI allocations P50/P95={Percentile(allocated, 0.50):F1}/{Percentile(allocated, 0.95):F1} KiB; "
            + $"managed delta P50/P95={Percentile(managed, 0.50):F2}/{Percentile(managed, 0.95):F2} MiB; "
            + $"working set delta P50/P95={Percentile(workingSet, 0.50):F2}/{Percentile(workingSet, 0.95):F2} MiB; "
            + $"realized containers P50/P95={Percentile(realized, 0.50):F0}/{Percentile(realized, 0.95):F0}.");

        for (int index = 0; index < measurements.Count; index++)
        {
            RuntimeListViewMeasurement measurement = measurements[index];
            Console.WriteLine(
                $"[ListViewRuntimePerf] items={itemCount:N0}; {name}; sample={index + 1}; "
                + $"layout={measurement.ElapsedMilliseconds:F2} ms; "
                + $"UI allocations={measurement.AllocatedBytes / 1024d:F1} KiB; "
                + $"managed delta={measurement.ManagedDeltaBytes / (1024d * 1024d):F2} MiB; "
                + $"working set delta={measurement.WorkingSetDeltaBytes / (1024d * 1024d):F2} MiB; "
                + $"realized containers={measurement.RealizedContainers}.");
        }
    }

    private static double Median(IEnumerable<double> values)
    {
        double[] ordered = values.OrderBy(value => value).ToArray();
        if (ordered.Length == 0)
        {
            return double.NaN;
        }

        int middle = ordered.Length / 2;
        return ordered.Length % 2 == 0
            ? (ordered[middle - 1] + ordered[middle]) / 2
            : ordered[middle];
    }

    private static double Percentile(IEnumerable<double> values, double percentile)
    {
        double[] ordered = values.OrderBy(value => value).ToArray();
        if (ordered.Length == 0)
        {
            return double.NaN;
        }

        int index = Math.Max(0, (int)Math.Ceiling(percentile * ordered.Length) - 1);
        return ordered[Math.Min(index, ordered.Length - 1)];
    }

    private sealed record RuntimeListViewMeasurement(
        double ElapsedMilliseconds,
        long AllocatedBytes,
        long ManagedDeltaBytes,
        long WorkingSetDeltaBytes,
        int RealizedContainers);

    private static void VerifyDuplicateChangeViewDoesNotRestartAnimation()
    {
        var viewer = new ScrollViewerEx
        {
            Width = 300,
            Height = 180,
            IsScrollAnimationEnabled = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new Border { Width = 240, Height = 1400 }
        };
        var window = ShowInWindow(viewer, 360, 240);
        try
        {
            double target = Math.Min(viewer.ScrollableHeight, 300);
            Assert.True(target > 0);
            Assert.True(viewer.ChangeView(null, target, null));
            Assert.True(ScrollViewerBehavior.GetIsAnimating(viewer));

            // Let the first animation advance, then repeat the same destination.
            // The duplicate request must not create a fresh 400 ms animation clock.
            PumpDispatcher(viewer.Dispatcher, 220);
            Assert.True(viewer.ChangeView(null, target, null));
            PumpDispatcherUntil(viewer.Dispatcher, () => !ScrollViewerBehavior.GetIsAnimating(viewer), 340);

            Assert.Equal(target, viewer.VerticalOffset, 2);
            Assert.False(ScrollViewerBehavior.GetIsAnimating(viewer));
        }
        finally
        {
            window.Close();
            PumpDispatcher(Application.Current.Dispatcher, 50);
        }
    }

    private static void VerifyRecyclePoolOwnerAwareLookup()
    {
        var pool = new RecyclePool();
        var ownerA = new StackPanel();
        var ownerB = new StackPanel();
        var ownedByA = new TextBlock { Text = "owner A" };
        var ownerless = new TextBlock { Text = "ownerless" };
        var ownedByB = new TextBlock { Text = "owner B" };
        ownerA.Children.Add(ownedByA);
        ownerB.Children.Add(ownedByB);

        pool.PutElement(ownedByA, "shared-key", ownerA);
        pool.PutElement(ownerless, "shared-key");
        pool.PutElement(ownedByB, "shared-key");

        // Preserve the old List.FindIndex order: first matching owner OR ownerless item.
        Assert.Same(ownedByA, pool.TryGetElement("shared-key", ownerA));
        Assert.Same(ownerless, pool.TryGetElement("shared-key", ownerA));
        Assert.Same(ownedByB, pool.TryGetElement("shared-key", ownerB));

        var fallbackOwner = new StackPanel();
        var fallbackOlder = new TextBlock { Text = "older fallback" };
        var fallbackLatest = new TextBlock { Text = "latest fallback" };
        fallbackOwner.Children.Add(fallbackOlder);
        fallbackOwner.Children.Add(fallbackLatest);
        pool.PutElement(fallbackOlder, "fallback-key", fallbackOwner);
        pool.PutElement(fallbackLatest, "fallback-key", fallbackOwner);

        // If neither owner nor ownerless entries exist, retain the previous last-item fallback.
        Assert.Same(fallbackLatest, pool.TryGetElement("fallback-key", ownerB));
    }

    private static void VerifyNavigationViewSplitVectorIndexMapping()
    {
        var providerType = typeof(NavigationView).Assembly.GetType(
            "iNKORE.UI.WPF.Modern.Controls.TopNavigationViewDataProvider", throwOnError: true)!;
        var provider = Activator.CreateInstance(providerType)!;
        var items = new ObservableCollection<object> { new(), new(), new(), new() };
        InvokeProvider(provider, "SetDataSource", items);

        Assert.Equal(4, InvokeProvider<int>(provider, "GetNavigationViewItemCountInTopNav"));
        Assert.Equal(4, InvokeProvider<int>(provider, "GetNavigationViewItemCountInPrimaryList"));
        Assert.Equal(2, InvokeProvider<int>(provider, "ConvertOriginalIndexToIndex", 2));
        InvokeProvider(provider, "MoveItemsOutOfPrimaryList", new List<int> { 1 });
        Assert.Equal(3, InvokeProvider<int>(provider, "GetNavigationViewItemCountInPrimaryList"));
        AssertProviderIndex(provider, 2, 1, "after moving original item 1 to overflow");
        // The moved item is the first entry in OverflowList, so its split-vector index is zero.
        AssertProviderIndex(provider, 1, 0, "moved item at start of overflow");

        InvokeProvider(provider, "MoveItemsToPrimaryList", new List<int> { 1 });
        Assert.Equal(4, InvokeProvider<int>(provider, "GetNavigationViewItemCountInPrimaryList"));
        for (int index = 0; index < 4; index++)
        {
            InvokeProvider(provider, "UpdateWidthForPrimaryItem", index, (index + 1) * 10d);
        }

        InvokeProvider(provider, "MoveItemsOutOfPrimaryList", new List<int> { 1, 3 });
        InvokeProvider(provider, "OverflowButtonWidth", 5d);
        Assert.Equal(55d, InvokeProvider<double>(provider, "WidthRequiredToRecoveryAllItemsToPrimary"));
        Assert.Equal(55d, InvokeProvider<double>(provider, "WidthRequiredToRecoveryAllItemsToPrimary"));
        InvokeProvider(provider, "MoveItemsToPrimaryList", new List<int> { 1 });
        Assert.Equal(35d, InvokeProvider<double>(provider, "WidthRequiredToRecoveryAllItemsToPrimary"));

        InvokeProvider(provider, "UpdateWidthForPrimaryItem", 1, 25d);
        InvokeProvider(provider, "MoveItemsOutOfPrimaryList", new List<int> { 1 });
        Assert.Equal(60d, InvokeProvider<double>(provider, "WidthRequiredToRecoveryAllItemsToPrimary"));
        InvokeProvider(provider, "InvalidWidthCache");
        Assert.Equal(0d, InvokeProvider<double>(provider, "WidthRequiredToRecoveryAllItemsToPrimary"));
        InvokeProvider(provider, "MoveItemsToPrimaryList", new List<int> { 1, 3 });

        // New raw items start in NotInitialized and are not part of the primary split vector
        // until NavigationView explicitly moves them there. Existing item positions stay at 2.
        items.Insert(0, new object());
        AssertProviderIndex(provider, 3, 2, "after inserting an uninitialized raw item at index zero");

        // Moving the inserted raw item into and out of the primary vector exercises
        // middle InsertAt/RemoveAt map updates without rebuilding the unaffected prefix.
        InvokeProvider(provider, "MoveItemsToPrimaryList", new List<int> { 0 });
        AssertProviderIndex(provider, 3, 3, "after moving the inserted item into the primary vector");
        InvokeProvider(provider, "MoveItemsOutOfPrimaryList", new List<int> { 0 });
        AssertProviderIndex(provider, 3, 2, "after moving the inserted item back to overflow");

        items.RemoveAt(0);
        AssertProviderIndex(provider, 2, 2, "after removing the uninitialized raw item");

        items.Insert(0, new NavigationViewItemHeader());
        Assert.Equal(4, InvokeProvider<int>(provider, "GetNavigationViewItemCountInTopNav"));
        items.Insert(1, new NavigationViewItemSeparator());
        Assert.Equal(4, InvokeProvider<int>(provider, "GetNavigationViewItemCountInTopNav"));
        items.Add(null);
        Assert.Equal(5, InvokeProvider<int>(provider, "GetNavigationViewItemCountInTopNav"));
        items[2] = new NavigationViewItemHeader();
        Assert.Equal(4, InvokeProvider<int>(provider, "GetNavigationViewItemCountInTopNav"));

        items.Clear();
        Assert.Equal(0, InvokeProvider<int>(provider, "GetNavigationViewItemCountInPrimaryList"));
        Assert.Equal(0, InvokeProvider<int>(provider, "GetPrimaryListSize"));
        Assert.Equal(0, InvokeProvider<int>(provider, "GetNavigationViewItemCountInTopNav"));
        Assert.Equal(-1, InvokeProvider<int>(provider, "ConvertOriginalIndexToIndex", 0));

        InvokeProvider(provider, "SetDataSource", new ObservableCollection<object> { new object() });
        Assert.Equal(1, InvokeProvider<int>(provider, "GetPrimaryListSize"));
        Assert.Equal(1, InvokeProvider<int>(provider, "GetNavigationViewItemCountInTopNav"));
        Assert.Equal(0, InvokeProvider<int>(provider, "ConvertOriginalIndexToIndex", 0));
    }

    private static void VerifyNavigationViewLeftMenuVirtualizationPolicy()
    {
        var navigationView = new NavigationView
        {
            PaneDisplayMode = NavigationViewPaneDisplayMode.Left
        };

        for (var index = 0; index < 80; index++)
        {
            navigationView.MenuItems.Add(new NavigationViewItem { Content = $"Menu item {index + 1}" });
            navigationView.FooterMenuItems.Add(new NavigationViewItem { Content = $"Footer item {index + 1}" });
        }

        var window = ShowInWindow(navigationView, 680, 480);
        try
        {
            AssertNavigationViewVirtualizationState(navigationView, shouldVirtualizeLeftMenu: true);

            navigationView.PaneDisplayMode = NavigationViewPaneDisplayMode.LeftCompact;
            PumpDispatcher(navigationView.Dispatcher, 50);
            AssertNavigationViewVirtualizationState(navigationView, shouldVirtualizeLeftMenu: true);

            navigationView.PaneDisplayMode = NavigationViewPaneDisplayMode.Top;
            PumpDispatcher(navigationView.Dispatcher, 50);
            AssertNavigationViewVirtualizationState(navigationView, shouldVirtualizeLeftMenu: false);

            navigationView.PaneDisplayMode = NavigationViewPaneDisplayMode.LeftMinimal;
            PumpDispatcher(navigationView.Dispatcher, 50);
            AssertNavigationViewVirtualizationState(navigationView, shouldVirtualizeLeftMenu: false);

            navigationView.PaneDisplayMode = NavigationViewPaneDisplayMode.Auto;
            PumpDispatcher(navigationView.Dispatcher, 50);
            AssertNavigationViewVirtualizationState(navigationView, shouldVirtualizeLeftMenu: false);

            navigationView.PaneDisplayMode = NavigationViewPaneDisplayMode.Left;
            PumpDispatcher(navigationView.Dispatcher, 50);
            AssertNavigationViewVirtualizationState(navigationView, shouldVirtualizeLeftMenu: true);
        }
        finally
        {
            window.Close();
            PumpDispatcher(Application.Current.Dispatcher, 50);
        }
    }

    private static void AssertNavigationViewVirtualizationState(
        NavigationView navigationView,
        bool shouldVirtualizeLeftMenu)
    {
        var leftMenuField = typeof(NavigationView).GetField(
            "m_leftNavRepeater",
            BindingFlags.Instance | BindingFlags.NonPublic);
        var leftMenuRepeater = Assert.IsAssignableFrom<ItemsRepeater>(leftMenuField?.GetValue(navigationView));
        var leftMenuLayout = Assert.IsAssignableFrom<StackLayout>(leftMenuRepeater.Layout);
        Assert.Equal(!shouldVirtualizeLeftMenu, leftMenuLayout.DisableVirtualization);

        foreach (var fieldName in new[]
        {
            "m_leftNavFooterMenuRepeater",
            "m_topNavRepeater",
            "m_topNavRepeaterOverflowView",
            "m_topNavFooterMenuRepeater"
        })
        {
            var field = typeof(NavigationView).GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            if (field?.GetValue(navigationView) is ItemsRepeater repeater &&
                repeater.Layout is StackLayout layout)
            {
                Assert.True(layout.DisableVirtualization, $"{fieldName} must remain non-virtualized.");
            }
        }
    }

    private static void VerifyNavigationViewBulkInitialization()
    {
        const int itemCount = 10000;
        var providerType = typeof(NavigationView).Assembly.GetType(
            "iNKORE.UI.WPF.Modern.Controls.TopNavigationViewDataProvider", throwOnError: true)!;
        var provider = Activator.CreateInstance(providerType)!;
        var items = new ObservableCollection<object>(
            Enumerable.Range(0, itemCount).Select(_ => new object()));

        var stopwatch = Stopwatch.StartNew();
        InvokeProvider(provider, "SetDataSource", items);
        stopwatch.Stop();

        Assert.Equal(itemCount, InvokeProvider<int>(provider, "GetPrimaryListSize"));
        Assert.Equal(itemCount, InvokeProvider<int>(provider, "GetNavigationViewItemCountInTopNav"));
        AssertProviderIndex(provider, 0, 0, "after bulk initialization at first item");
        AssertProviderIndex(provider, itemCount / 2, itemCount / 2, "after bulk initialization at middle item");
        AssertProviderIndex(provider, itemCount - 1, itemCount - 1, "after bulk initialization at last item");

        InvokeProvider(provider, "MoveItemsOutOfPrimaryList", new List<int> { 0, itemCount / 2 - 1, itemCount - 1 });
        AssertProviderIndex(provider, 0, 0, "after moving first item to overflow");
        AssertProviderIndex(provider, itemCount / 2 - 1, 1, "after moving middle item to overflow");
        AssertProviderIndex(provider, itemCount - 1, 2, "after moving last item to overflow");
        AssertProviderIndex(provider, itemCount / 2, itemCount / 2 - 2, "after bulk initialization and split moves");

        Console.WriteLine($"NavigationView split-vector initialization ({itemCount:N0} items): {stopwatch.Elapsed.TotalMilliseconds:N2} ms.");
    }

    private static void AssertProviderIndex(object provider, int originalIndex, int expected, string checkpoint)
    {
        int actual = InvokeProvider<int>(provider, "ConvertOriginalIndexToIndex", originalIndex);
        Assert.True(actual == expected,
            $"NavigationView split-vector mapping failed {checkpoint}: original index {originalIndex}, expected {expected}, actual {actual}.");
    }

    private static void InvokeProvider(object provider, string methodName, params object?[] arguments)
    {
        var method = provider.GetType().GetMethods(
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic)
            .SingleOrDefault(candidate =>
                candidate.Name == methodName &&
                candidate.GetParameters().Length == arguments.Length);
        Assert.NotNull(method);
        method!.Invoke(provider, arguments);
    }

    private static T InvokeProvider<T>(object provider, string methodName, params object?[] arguments)
    {
        var method = provider.GetType().GetMethods(
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic)
            .SingleOrDefault(candidate =>
                candidate.Name == methodName &&
                candidate.GetParameters().Length == arguments.Length);
        Assert.NotNull(method);
        return (T)method!.Invoke(provider, arguments)!;
    }

    private static void VerifyItemsRepeaterScrollHostAnchorCandidateIndex()
    {
        var host = new ItemsRepeaterScrollHost
        {
            HorizontalAnchorRatio = 0.5,
            ScrollViewer = new ScrollViewer()
        };

        var surface = typeof(ItemsRepeaterScrollHost).GetInterfaces()
            .Single(type => type.Name == "IRepeaterScrollingSurface");
        var register = surface.GetMethod("RegisterAnchorCandidate")!;
        var unregister = surface.GetMethod("UnregisterAnchorCandidate")!;

        var first = new Border();
        var second = new Border();
        register.Invoke(host, new object[] { first });
        register.Invoke(host, new object[] { second });

        var candidates = typeof(ItemsRepeaterScrollHost)
            .GetField("m_candidates", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(host)!;
        var candidateNodes = typeof(ItemsRepeaterScrollHost)
            .GetField("m_candidateNodes", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(host)!;
        int CandidateCount(object collection) =>
            (int)collection.GetType().GetProperty("Count")!.GetValue(collection)!;

        Assert.Equal(2, CandidateCount(candidates));
        Assert.Equal(2, CandidateCount(candidateNodes));

        unregister.Invoke(host, new object[] { first });
        Assert.Equal(1, CandidateCount(candidates));
        Assert.Equal(1, CandidateCount(candidateNodes));

        // Re-registering after removal must create a fresh node and preserve list order.
        register.Invoke(host, new object[] { first });
        Assert.Equal(2, CandidateCount(candidates));
        Assert.Equal(2, CandidateCount(candidateNodes));

        unregister.Invoke(host, new object[] { second });
        unregister.Invoke(host, new object[] { first });
        Assert.Equal(0, CandidateCount(candidates));
        Assert.Equal(0, CandidateCount(candidateNodes));
    }

    private static void VerifyItemsRepeaterRealizedIndexCache()
    {
        var items = new ObservableCollection<UIElement>(
            Enumerable.Range(0, 100)
                .Select(index => (UIElement)new TextBlock { Text = $"Repeater item {index}" }));
        var repeater = new ItemsRepeater
        {
            ItemsSource = items,
            Layout = new StackLayout()
        };
        var window = ShowInWindow(repeater, 420, 320);

        try
        {
            UIElement realized = repeater.GetOrCreateElement(5);
            Assert.Same(realized, repeater.TryGetElement(5));

            // Probe just beyond the source. Repeated misses should be cached rather
            // than rescanning every realized child on each NavigationView overflow probe.
            const int appendedIndex = 100;
            Assert.Null(repeater.TryGetElement(appendedIndex));
            var viewManager = typeof(ItemsRepeater)
                .GetProperty("ViewManager", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(repeater)!;
            var nonRealizedIndices = (HashSet<int>)viewManager.GetType()
                .GetField("m_nonRealizedIndices", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(viewManager)!;
            Assert.Contains(appendedIndex, nonRealizedIndices);
            Assert.Null(repeater.TryGetElement(appendedIndex));
            Assert.Contains(appendedIndex, nonRealizedIndices);

            items.Add(new TextBlock { Text = "Appended after cached miss" });
            UIElement appendedElement = repeater.GetOrCreateElement(appendedIndex);
            Assert.Same(appendedElement, repeater.TryGetElement(appendedIndex));
            Assert.DoesNotContain(appendedIndex, nonRealizedIndices);

            items.Insert(0, new TextBlock { Text = "Inserted at the beginning" });
            Assert.Same(appendedElement, repeater.TryGetElement(appendedIndex + 1));
            Assert.Same(realized, repeater.TryGetElement(6));
            Assert.Equal(6, repeater.GetElementIndex(realized));

            // Moving a realized item recycles the moved container, but adjacent
            // realized items must retain their identity with correctly remapped indices.
            UIElement shiftedElement = repeater.GetOrCreateElement(7);
            items.Move(6, 8);
            Assert.Same(shiftedElement, repeater.TryGetElement(6));
            Assert.Equal(6, repeater.GetElementIndex(shiftedElement));
            Assert.Equal(-1, repeater.GetElementIndex(realized));
            Assert.Same(appendedElement, repeater.TryGetElement(appendedIndex + 1));

            items.Move(8, 6);
            Assert.Same(shiftedElement, repeater.TryGetElement(7));
            Assert.Equal(7, repeater.GetElementIndex(shiftedElement));

            items.RemoveAt(0);
            Assert.Same(shiftedElement, repeater.TryGetElement(6));
            Assert.Equal(6, repeater.GetElementIndex(shiftedElement));
            Assert.Same(appendedElement, repeater.TryGetElement(appendedIndex));

            items.Clear();
            Assert.Null(repeater.TryGetElement(5));
        }
        finally
        {
            window.Close();
            PumpDispatcher(Application.Current.Dispatcher, 50);
        }
    }

    private static void VerifyDataGridRowAndColumnVirtualization()
    {
        const int rowCount = 4000;
        const int columnCount = 32;
        var items = Enumerable.Range(0, rowCount)
            .Select(index => new DataGridRowData(index, $"Data row {index:D5}"))
            .ToArray();

        var grid = new DataGrid
        {
            ItemsSource = items,
            AutoGenerateColumns = false,
            EnableRowVirtualization = true,
            EnableColumnVirtualization = true,
            CanUserAddRows = false,
            CanUserDeleteRows = false,
            SelectionMode = DataGridSelectionMode.Single,
            SelectionUnit = DataGridSelectionUnit.FullRow,
            HeadersVisibility = DataGridHeadersVisibility.All
        };

        for (var column = 0; column < columnCount; column++)
        {
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = $"Column {column:D2}",
                Binding = new Binding(nameof(DataGridRowData.Value)),
                Width = new DataGridLength(180)
            });
        }

        var window = ShowInWindow(grid, 760, 460);
        try
        {
            Assert.True(VirtualizingPanel.GetIsVirtualizing(grid));
            Assert.Equal(VirtualizationMode.Recycling, VirtualizingPanel.GetVirtualizationMode(grid));
            var realizedRows = CountGeneratedContainers<DataGridRow>(grid);
            Assert.InRange(realizedRows, 1, 64);

            var firstRow = grid.ItemContainerGenerator.ContainerFromIndex(0) as DataGridRow;
            Assert.NotNull(firstRow);
            var initialCells = CountVisualDescendants<DataGridCell>(firstRow!);
            Assert.InRange(initialCells, 1, columnCount / 2);

            var firstCell = Assert.IsAssignableFrom<DataGridCell>(FindVisualDescendant<DataGridCell>(firstRow!));
            var cellPresenter = Assert.IsAssignableFrom<DataGridCellPresenter>(FindVisualDescendant<DataGridCellPresenter>(firstCell));
            Assert.Equal(1, CountVisualDescendants<DataGridCellPresenter>(firstCell));
            Assert.True(CountVisualDescendants<Rectangle>(firstCell) == 0,
                "Cell selection and focus decorations should be drawn by the presenter, not allocated as visual elements.");
            Assert.False(cellPresenter.IsCurrencyVisualVisible, "An unselected cell should not draw the selection currency visual.");

            grid.SelectedItem = items[0];
            grid.CurrentCell = new DataGridCellInfo(items[0], grid.Columns[0]);
            grid.UpdateLayout();
            Assert.True(firstRow!.IsSelected, "Selecting a row must update its selection state.");
            Assert.True(cellPresenter.IsCurrencyVisualVisible, "The selected cell should expose its selection visual.");
            Assert.Equal(initialCells, CountVisualDescendants<DataGridCell>(firstRow));

            Keyboard.Focus(firstCell);
            PumpDispatcher(grid.Dispatcher, 50);
            Assert.Equal(firstCell.IsKeyboardFocusWithin, cellPresenter.IsFocusVisualVisible);

            grid.ScrollIntoView(items[0], grid.Columns[columnCount - 1]);
            PumpDispatcher(grid.Dispatcher, 100);
            var scrolledCells = CountVisualDescendants<DataGridCell>(firstRow);
            Assert.InRange(scrolledCells, 1, columnCount / 2);
            Assert.True(grid.EnableRowVirtualization);
            Assert.True(grid.EnableColumnVirtualization);
        }
        finally
        {
            window.Close();
            PumpDispatcher(Application.Current.Dispatcher, 50);
        }
    }

    private static Window ShowInWindow(FrameworkElement content, double width, double height)
    {
        var window = new Window
        {
            Width = width,
            Height = height,
            Content = content,
            ShowInTaskbar = false,
            WindowStyle = WindowStyle.ToolWindow,
            ShowActivated = false
        };

        window.Show();
        PumpDispatcher(window.Dispatcher, 150);
        content.UpdateLayout();
        return window;
    }

    private static void RaiseMouseWheel(ScrollViewerEx viewer, int delta)
    {
        var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta)
        {
            RoutedEvent = Mouse.MouseWheelEvent
        };
        viewer.RaiseEvent(args);
    }

    private static void PumpDispatcher(Dispatcher dispatcher, int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(milliseconds)
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static void PumpDispatcherUntil(Dispatcher dispatcher, Func<bool> condition, int timeoutMilliseconds)
    {
        var frame = new DispatcherFrame();
        var elapsedMilliseconds = 0;
        var timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(10)
        };
        timer.Tick += (_, _) =>
        {
            if (condition() || elapsedMilliseconds >= timeoutMilliseconds)
            {
                timer.Stop();
                frame.Continue = false;
                return;
            }

            elapsedMilliseconds += 10;
        };

        timer.Start();
        Dispatcher.PushFrame(frame);
        timer.Stop();
        Assert.True(condition(), $"Dispatcher condition was not met within {timeoutMilliseconds} ms.");
    }

    private static int CountGeneratedContainers<TContainer>(ItemsControl itemsControl)
        where TContainer : DependencyObject
    {
        // ContainerFromIndex in a full Items.Count loop makes this diagnostic O(total items).
        // The visual tree contains only realized containers when virtualization is active.
        return CountVisualDescendants<TContainer>(itemsControl);
    }

    private static int CountVisualDescendants<TElement>(DependencyObject root)
        where TElement : DependencyObject
    {
        var count = root is TElement ? 1 : 0;
        if (root is not Visual && root is not System.Windows.Media.Media3D.Visual3D)
        {
            return count;
        }

        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            count += CountVisualDescendants<TElement>(VisualTreeHelper.GetChild(root, index));
        }

        return count;
    }

    private static TElement? FindVisualDescendant<TElement>(DependencyObject root)
        where TElement : DependencyObject
    {
        if (root is not Visual && root is not System.Windows.Media.Media3D.Visual3D)
        {
            return null;
        }

        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is TElement match)
            {
                return match;
            }

            var descendant = FindVisualDescendant<TElement>(child);
            if (descendant is not null)
            {
                return descendant;
            }
        }

        return null;
    }

    private static bool ContainsText(DependencyObject root, string expected)
    {
        if (root is TextBlock textBlock && string.Equals(textBlock.Text, expected, StringComparison.Ordinal))
        {
            return true;
        }

        if (root is not Visual && root is not System.Windows.Media.Media3D.Visual3D)
        {
            return false;
        }

        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            if (ContainsText(VisualTreeHelper.GetChild(root, index), expected))
            {
                return true;
            }
        }

        return false;
    }

    private sealed class FixedSizeElement : FrameworkElement
    {
        private readonly Size m_desiredSize;

        public FixedSizeElement(double width, double height)
        {
            m_desiredSize = new Size(width, height);
        }

        protected override Size MeasureOverride(Size availableSize) => m_desiredSize;
    }

    private sealed record VirtualizedRow(int Index, string Group)
    {
        public override string ToString() => $"Item {Index:D5} in {Group}";
    }

    private sealed record DataGridRowData(int Index, string Value);

    private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetExportedTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return exception.Types.Where(type => type is not null).Cast<Type>();
        }
    }

    private static void TryCreateAndLayout(Type type, ICollection<string> failures, ISet<Type> tested)
    {
        if (!tested.Add(type))
        {
            return;
        }

        try
        {
            if (Activator.CreateInstance(type) is not FrameworkElement element)
            {
                failures.Add($"{type.FullName}: public parameterless construction did not return a FrameworkElement.");
                return;
            }

            if (element is Control control)
            {
                control.ApplyTemplate();
            }

            element.Measure(new Size(640, 480));
            element.Arrange(new Rect(0, 0, 640, 480));
            element.UpdateLayout();
        }
        catch (Exception exception)
        {
            failures.Add($"{type.FullName}: {exception.GetBaseException().GetType().Name}: {exception.GetBaseException().Message}");
        }
    }

    private static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
