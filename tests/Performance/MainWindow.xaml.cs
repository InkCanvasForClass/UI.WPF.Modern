using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using iNKORE.UI.WPF.Modern;
using iNKORE.UI.WPF.Modern.Controls;
using iNKORE.UI.WPF.Modern.Controls.Primitives;
using iNKORE.UI.WPF.Modern.Controls.Helpers;
using iNKORE.UI.WPF.Modern.Helpers.Styles;

namespace ListViewPerformance;

public partial class MainWindow : Window
{
    private const int WheelSamplesPerRound = 3;
    private bool _isRunning;

    public MainWindow()
    {
        InitializeComponent();
    }

    private async void RunWindowComparison_Click(object sender, RoutedEventArgs e)
    {
        if (_isRunning)
        {
            return;
        }

        _isRunning = true;
        SetOperationButtonsEnabled(false);

        try
        {
            var backdrops = new[]
            {
                BackdropType.None,
                BackdropType.Mica,
                BackdropType.Tabbed,
                BackdropType.Acrylic,
                BackdropType.Acrylic10,
                BackdropType.Acrylic11
            };

            var report = new StringBuilder();
            report.AppendLine("Window startup and backdrop switching");
            report.AppendLine("Startup measures Window construction through Loaded + ApplicationIdle after first layout.");
            report.AppendLine("Unsupported backdrop types are skipped on this Windows version.");
            report.AppendLine();

            StatusText.Text = "Measuring plain WPF window startup...";
            await Task.Yield();
            await MeasureWindowStartupAsync(BackdropType.None, useModernStyle: false);
            var baselineSamples = new List<double>(5);
            for (int round = 0; round < 5; round++)
            {
                baselineSamples.Add(await MeasureWindowStartupAsync(BackdropType.None, useModernStyle: false));
            }
            report.AppendLine($"WPF default window startup: {FormatP50P95(baselineSamples)}");

            foreach (var backdrop in backdrops)
            {
                if (!backdrop.IsSupported())
                {
                    report.AppendLine($"{backdrop}: unsupported");
                    continue;
                }

                StatusText.Text = $"Measuring {backdrop} window startup...";
                await Task.Yield();

                // One warm-up window is excluded from the measured samples.
                await MeasureWindowStartupAsync(backdrop);
                var samples = new List<double>(5);
                for (int round = 0; round < 5; round++)
                {
                    samples.Add(await MeasureWindowStartupAsync(backdrop));
                }

                report.AppendLine($"{backdrop} startup: {FormatP50P95(samples)}");
            }

            var switchableBackdrops = backdrops.Where(backdrop => backdrop.IsSupported()).ToArray();
            if (switchableBackdrops.Length > 0)
            {
                StatusText.Text = "Measuring live backdrop switching...";
                await Task.Yield();

                var window = CreatePerformanceWindow(switchableBackdrops[0]);
                window.Show();
                await WaitForLayoutAsync(window);

                var switchSamples = new Dictionary<BackdropType, List<double>>();
                foreach (var backdrop in switchableBackdrops)
                {
                    var samples = new List<double>(5);
                    for (int round = 0; round < 5; round++)
                    {
                        var watch = Stopwatch.StartNew();
                        WindowHelper.SetSystemBackdropType(window, backdrop);
                        await WaitForLayoutAsync(window);
                        watch.Stop();
                        samples.Add(watch.Elapsed.TotalMilliseconds);
                    }

                    switchSamples.Add(backdrop, samples);
                }

                report.AppendLine();
                report.AppendLine("Backdrop property update to ApplicationIdle (includes native backdrop request, excludes compositor presentation):");
                foreach (var pair in switchSamples)
                {
                    report.AppendLine($"{pair.Key} switch: {FormatP50P95(pair.Value)}");
                }

                var themeSamples = new List<double>(10);
                for (int round = 0; round < 5; round++)
                {
                    var darkWatch = Stopwatch.StartNew();
                    ThemeManager.SetRequestedTheme(window, ElementTheme.Dark);
                    await WaitForLayoutAsync(window);
                    darkWatch.Stop();
                    themeSamples.Add(darkWatch.Elapsed.TotalMilliseconds);

                    var lightWatch = Stopwatch.StartNew();
                    ThemeManager.SetRequestedTheme(window, ElementTheme.Light);
                    await WaitForLayoutAsync(window);
                    lightWatch.Stop();
                    themeSamples.Add(lightWatch.Elapsed.TotalMilliseconds);
                }

                window.Close();
                await WaitForLayoutAsync(this);

                report.AppendLine();
                report.AppendLine($"Light/dark theme switch to ApplicationIdle (10 alternating samples): {FormatP50P95(themeSamples)}");
            }

            ResultsText.Text = report.ToString();
            StatusText.Text = "Window/backdrop comparison completed";
        }
        catch (Exception ex)
        {
            ResultsText.Text = ex.ToString();
            StatusText.Text = "Window/backdrop comparison failed";
        }
        finally
        {
            _isRunning = false;
            SetOperationButtonsEnabled(true);
        }
    }

