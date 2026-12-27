using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using iNKORE.UI.WPF.Modern.Controls;
using iNKORE.UI.WPF.Modern.Controls.Primitives;

namespace NavigationViewVirtualizationExperiment;

public partial class MainWindow : Window
{
    private static readonly (int Groups, int Children)[] Workloads =
    {
        (24, 20),
        (80, 30)
    };

    private static readonly (NavigationViewPaneDisplayMode PaneMode, string RepeaterName)[] Scenarios =
    {
        (NavigationViewPaneDisplayMode.Left, "MenuItemsHost"),
        (NavigationViewPaneDisplayMode.Left, "FooterMenuItemsHost"),
        (NavigationViewPaneDisplayMode.LeftCompact, "MenuItemsHost"),
        (NavigationViewPaneDisplayMode.LeftCompact, "FooterMenuItemsHost"),
        (NavigationViewPaneDisplayMode.LeftMinimal, "MenuItemsHost"),
        (NavigationViewPaneDisplayMode.LeftMinimal, "FooterMenuItemsHost"),
        (NavigationViewPaneDisplayMode.Top, "TopNavMenuItemsHost"),
        (NavigationViewPaneDisplayMode.Top, "TopNavMenuItemsOverflowHost"),
        (NavigationViewPaneDisplayMode.Top, "TopFooterMenuItemsHost")
    };

    private const int MeasuredIterations = 3;
    private readonly List<ExperimentSample> _samples = new();

    public MainWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            foreach (var scenario in Scenarios)
            {
                foreach (var workload in Workloads)
                {
                    for (var iteration = 0; iteration < MeasuredIterations; iteration++)
                    {
                        var modes = iteration % 2 == 0 ? new[] { false, true } : new[] { true, false };
                        foreach (var virtualizationEnabled in modes)
                        {
                            StatusText.Text = $"Pane={scenario.PaneMode}, host={scenario.RepeaterName}, " +
                                              $"groups={workload.Groups}, children={workload.Children}, " +
                                              $"virtualization={(virtualizationEnabled ? "on" : "off")}, " +
                                              $"sample={iteration + 1}/{MeasuredIterations}";
                            await Dispatcher.Yield(DispatcherPriority.Background);
                            _samples.Add(await RunSampleAsync(workload.Groups, workload.Children,
                                scenario.PaneMode, scenario.RepeaterName, virtualizationEnabled, iteration));
                        }
                    }
                }
            }

            var report = new ExperimentReport
            {
                GeneratedAtUtc = DateTime.UtcNow,
                Runtime = Environment.Version.ToString(),
                Os = Environment.OSVersion.ToString(),
                Workloads = Workloads.Select(x => new WorkloadSummary
                {
                    Groups = x.Groups,
                    ChildrenPerGroup = x.Children,
                    Samples = _samples.Where(s => s.GroupCount == x.Groups && s.ChildrenPerGroup == x.Children).ToArray()
                }).ToArray()
            };

            var outputDirectory = Path.Combine(AppContext.BaseDirectory, "artifacts");
            Directory.CreateDirectory(outputDirectory);
            var outputPath = Path.Combine(outputDirectory, "navigationview-virtualization-experiment.json");
            await File.WriteAllTextAsync(outputPath, JsonSerializer.Serialize(report, new JsonSerializerOptions
            {
                WriteIndented = true
            }));