    private static async Task<double> MeasureWindowStartupAsync(BackdropType backdrop, bool useModernStyle = true)
    {
        var watch = Stopwatch.StartNew();
        var window = CreatePerformanceWindow(backdrop, useModernStyle);
        var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        RoutedEventHandler loadedHandler = (_, _) => loaded.TrySetResult(true);
        window.Loaded += loadedHandler;

        try
        {
            window.Show();
            await loaded.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await WaitForLayoutAsync(window);
            watch.Stop();
            return watch.Elapsed.TotalMilliseconds;
        }
        finally
        {
            window.Loaded -= loadedHandler;
            if (window.IsVisible)
            {
                window.Close();
            }

            if (Application.Current?.MainWindow is FrameworkElement hostWindow)
            {
                await WaitForLayoutAsync(hostWindow);
            }
        }
    }

    private static Window CreatePerformanceWindow(BackdropType backdrop, bool useModernStyle = true)
    {
        var window = new Window
        {
            Width = 800,
            Height = 600,
            Title = $"Window performance — {backdrop}",
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };

        if (useModernStyle)
        {
            WindowHelper.SetSystemBackdropType(window, backdrop);
            WindowHelper.SetUseModernWindowStyle(window, true);
        }

        var list = new ListBox
        {
            ItemsSource = Enumerable.Range(0, 500).Select(index => $"Window content row {index:D4}"),
            Margin = new Thickness(16)
        };
        window.Content = list;
        return window;
    }

    private async void RunComparison_Click(object sender, RoutedEventArgs e)
    {
        if (_isRunning)
        {
            return;
        }

        _isRunning = true;
        SetOperationButtonsEnabled(false);

        try
        {
            int itemCount = GetSelectedValue(ItemCountBox);
            int repeatCount = GetSelectedValue(RepeatCountBox);

            BaselineList.ItemsSource = null;
            ModernList.ItemsSource = null;
            await WaitForLayoutAsync(BaselineList);
            await WaitForLayoutAsync(ModernList);

            long dataAllocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            var dataWatch = Stopwatch.StartNew();
            BenchmarkItem[] items = CreateItems(itemCount);
            dataWatch.Stop();
            long dataAllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - dataAllocatedBefore;

            StatusText.Text = "Warming up templates...";
            await MeasureListAsync(BaselineList, items, 0, measureWheelResponse: false);
            await MeasureListAsync(ModernList, items, 0, measureWheelResponse: false);

            var baselineResults = new List<BenchmarkResult>(repeatCount);
            var modernResults = new List<BenchmarkResult>(repeatCount);

            for (int round = 1; round <= repeatCount; round++)
            {
                StatusText.Text = $"Round {round}/{repeatCount}: measuring list population and layout...";
                await Task.Yield();

                // Alternate the order to reduce systematic bias from always measuring one style first.
                if ((round & 1) == 1)
                {
                    baselineResults.Add(await MeasureListAsync(BaselineList, items, round, measureWheelResponse: true));
                    modernResults.Add(await MeasureListAsync(ModernList, items, round, measureWheelResponse: true));
                }
                else
                {
                    modernResults.Add(await MeasureListAsync(ModernList, items, round, measureWheelResponse: true));
                    baselineResults.Add(await MeasureListAsync(BaselineList, items, round, measureWheelResponse: true));
                }
            }

            var report = BuildReport(itemCount, repeatCount, dataWatch.Elapsed.TotalMilliseconds,
                dataAllocatedBytes, baselineResults, modernResults);

            string csvPath = TryWriteCsvReport(itemCount, dataWatch.Elapsed.TotalMilliseconds,
                dataAllocatedBytes, baselineResults, modernResults);
            if (!string.IsNullOrEmpty(csvPath))
            {
                report.AppendLine();
                report.AppendLine($"Raw measurements: {csvPath}");
            }

            ResultsText.Text = report.ToString();

            // Restore both panes for visual inspection after the isolated measurements are complete.
            BaselineList.ItemsSource = items;
            ModernList.ItemsSource = items;
            await WaitForLayoutAsync(BaselineList);
            await WaitForLayoutAsync(ModernList);
            StatusText.Text = $"Completed {repeatCount} rounds";
        }
        catch (Exception ex)
        {
            ResultsText.Text = ex.ToString();
            StatusText.Text = "Failed";
        }
        finally
        {
            _isRunning = false;
            SetOperationButtonsEnabled(true);
        }
    }

    private async void AppendItems_Click(object sender, RoutedEventArgs e)
    {
        if (_isRunning)
        {
            return;
        }

        _isRunning = true;
        SetOperationButtonsEnabled(false);

        try
        {
            var baselineItems = EnsureObservableCollection(BaselineList);
            var modernItems = EnsureObservableCollection(ModernList);
            int start = Math.Max(baselineItems.Count, modernItems.Count);

            long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = Stopwatch.StartNew();
            for (int index = 0; index < 1000; index++)
            {
                var item = CreateItem(start + index);
                baselineItems.Add(item);
                modernItems.Add(item);
            }

            await WaitForLayoutAsync(BaselineList);
            await WaitForLayoutAsync(ModernList);
            watch.Stop();
            long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

            string result = $"Incremental append (1,000 items, both panes): {watch.Elapsed.TotalMilliseconds:N2} ms; "
                + $"UI-thread allocations: {allocatedBytes / 1024d:N1} KiB.";
            StatusText.Text = result;
            ResultsText.AppendText(Environment.NewLine + result + Environment.NewLine);
        }
        catch (Exception ex)
        {
            StatusText.Text = "Append failed";
            ResultsText.AppendText(Environment.NewLine + ex + Environment.NewLine);
        }
        finally
        {
            _isRunning = false;
            SetOperationButtonsEnabled(true);
        }
    }

    private void SetOperationButtonsEnabled(bool isEnabled)
    {
        RunComparisonButton.IsEnabled = isEnabled;
        RunWindowComparisonButton.IsEnabled = isEnabled;
        AppendItemsButton.IsEnabled = isEnabled;
        ClearButton.IsEnabled = isEnabled;
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (_isRunning)
        {
            return;
        }

        BaselineList.ItemsSource = null;
        ModernList.ItemsSource = null;
        ResultsText.Clear();
        StatusText.Text = "Cleared";
    }

    private static async Task<BenchmarkResult> MeasureListAsync(
        ListView list,
        IReadOnlyList<BenchmarkItem> items,
        int round,
        bool measureWheelResponse)
    {
        // Release the previous source and its generated containers before taking the baseline.
        list.ItemsSource = null;
        await WaitForLayoutAsync(list);
        CollectGarbage();

        using Process process = Process.GetCurrentProcess();
        process.Refresh();

        long managedBefore = GC.GetTotalMemory(forceFullCollection: true);
        long workingSetBefore = process.WorkingSet64;
        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        int gen0Before = GC.CollectionCount(0);
        int gen1Before = GC.CollectionCount(1);
        int gen2Before = GC.CollectionCount(2);

        var layoutWatch = Stopwatch.StartNew();
        list.ItemsSource = items;
        await WaitForLayoutAsync(list);
        layoutWatch.Stop();

        // Capture workload allocations and GC counts before the diagnostic snapshots below.
        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        int gen0Collections = GC.CollectionCount(0) - gen0Before;
        int gen1Collections = GC.CollectionCount(1) - gen1Before;
        int gen2Collections = GC.CollectionCount(2) - gen2Before;
        int realizedContainers = CountVisualDescendants<ListViewItem>(list);

        long managedAfter = GC.GetTotalMemory(forceFullCollection: true);
        process.Refresh();
        long workingSetAfter = process.WorkingSet64;

        double wheelFirstResponseMs = double.NaN;
        double wheelSettledMs = double.NaN;
        if (measureWheelResponse)
        {
            ScrollViewer? scrollViewer = FindVisualDescendant<ScrollViewer>(list);
            if (scrollViewer != null && scrollViewer.ScrollableHeight > 0)
            {
                ScrollLatencyResult latency = await MeasureWheelResponseAsync(scrollViewer);
                wheelFirstResponseMs = latency.FirstVisibleChangeMs;
                wheelSettledMs = latency.TotalSettledMs;
            }
        }

        list.ItemsSource = null;
        await WaitForLayoutAsync(list);

        return new BenchmarkResult(
            round,
            layoutWatch.Elapsed.TotalMilliseconds,
            allocatedBytes,
            managedBefore,
            managedAfter,
            managedAfter - managedBefore,
            workingSetBefore,
            workingSetAfter,
            workingSetAfter - workingSetBefore,
            gen0Collections,
            gen1Collections,
            gen2Collections,
            realizedContainers,
            wheelFirstResponseMs,
            wheelSettledMs);
    }