            StatusText.Text = $"Completed {_samples.Count} samples. Results: {outputPath}";
            Console.WriteLine($"NAVIGATIONVIEW_EXPERIMENT_RESULT={outputPath}");
            Console.WriteLine(JsonSerializer.Serialize(report));
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            Environment.ExitCode = 1;
        }
        finally
        {
            Close();
            Application.Current.Shutdown();
        }
    }

    private async Task<ExperimentSample> RunSampleAsync(
        int groupCount,
        int childrenPerGroup,
        NavigationViewPaneDisplayMode paneMode,
        string targetRepeaterName,
        bool virtualizationEnabled,
        int iteration)
    {
        var navigationView = new NavigationView
        {
            IsPaneOpen = true,
            PaneDisplayMode = paneMode,
            Width = 360,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Stretch,
            Content = new Grid()
        };

        var groups = new List<NavigationViewItem>();
        for (var groupIndex = 0; groupIndex < groupCount; groupIndex++)
        {
            var group = new NavigationViewItem { Content = $"Group {groupIndex + 1}" };
            for (var childIndex = 0; childIndex < childrenPerGroup; childIndex++)
            {
                if (childIndex == 0)
                {
                    var nested = new NavigationViewItem { Content = $"Group {groupIndex + 1} / Nested" };
                    for (var leafIndex = 0; leafIndex < 5; leafIndex++)
                        nested.MenuItems.Add(new NavigationViewItem { Content = $"Nested item {leafIndex + 1}" });
                    group.MenuItems.Add(nested);
                }
                else
                {
                    group.MenuItems.Add(new NavigationViewItem
                    {
                        Content = $"Group {groupIndex + 1} / Item {childIndex + 1}"
                    });
                }
            }

            groups.Add(group);
            navigationView.MenuItems.Add(group);
        }

        // Populate the footer independently so FooterMenuItemsHost and TopFooterMenuItemsHost
        // are measured with real data rather than an empty template repeater.
        for (var footerIndex = 0; footerIndex < groupCount; footerIndex++)
        {
            navigationView.FooterMenuItems.Add(new NavigationViewItem
            {
                Content = $"Footer item {footerIndex + 1}"
            });
        }

        Content = navigationView;
        var sample = new ExperimentSample
        {
            GroupCount = groupCount,
            ChildrenPerGroup = childrenPerGroup,
            PaneMode = paneMode.ToString(),
            TargetRepeaterName = targetRepeaterName,
            VirtualizationEnabled = virtualizationEnabled,
            Iteration = iteration + 1,
            TotalDataItems = groupCount * (childrenPerGroup + 5)
        };

        var total = Stopwatch.StartNew();
        await WaitForFramesAsync(3);
        sample.TargetRepeaterCount = ApplyVirtualizationMode(navigationView, targetRepeaterName, virtualizationEnabled);
        if (sample.TargetRepeaterCount != 1)
            throw new InvalidOperationException($"Expected exactly one target repeater '{targetRepeaterName}' in {paneMode}, found {sample.TargetRepeaterCount}.");
        sample.TargetRepeaterItemCount = GetRepeaterItemCount(navigationView, targetRepeaterName);
        if (sample.TargetRepeaterItemCount == 0)
            throw new InvalidOperationException($"Target repeater '{targetRepeaterName}' has no items in {paneMode}; this scenario would not measure virtualization.");
        await WaitForFramesAsync(2);
        sample.InitialRealizedNavigationItems = CountVisualDescendants<NavigationViewItem>(navigationView);

        var targetGroup = groups[0];
        var expansion = Stopwatch.StartNew();
        targetGroup.IsExpanded = true;
        await WaitForFramesAsync(3);
        sample.TargetRepeaterCount = Math.Max(sample.TargetRepeaterCount, ApplyVirtualizationMode(navigationView, targetRepeaterName, virtualizationEnabled));
        sample.FirstExpansionToThirdFrameMs = expansion.Elapsed.TotalMilliseconds;
        sample.RealizedAfterExpansion = CountVisualDescendants<NavigationViewItem>(navigationView);

        var nestedGroup = targetGroup.MenuItems.OfType<NavigationViewItem>().FirstOrDefault();
        if (nestedGroup != null)
        {
            // The nested item may have been generated by the parent repeater only shortly
            // before this point. Ensure its own template/repeater exists before exercising
            // expansion; otherwise the test would measure a pre-template property change.
            nestedGroup.ApplyTemplate();
            nestedGroup.UpdateLayout();
            await WaitForFramesAsync(3);
            sample.NestedGroupLoaded = nestedGroup.IsLoaded;
            sample.NestedRepeaterFound = FindVisualDescendants<ItemsRepeater>(nestedGroup).Any();
            sample.NestedChildrenBeforeExpansion = CountVisualDescendants<NavigationViewItem>(nestedGroup);

            nestedGroup.IsExpanded = true;
            await WaitForFramesAsync(8);
            sample.NestedChildrenAfterExpansion = CountVisualDescendants<NavigationViewItem>(nestedGroup);
            sample.NestedExpansionRealized = nestedGroup.IsExpanded &&
                sample.NestedChildrenAfterExpansion > sample.NestedChildrenBeforeExpansion;
        }

        var firstLeaf = targetGroup.MenuItems.OfType<NavigationViewItem>()
            .SelectMany(item => item.MenuItems.OfType<NavigationViewItem>())
            .SelectMany(item => item.MenuItems.OfType<NavigationViewItem>().Prepend(item))
            .FirstOrDefault();
        if (firstLeaf != null)
        {
            sample.KeyboardFocusSucceeded = firstLeaf.Focus() && ReferenceEquals(Keyboard.FocusedElement, firstLeaf);
            navigationView.SelectedItem = firstLeaf;
            sample.SelectionSucceeded = ReferenceEquals(navigationView.SelectedItem, firstLeaf);

            var navigationPeer = UIElementAutomationPeer.CreatePeerForElement(navigationView);
            var itemPeer = UIElementAutomationPeer.CreatePeerForElement(firstLeaf);
            sample.AutomationPeersCreated = navigationPeer != null && itemPeer != null;
            sample.AutomationChildCount = navigationPeer?.GetChildren()?.Count ?? 0;
        }

        var scrollViewer = FindVisualDescendants<ScrollViewer>(navigationView)
            .FirstOrDefault(viewer => viewer.Name == "MenuItemsScrollViewer");
        if (scrollViewer != null)
        {
            scrollViewer.ScrollToEnd();
            await WaitForFramesAsync(3);
            sample.RealizedAfterScroll = CountVisualDescendants<NavigationViewItem>(navigationView);
            sample.ScrollViewerFound = true;
        }

        // Exercise the compact/closed-pane expansion path used by NavigationView flyouts.
        navigationView.PaneDisplayMode = NavigationViewPaneDisplayMode.LeftCompact;
        navigationView.IsPaneOpen = false;
        targetGroup.IsExpanded = false;
        await WaitForFramesAsync(2);
        targetGroup.IsExpanded = true;
        await WaitForFramesAsync(3);
        sample.ClosedPaneExpansionSucceeded = targetGroup.IsExpanded;

        sample.FinalRealizedNavigationItems = CountVisualDescendants<NavigationViewItem>(navigationView);
        sample.TotalElapsedMs = total.Elapsed.TotalMilliseconds;
        ApplyVirtualizationMode(navigationView, targetRepeaterName, virtualizationEnabled);
        Content = new Grid();
        await WaitForFramesAsync(1);
        return sample;
    }

    private static ItemsRepeater? GetTargetRepeater(NavigationView navigationView, string targetName)
    {
        // The Top overflow repeater lives inside a Flyout Popup and is not a visual
        // descendant of NavigationView. Resolve template parts by their owning fields
        // so disconnected popup content is included in this test matrix.
        var fieldName = targetName switch
        {
            "MenuItemsHost" => "m_leftNavRepeater",
            "FooterMenuItemsHost" => "m_leftNavFooterMenuRepeater",
            "TopNavMenuItemsHost" => "m_topNavRepeater",
            "TopNavMenuItemsOverflowHost" => "m_topNavRepeaterOverflowView",
            "TopFooterMenuItemsHost" => "m_topNavFooterMenuRepeater",
            _ => throw new ArgumentOutOfRangeException(nameof(targetName), targetName, "Unknown NavigationView template repeater.")
        };

        return typeof(NavigationView)
            .GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic)
            ?.GetValue(navigationView) as ItemsRepeater;
    }

    private static int ApplyVirtualizationMode(NavigationView navigationView, string targetName, bool enabled)
    {
        var repeater = GetTargetRepeater(navigationView, targetName);
        if (repeater?.Layout is not StackLayout layout)
            return 0;

        layout.DisableVirtualization = !enabled;
        return 1;
    }

    private static int GetRepeaterItemCount(NavigationView navigationView, string targetName) =>
        GetTargetRepeater(navigationView, targetName)?.ItemsSourceView?.Count ?? 0;

    private static int CountVisualDescendants<T>(DependencyObject root) where T : DependencyObject =>
        FindVisualDescendants<T>(root).Count();

    private static IEnumerable<T> FindVisualDescendants<T>(DependencyObject root) where T : DependencyObject
    {
        int count;
        try { count = VisualTreeHelper.GetChildrenCount(root); }
        catch { yield break; }

        for (var index = 0; index < count; index++)
        {
            DependencyObject child;
            try { child = VisualTreeHelper.GetChild(root, index); }
            catch { continue; }

            if (child is T match)
                yield return match;

            foreach (var descendant in FindVisualDescendants<T>(child))
                yield return descendant;
        }
    }

    private static async Task WaitForFramesAsync(int frameCount)
    {
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var observed = 0;
        EventHandler handler = null!;
        handler = (_, _) =>
        {
            if (++observed < frameCount)
                return;

            CompositionTarget.Rendering -= handler;
            completion.TrySetResult(true);
        };
        CompositionTarget.Rendering += handler;
        var finished = await Task.WhenAny(completion.Task, Task.Delay(TimeSpan.FromSeconds(10)));
        if (finished != completion.Task)
        {
            CompositionTarget.Rendering -= handler;
            throw new TimeoutException($"Only {observed} of {frameCount} composition frames arrived within 10 seconds.");
        }
        await completion.Task;
    }

    private sealed class ExperimentReport
    {
        public DateTime GeneratedAtUtc { get; init; }
        public string Runtime { get; init; } = string.Empty;
        public string Os { get; init; } = string.Empty;
        public WorkloadSummary[] Workloads { get; init; } = Array.Empty<WorkloadSummary>();
    }

    private sealed class WorkloadSummary
    {
        public int Groups { get; init; }
        public int ChildrenPerGroup { get; init; }
        public ExperimentSample[] Samples { get; init; } = Array.Empty<ExperimentSample>();
    }

    private sealed class ExperimentSample
    {
        public int GroupCount { get; init; }
        public int ChildrenPerGroup { get; init; }
        public string PaneMode { get; init; } = string.Empty;
        public string TargetRepeaterName { get; init; } = string.Empty;
        public bool VirtualizationEnabled { get; init; }
        public int Iteration { get; init; }
        public int TotalDataItems { get; init; }
        public double FirstExpansionToThirdFrameMs { get; set; }
        public double TotalElapsedMs { get; set; }
        public int InitialRealizedNavigationItems { get; set; }
        public int RealizedAfterExpansion { get; set; }
        public int FinalRealizedNavigationItems { get; set; }
        public int InitialStackLayoutCount { get; set; }
        public int RealizedAfterScroll { get; set; }
        public int TargetRepeaterCount { get; set; }
        public int TargetRepeaterItemCount { get; set; }
        public int AutomationChildCount { get; set; }
        public bool KeyboardFocusSucceeded { get; set; }
        public bool SelectionSucceeded { get; set; }
        public bool AutomationPeersCreated { get; set; }
        public bool NestedGroupLoaded { get; set; }
        public bool NestedRepeaterFound { get; set; }
        public int NestedChildrenBeforeExpansion { get; set; }
        public int NestedChildrenAfterExpansion { get; set; }
        public bool NestedExpansionRealized { get; set; }
        public bool ScrollViewerFound { get; set; }
        public bool ClosedPaneExpansionSucceeded { get; set; }
    }
}