    private static async Task<ScrollLatencyResult> MeasureWheelResponseAsync(ScrollViewer viewer)
    {
        var firstResponseSamples = new List<double>(WheelSamplesPerRound);
        var settledSamples = new List<double>(WheelSamplesPerRound);

        for (int sample = 0; sample < WheelSamplesPerRound; sample++)
        {
            await WaitForScrollAnimationAsync(viewer);
            viewer.ScrollToTop();
            await WaitForLayoutAsync(viewer);

            var firstChange = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            ScrollChangedEventHandler handler = (_, args) =>
            {
                if (Math.Abs(args.VerticalChange) > 0.01)
                {
                    firstChange.TrySetResult(true);
                }
            };

            viewer.ScrollChanged += handler;
            var responseWatch = Stopwatch.StartNew();
            viewer.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120)
            {
                RoutedEvent = Mouse.MouseWheelEvent
            });

            if (Math.Abs(viewer.VerticalOffset) > 0.01)
            {
                firstChange.TrySetResult(true);
            }

            try
            {
                await firstChange.Task.WaitAsync(TimeSpan.FromSeconds(1));
            }
            catch (TimeoutException)
            {
                // A timeout is retained as a 1-second response sample instead of silently dropping it.
            }
            responseWatch.Stop();
            viewer.ScrollChanged -= handler;
            firstResponseSamples.Add(responseWatch.Elapsed.TotalMilliseconds);

            var settledWatch = Stopwatch.StartNew();
            await WaitForScrollAnimationAsync(viewer);
            settledWatch.Stop();
            settledSamples.Add(responseWatch.Elapsed.TotalMilliseconds + settledWatch.Elapsed.TotalMilliseconds);
        }

        return new ScrollLatencyResult(
            Percentile(firstResponseSamples, 0.50),
            Percentile(settledSamples, 0.50));
    }

    private static async Task WaitForScrollAnimationAsync(ScrollViewer viewer)
    {
        if (viewer is ScrollViewerEx modernViewer)
        {
            var timeout = Stopwatch.StartNew();
            while (ScrollViewerBehavior.GetIsAnimating(modernViewer)
                && timeout.Elapsed < TimeSpan.FromSeconds(2))
            {
                await Task.Delay(16);
            }
        }

        await WaitForLayoutAsync(viewer);
    }

    private static ObservableCollection<BenchmarkItem> EnsureObservableCollection(ListView list)
    {
        if (list.ItemsSource is ObservableCollection<BenchmarkItem> existing)
        {
            return existing;
        }

        var initialItems = list.ItemsSource as IEnumerable<BenchmarkItem> ?? Enumerable.Empty<BenchmarkItem>();
        var collection = new ObservableCollection<BenchmarkItem>(initialItems);
        list.ItemsSource = collection;
        return collection;
    }

    private static BenchmarkItem[] CreateItems(int count)
    {
        var items = new BenchmarkItem[count];
        for (int index = 0; index < count; index++)
        {
            items[index] = CreateItem(index);
        }

        return items;
    }

    private static BenchmarkItem CreateItem(int index) =>
        new(index, $"Synthetic row {index:N0} — representative text for measuring ListView item template cost.");

    private static async Task WaitForLayoutAsync(FrameworkElement element)
    {
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        element.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            element.UpdateLayout();
            element.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                new Action(() => completion.TrySetResult(true)));
        }));

        await completion.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    private static void CollectGarbage()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    private static int CountVisualDescendants<TElement>(DependencyObject root)
        where TElement : DependencyObject
    {
        int count = root is TElement ? 1 : 0;
        if (root is not Visual && root is not System.Windows.Media.Media3D.Visual3D)
        {
            return count;
        }

        int childCount = VisualTreeHelper.GetChildrenCount(root);
        for (int index = 0; index < childCount; index++)
        {
            count += CountVisualDescendants<TElement>(VisualTreeHelper.GetChild(root, index));
        }

        return count;
    }

    private static TElement? FindVisualDescendant<TElement>(DependencyObject root)
        where TElement : DependencyObject
    {
        if (root is TElement match)
        {
            return match;
        }

        if (root is not Visual && root is not System.Windows.Media.Media3D.Visual3D)
        {
            return null;
        }

        int childCount = VisualTreeHelper.GetChildrenCount(root);
        for (int index = 0; index < childCount; index++)
        {
            TElement? descendant = FindVisualDescendant<TElement>(VisualTreeHelper.GetChild(root, index));
            if (descendant != null)
            {
                return descendant;
            }
        }

        return null;
    }

    private static int GetSelectedValue(ComboBox comboBox) =>
        int.Parse((string)((ComboBoxItem)comboBox.SelectedItem).Tag, CultureInfo.InvariantCulture);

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

    private static StringBuilder BuildReport(
        int itemCount,
        int repeatCount,
        double dataCreationMs,
        long dataCreationAllocatedBytes,
        IReadOnlyList<BenchmarkResult> baseline,
        IReadOnlyList<BenchmarkResult> modern)
    {
        var report = new StringBuilder();
        report.AppendLine($"Items: {itemCount:N0}; measured rounds per style: {repeatCount}");
        report.AppendLine($"Data creation: {dataCreationMs:N2} ms; UI-thread allocations: {dataCreationAllocatedBytes / 1024d:N1} KiB");
        report.AppendLine("Each style is measured separately; measurement order alternates by round. P95 uses nearest-rank percentile.");
        AppendStyleReport(report, "WPF baseline", baseline);
        AppendStyleReport(report, "Modern implicit style", modern);

        report.AppendLine();
        report.AppendLine("Interpretation:");
        report.AppendLine("- Population/layout time includes assigning the data source and the first loaded/idle layout pass.");
        report.AppendLine("- UI-thread allocations are measured before forced GC; retained managed heap is measured after forced GC.");
        report.AppendLine("- Working-set delta is process-wide and can be noisy; compare repeated medians, not a single sample.");
        report.AppendLine("- Wheel response is time to the first ScrollChanged movement; settled time includes animation completion.");
        report.AppendLine("- Realized container counting traverses the visual tree, not every item index.");
        return report;
    }

    private static void AppendStyleReport(StringBuilder report, string title, IReadOnlyList<BenchmarkResult> results)
    {
        report.AppendLine();
        report.AppendLine(title);
        report.AppendLine($"  Population + first layout: {FormatP50P95(results.Select(result => result.LayoutMs))}");
        report.AppendLine($"  UI-thread allocations: {FormatP50P95(results.Select(result => result.AllocatedBytes / 1024d), "KiB")}");
        report.AppendLine($"  Retained managed heap delta: {FormatP50P95(results.Select(result => result.ManagedDeltaBytes / (1024d * 1024d)), "MiB")}");
        report.AppendLine($"  Process working-set delta: {FormatP50P95(results.Select(result => result.WorkingSetDeltaBytes / (1024d * 1024d)), "MiB")}");
        report.AppendLine($"  Wheel first visible response: {FormatP50P95(results.Select(result => result.WheelFirstResponseMs))}");
        report.AppendLine($"  Wheel total settled time: {FormatP50P95(results.Select(result => result.WheelSettledMs))}");
        report.AppendLine($"  Realized ListViewItem containers: P50 {Percentile(results.Select(result => (double)result.RealizedContainers), 0.50):N0}");
        report.AppendLine($"  GC collections per round (P50): Gen0 {Percentile(results.Select(result => (double)result.Gen0Collections), 0.50):N0}, "
            + $"Gen1 {Percentile(results.Select(result => (double)result.Gen1Collections), 0.50):N0}, "
            + $"Gen2 {Percentile(results.Select(result => (double)result.Gen2Collections), 0.50):N0}");
    }

    private static string FormatP50P95(IEnumerable<double> values, string unit = "ms")
    {
        double[] samples = values.ToArray();
        return $"P50 {Percentile(samples, 0.50):N2} / P95 {Percentile(samples, 0.95):N2} {unit}";
    }

    private static string TryWriteCsvReport(
        int itemCount,
        double dataCreationMs,
        long dataCreationAllocatedBytes,
        IReadOnlyList<BenchmarkResult> baseline,
        IReadOnlyList<BenchmarkResult> modern)
    {
        try
        {
            var csv = new StringBuilder();
            csv.AppendLine("Items,DataCreationMs,DataCreationAllocatedBytes,Round,Style,LayoutMs,UiThreadAllocatedBytes,ManagedBeforeBytes,ManagedAfterBytes,ManagedDeltaBytes,WorkingSetBeforeBytes,WorkingSetAfterBytes,WorkingSetDeltaBytes,Gen0Collections,Gen1Collections,Gen2Collections,RealizedContainers,WheelFirstResponseMs,WheelSettledMs");
            AppendCsvRows(csv, itemCount, dataCreationMs, dataCreationAllocatedBytes, "WPF baseline", baseline);
            AppendCsvRows(csv, itemCount, dataCreationMs, dataCreationAllocatedBytes, "Modern implicit style", modern);

            string directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "UI.WPF.Modern.Performance");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, $"ListViewPerformance_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
            File.WriteAllText(path, csv.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return path;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static void AppendCsvRows(
        StringBuilder csv,
        int itemCount,
        double dataCreationMs,
        long dataCreationAllocatedBytes,
        string style,
        IReadOnlyList<BenchmarkResult> results)
    {
        foreach (BenchmarkResult result in results)
        {
            csv.AppendLine(string.Join(",", new[]
            {
                itemCount.ToString(CultureInfo.InvariantCulture),
                dataCreationMs.ToString("F3", CultureInfo.InvariantCulture),
                dataCreationAllocatedBytes.ToString(CultureInfo.InvariantCulture),
                result.Round.ToString(CultureInfo.InvariantCulture),
                CsvEscape(style),
                result.LayoutMs.ToString("F3", CultureInfo.InvariantCulture),
                result.AllocatedBytes.ToString(CultureInfo.InvariantCulture),
                result.ManagedBeforeBytes.ToString(CultureInfo.InvariantCulture),
                result.ManagedAfterBytes.ToString(CultureInfo.InvariantCulture),
                result.ManagedDeltaBytes.ToString(CultureInfo.InvariantCulture),
                result.WorkingSetBeforeBytes.ToString(CultureInfo.InvariantCulture),
                result.WorkingSetAfterBytes.ToString(CultureInfo.InvariantCulture),
                result.WorkingSetDeltaBytes.ToString(CultureInfo.InvariantCulture),
                result.Gen0Collections.ToString(CultureInfo.InvariantCulture),
                result.Gen1Collections.ToString(CultureInfo.InvariantCulture),
                result.Gen2Collections.ToString(CultureInfo.InvariantCulture),
                result.RealizedContainers.ToString(CultureInfo.InvariantCulture),
                result.WheelFirstResponseMs.ToString("F3", CultureInfo.InvariantCulture),
                result.WheelSettledMs.ToString("F3", CultureInfo.InvariantCulture)
            }));
        }
    }

    private static string CsvEscape(string value) =>
        "\"" + value.Replace("\"", "\"\"") + "\"";

    public sealed record BenchmarkItem(int Id, string Description);

    private sealed record ScrollLatencyResult(double FirstVisibleChangeMs, double TotalSettledMs);

    private sealed record BenchmarkResult(
        int Round,
        double LayoutMs,
        long AllocatedBytes,
        long ManagedBeforeBytes,
        long ManagedAfterBytes,
        long ManagedDeltaBytes,
        long WorkingSetBeforeBytes,
        long WorkingSetAfterBytes,
        long WorkingSetDeltaBytes,
        int Gen0Collections,
        int Gen1Collections,
        int Gen2Collections,
        int RealizedContainers,
        double WheelFirstResponseMs,
        double WheelSettledMs);
}