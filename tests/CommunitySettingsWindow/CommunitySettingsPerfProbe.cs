using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using iNKORE.UI.WPF.Modern.Controls;
using iNKORE.UI.WPF.Modern.Controls.Primitives;
using System.Windows.Threading;

namespace InkCanvasForClass.CommunitySettingsWindowTest;

internal static class CommunitySettingsPerfProbe
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly string OutputPath = Environment.GetEnvironmentVariable("ICC_SETTINGS_PERF_OUTPUT") ?? string.Empty;
    private static readonly string TargetPage = Environment.GetEnvironmentVariable("ICC_SETTINGS_PERF_PAGE") ?? "HomePage";
    private static int _initialized, _windowLoaded, _windowRendered, _pageLoaded, _pageLayoutUpdated, _renderingFrames;
    private static int _targetPageSecondRendering, _preloadCompleted, _eventsFlushScheduled;
    private static readonly ConcurrentQueue<string> PendingEventLines = new ConcurrentQueue<string>();
    private static string _lastPreloadPage = "startup";
    private static readonly object PreloadPageLock = new object();
    private static PreloadMeasurementScope _activePreloadScope;

    [ModuleInitializer]
    internal static void ModuleInitialize() => Initialize();

    internal static void Initialize()
    {
        if (Interlocked.Exchange(ref _initialized, 1) != 0 || string.IsNullOrWhiteSpace(OutputPath)) return;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
            new RoutedEventHandler(OnWindowLoaded), handledEventsToo: true);
        EventManager.RegisterClassHandler(typeof(NavigationViewItem), FrameworkElement.LoadedEvent,
            new RoutedEventHandler(OnNavigationViewItemLoaded), handledEventsToo: true);
        EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.LoadedEvent,
            new RoutedEventHandler(OnFrameworkElementLoaded), handledEventsToo: true);
        WriteEvent("probeInitialized");
    }

    internal static void Measure(string name, Action action)
    {
        var stopwatch = Stopwatch.StartNew();
        try { action(); }
        finally { WriteMeasurement(name, stopwatch.Elapsed.TotalMilliseconds); }
    }

    internal static void MeasureInitializeComponent(object owner, Action action)
    {
        var beforeInventoryStopwatch = Stopwatch.StartNew();
        var before = CaptureResources(owner as FrameworkElement);
        beforeInventoryStopwatch.Stop();

        // Stop the XAML stopwatch immediately after the production method returns. Resource
        // enumeration is diagnostic work and must not be charged to InitializeComponent.
        var stopwatch = Stopwatch.StartNew();
        try
        {
            action();
        }
        finally
        {
            stopwatch.Stop();
            var initializeComponentMs = stopwatch.Elapsed.TotalMilliseconds;

            var afterInventoryStopwatch = Stopwatch.StartNew();
            var after = CaptureResources(owner as FrameworkElement);
            afterInventoryStopwatch.Stop();

            WriteMeasurement("settingsWindowInitializeComponent", initializeComponentMs,
                detail: "Production XAML object construction only; resource inventory scans are timed separately",
                extra: new
                {
                    ResourceDictionariesBefore = before.DictionaryCount,
                    ResourceDictionariesAfter = after.DictionaryCount,
                    ResourceKeysBefore = before.KeyCount,
                    ResourceKeysAfter = after.KeyCount,
                    ImplicitStylesBefore = before.ImplicitStyleCount,
                    ImplicitStylesAfter = after.ImplicitStyleCount,
                    MergedDictionariesAfter = after.MergedDictionaryCount,
                    ResourceSourcesAfter = string.Join(";", after.Sources),
                    ResourceInventoryBeforeCaptureMs = Math.Round(beforeInventoryStopwatch.Elapsed.TotalMilliseconds, 3),
                    ResourceInventoryAfterCaptureMs = Math.Round(afterInventoryStopwatch.Elapsed.TotalMilliseconds, 3)
                });
        }
    }

    private sealed class ResourceSnapshot
    {
        internal int DictionaryCount, KeyCount, ImplicitStyleCount, MergedDictionaryCount;
        internal readonly List<string> Sources = new List<string>();
    }

    private static ResourceSnapshot CaptureResources(FrameworkElement owner)
    {
        var result = new ResourceSnapshot();
        void Visit(ResourceDictionary dictionary)
        {
            if (dictionary == null) return;
            result.DictionaryCount++;
            result.KeyCount += dictionary.Count;
            result.MergedDictionaryCount += dictionary.MergedDictionaries.Count;
            if (!string.IsNullOrWhiteSpace(dictionary.Source?.ToString()))
                result.Sources.Add(dictionary.Source.ToString());
            foreach (var key in dictionary.Keys)
                if (key is Type) result.ImplicitStyleCount++;
            foreach (var merged in dictionary.MergedDictionaries) Visit(merged);
        }
        Visit(System.Windows.Application.Current?.Resources);
        if (owner != null) Visit(owner.Resources);
        return result;
    }

    private static void SetPreloadAttribution(string value)
    {
        lock (PreloadPageLock) _lastPreloadPage = value;
        _activePreloadScope?.SetPhase(value);
    }

    internal static IDisposable BeginPreloadPageScope(string tag, Type pageType)
    {
        var detail = tag + "|" + pageType.FullName;
        SetPreloadAttribution(detail);
        return new MeasurementScope("preloadPageCreate", detail,
            () => SetPreloadAttribution("preload-after:" + detail));
    }

    internal static IDisposable BeginScope(string name, string detail = null)
    {
        var activePreload = _activePreloadScope;
        if (activePreload != null && name != null &&
            name.StartsWith("startup", StringComparison.Ordinal))
        {
            // Keep the startup attribution label after the synchronous callback returns:
            // WPF may enqueue follow-up Frame / Binding / rendering operations only after
            // the callback has unwound. The next startup scope or initial-wait completion
            // replaces this label.
            activePreload.SetPhase("startup:" + name);
        }

        return new MeasurementScope(name, detail);
    }

    internal static IDisposable BeginPreloadScope()
    {
        SetPreloadAttribution("preload-wait");
        var scope = new PreloadMeasurementScope();
        _activePreloadScope = scope;
        return scope;
    }

    // Injected immediately after the production one-second delay. The interval includes
    // Loaded callbacks and the Dispatcher queue time before this continuation can resume.
    internal static void MarkPreloadWaitCompleted()
    {
        _activePreloadScope?.MarkWaitCompleted();
    }

    private sealed class MeasurementScope : IDisposable
    {
        private readonly string _name;
        private readonly string _detail;
        private readonly Stopwatch _stopwatch = Stopwatch.StartNew();
        private int _disposed;

        private readonly Action _onDispose;

        internal MeasurementScope(string name, string detail, Action onDispose = null)
        {
            _name = name;
            _detail = detail;
            _onDispose = onDispose;
            WriteEvent(_name + "Started", detail: _detail);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            WriteMeasurement(_name, _stopwatch.Elapsed.TotalMilliseconds, _detail);
            _onDispose?.Invoke();
        }
    }

    private sealed class PreloadMeasurementScope : IDisposable
    {
        private sealed class DispatcherOperationTiming
        {
            internal int OperationId;
            internal string PostedPhase;
            internal string StartedPhase;
            internal string InitialPriority;
            internal string Priority;
            internal string PriorityAtStart;
            internal double PostedMs;
            internal double StartedMs;
            internal double CompletedMs;
            internal double ActiveWaitStartedMs;
            internal double InactiveWaitStartedMs;
            internal double ActiveQueueWaitMs;
            internal double InactiveDeferredMs;
            internal bool StartedObserved;
            internal string PostingStack;

            // Inactive is an explicit deferral, not time spent waiting in an eligible queue.
            // Keep it separate so a later priority promotion does not inflate dispatcher lag.
            internal double QueueWaitMs => StartedObserved ? ActiveQueueWaitMs : 0;
            // If WPF did not raise OperationStarted for an operation, do not treat the
            // scope-start timestamp (zero) as its execution start.
            internal double ExecutionMs => StartedObserved ? Math.Max(0, CompletedMs - StartedMs) : 0;
        }

        private readonly Stopwatch _stopwatch = Stopwatch.StartNew();
        private readonly Stopwatch _heartbeat = Stopwatch.StartNew();
        private readonly List<double> _dispatcherLags = new List<double>();
        private readonly DispatcherTimer _timer;
        private readonly Dispatcher _dispatcher;
        private readonly Dictionary<DispatcherOperation, DispatcherOperationTiming> _pendingOperations =
            new Dictionary<DispatcherOperation, DispatcherOperationTiming>();
        private readonly List<DispatcherOperationTiming> _completedOperations =
            new List<DispatcherOperationTiming>();
        private readonly object _operationLock = new object();
        private readonly Dictionary<string, int> _postingStackSamplesByPriority = new Dictionary<string, int>();
        private const int MaxPostingStackSamplesPerPriority = 24;
        private double _nextTickMs = 16;
        private double _initialWaitMs;
        private string _currentPhase = "preload-wait";
        private int _postedOperationCount;
        private int _startedOperationCount;
        private int _startedUnmatchedOperationCount;
        private int _completedUnmatchedOperationCount;
        private int _abortedOperationCount;
        private int _waitCompleted;
        private int _disposed;

        internal PreloadMeasurementScope()
        {
            WriteEvent("preloadAllPagesAsyncStarted");
            _dispatcher = Dispatcher.CurrentDispatcher;
            _dispatcher.Hooks.OperationPosted += OnDispatcherOperationPosted;
            _dispatcher.Hooks.OperationPriorityChanged += OnDispatcherOperationPriorityChanged;
            _dispatcher.Hooks.OperationStarted += OnDispatcherOperationStarted;
            _dispatcher.Hooks.OperationCompleted += OnDispatcherOperationCompleted;
            _dispatcher.Hooks.OperationAborted += OnDispatcherOperationAborted;

            _timer = new DispatcherTimer(DispatcherPriority.Input)
            {
                Interval = TimeSpan.FromMilliseconds(16)
            };
            _timer.Tick += OnTick;
            _timer.Start();
        }

        internal void SetPhase(string phase)
        {
            lock (_operationLock) _currentPhase = phase ?? "unknown";
        }

        internal void MarkWaitCompleted()
        {
            if (Interlocked.Exchange(ref _waitCompleted, 1) != 0) return;
            _initialWaitMs = _stopwatch.Elapsed.TotalMilliseconds;
            WriteMeasurement("preloadInitialWait", _initialWaitMs,
                detail: "From PreloadAllPagesAsync entry until the Task.Delay(1000) continuation resumed");
            SetPreloadAttribution("preload-after-initial-wait");
        }

        private void OnDispatcherOperationPosted(object sender, DispatcherHookEventArgs e)
        {
            var operation = e.Operation;
            if (operation == null) return;
            lock (_operationLock)
            {
                var postedMs = _heartbeat.Elapsed.TotalMilliseconds;
                var priority = operation.Priority.ToString();
                var postedPhase = _currentPhase;
                var timing = new DispatcherOperationTiming
                {
                    OperationId = RuntimeHelpers.GetHashCode(operation),
                    PostedPhase = postedPhase,
                    InitialPriority = priority,
                    Priority = priority,
                    PostedMs = postedMs,
                    ActiveWaitStartedMs = priority == "Inactive" ? 0 : postedMs,
                    InactiveWaitStartedMs = priority == "Inactive" ? postedMs : 0
                };

                // DispatcherHookEventArgs exposes the operation and priority, but not its delegate.
                // Capture bounded caller-side stacks across all preload phases for high-priority
                // work; this includes page constructors, not only the initial Task.Delay interval.
                if (priority == "Send" || priority == "Normal" || priority == "Input" ||
                    priority == "Loaded" || priority == "DataBind" || priority == "Render")
                {
                    // Quota is scoped to each posted phase and priority. A single startup
                    // phase must not consume the entire Normal/DataBind stack budget before
                    // page constructors begin scheduling their own WPF work.
                    var samplingKey = postedPhase + "|" + priority;
                    _postingStackSamplesByPriority.TryGetValue(samplingKey, out var stackSamples);
                    if (stackSamples < MaxPostingStackSamplesPerPriority)
                    {
                        timing.PostingStack = new StackTrace(2, false).ToString();
                        _postingStackSamplesByPriority[samplingKey] = stackSamples + 1;
                    }
                }

                _pendingOperations[operation] = timing;
                _postedOperationCount++;
            }
        }

        private void OnDispatcherOperationPriorityChanged(object sender, DispatcherHookEventArgs e)
        {
            if (e.Operation == null) return;
            lock (_operationLock)
            {
                if (!_pendingOperations.TryGetValue(e.Operation, out var timing)) return;
                var now = _heartbeat.Elapsed.TotalMilliseconds;
                var nextPriority = e.Operation.Priority.ToString();
                if (string.Equals(timing.Priority, nextPriority, StringComparison.Ordinal)) return;

                if (timing.Priority == "Inactive")
                {
                    if (timing.InactiveWaitStartedMs > 0)
                        timing.InactiveDeferredMs += Math.Max(0, now - timing.InactiveWaitStartedMs);
                    timing.InactiveWaitStartedMs = 0;
                    if (nextPriority != "Inactive") timing.ActiveWaitStartedMs = now;
                }
                else
                {
                    if (timing.ActiveWaitStartedMs > 0)
                        timing.ActiveQueueWaitMs += Math.Max(0, now - timing.ActiveWaitStartedMs);
                    timing.ActiveWaitStartedMs = 0;
                    if (nextPriority == "Inactive") timing.InactiveWaitStartedMs = now;
                    else timing.ActiveWaitStartedMs = now;
                }

                timing.Priority = nextPriority;
            }
        }

        private void OnDispatcherOperationStarted(object sender, DispatcherHookEventArgs e)
        {
            if (e.Operation == null) return;
            lock (_operationLock)
            {
                if (!_pendingOperations.TryGetValue(e.Operation, out var timing))
                {
                    _startedUnmatchedOperationCount++;
                    WriteEvent("preloadDispatcherOperationUnmatchedStarted", detail:
                        RuntimeHelpers.GetHashCode(e.Operation) + "|" + e.Operation.Priority);
                    return;
                }
                var now = _heartbeat.Elapsed.TotalMilliseconds;
                if (timing.Priority == "Inactive")
                {
                    if (timing.InactiveWaitStartedMs > 0)
                        timing.InactiveDeferredMs += Math.Max(0, now - timing.InactiveWaitStartedMs);
                    timing.InactiveWaitStartedMs = 0;
                }
                else
                {
                    if (timing.ActiveWaitStartedMs > 0)
                        timing.ActiveQueueWaitMs += Math.Max(0, now - timing.ActiveWaitStartedMs);
                    timing.ActiveWaitStartedMs = 0;
                }

                timing.StartedMs = now;
                timing.StartedObserved = true;
                timing.StartedPhase = _currentPhase;
                timing.PriorityAtStart = timing.Priority;
                _startedOperationCount++;
            }
        }

        private void OnDispatcherOperationCompleted(object sender, DispatcherHookEventArgs e)
        {
            if (e.Operation == null) return;
            lock (_operationLock)
            {
                if (!_pendingOperations.TryGetValue(e.Operation, out var timing))
                {
                    _completedUnmatchedOperationCount++;
                    WriteEvent("preloadDispatcherOperationUnmatchedCompleted", detail:
                        RuntimeHelpers.GetHashCode(e.Operation) + "|" + e.Operation.Priority);
                    return;
                }
                timing.CompletedMs = _heartbeat.Elapsed.TotalMilliseconds;
                _pendingOperations.Remove(e.Operation);
                _completedOperations.Add(timing);
                if (!timing.StartedObserved)
                {
                    WriteEvent("preloadDispatcherOperationCompletedWithoutStart",
                        detail: timing.OperationId + "|" + timing.Priority,
                        extra: new
                        {
                            OperationId = timing.OperationId,
                            Priority = timing.Priority,
                            PostedPhase = timing.PostedPhase,
                            InactiveDeferredMs = Math.Round(timing.InactiveDeferredMs, 3),
                            PostingStack = timing.PostingStack
                        });
                }
            }
        }

        private void OnDispatcherOperationAborted(object sender, DispatcherHookEventArgs e)
        {
            if (e.Operation == null) return;
            lock (_operationLock)
            {
                if (_pendingOperations.Remove(e.Operation)) _abortedOperationCount++;
            }
        }

        private void OnTick(object sender, EventArgs e)
        {
            var now = _heartbeat.Elapsed.TotalMilliseconds;
            var lag = Math.Max(0, now - _nextTickMs);
            _dispatcherLags.Add(lag);
            if (lag >= 24)
            {
                string page;
                lock (PreloadPageLock) page = _lastPreloadPage;
                WriteEvent("preloadDispatcherLag", lag, page);
            }
            _nextTickMs = now + 16;
        }

        private static double Percentile(IEnumerable<double> values, double percentile)
        {
            var sorted = values.OrderBy(value => value).ToArray();
            if (sorted.Length == 0) return 0;
            var index = Math.Max(0, (int)Math.Ceiling(sorted.Length * percentile) - 1);
            return Math.Round(sorted[index], 3);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            _timer.Stop();
            _timer.Tick -= OnTick;
            _dispatcher.Hooks.OperationPosted -= OnDispatcherOperationPosted;
            _dispatcher.Hooks.OperationPriorityChanged -= OnDispatcherOperationPriorityChanged;
            _dispatcher.Hooks.OperationStarted -= OnDispatcherOperationStarted;
            _dispatcher.Hooks.OperationCompleted -= OnDispatcherOperationCompleted;
            _dispatcher.Hooks.OperationAborted -= OnDispatcherOperationAborted;
            SetPreloadAttribution("preload-complete");

            DispatcherOperationTiming[] completedOperations;
            int pendingOperationCount;
            int postedOperationCount;
            int startedOperationCount;
            int startedUnmatchedOperationCount;
            int completedUnmatchedOperationCount;
            int abortedOperationCount;
            int completedWithoutStartCount;
            lock (_operationLock)
            {
                completedOperations = _completedOperations.ToArray();
                pendingOperationCount = _pendingOperations.Count;
                postedOperationCount = _postedOperationCount;
                startedOperationCount = _startedOperationCount;
                startedUnmatchedOperationCount = _startedUnmatchedOperationCount;
                completedUnmatchedOperationCount = _completedUnmatchedOperationCount;
                abortedOperationCount = _abortedOperationCount;
                completedWithoutStartCount = completedOperations.Count(operation => !operation.StartedObserved);
            }

            var sortedLags = _dispatcherLags.OrderBy(value => value).ToArray();
            var lagP95Index = sortedLags.Length == 0 ? 0 : (int)Math.Ceiling(sortedLags.Length * 0.95) - 1;
            var operationSummary = completedOperations
                .GroupBy(operation => new
                {
                    operation.PostedPhase,
                    operation.StartedPhase,
                    Priority = operation.PriorityAtStart ?? operation.Priority
                })
                .Select(group => new
                {
                    PostedPhase = group.Key.PostedPhase,
                    StartedPhase = group.Key.StartedPhase,
                    Priority = group.Key.Priority,
                    Count = group.Count(),
                    CompletedWithoutStartEventCount = group.Count(operation => !operation.StartedObserved),
                    QueueWaitP95Ms = Percentile(group.Select(operation => operation.QueueWaitMs), 0.95),
                    QueueWaitMaxMs = Math.Round(group.Max(operation => operation.QueueWaitMs), 3),
                    InactiveDeferredP95Ms = Percentile(group.Select(operation => operation.InactiveDeferredMs), 0.95),
                    InactiveDeferredMaxMs = Math.Round(group.Max(operation => operation.InactiveDeferredMs), 3),
                    ExecutionP95Ms = Percentile(group.Select(operation => operation.ExecutionMs), 0.95),
                    ExecutionMaxMs = Math.Round(group.Max(operation => operation.ExecutionMs), 3)
                })
                .OrderByDescending(item => item.QueueWaitMaxMs)
                .ToArray();

            foreach (var operation in completedOperations
                .Where(item => item.QueueWaitMs >= 24 || item.InactiveDeferredMs >= 24 || item.ExecutionMs >= 24)
                .OrderByDescending(item => Math.Max(item.QueueWaitMs, Math.Max(item.InactiveDeferredMs, item.ExecutionMs)))
                .Take(100))
            {
                WriteEvent("preloadDispatcherOperationSlow", operation.QueueWaitMs,
                    operation.PostedPhase + "->" + operation.StartedPhase + "|" + (operation.PriorityAtStart ?? operation.Priority),
                    new
                    {
                        QueueWaitMs = Math.Round(operation.QueueWaitMs, 3),
                        InactiveDeferredMs = Math.Round(operation.InactiveDeferredMs, 3),
                        ExecutionMs = Math.Round(operation.ExecutionMs, 3),
                        Priority = operation.PriorityAtStart ?? operation.Priority,
                        PostedPhase = operation.PostedPhase,
                        StartedPhase = operation.StartedPhase,
                        OperationId = operation.OperationId,
                        StartedEventObserved = operation.StartedObserved,
                        OperationStatus = operation.StartedObserved ? "Started" : "CompletedWithoutStartEvent",
                        PostingStack = operation.PostingStack
                    });
            }

            WriteMeasurement("preloadAllPagesAsync", _stopwatch.Elapsed.TotalMilliseconds,
                detail: "Input-priority heartbeat plus Dispatcher.Hooks operation queue/execution timings",
                extra: new
                {
                    DispatcherHeartbeatCount = sortedLags.Length,
                    DispatcherLagAverageMs = sortedLags.Length == 0 ? 0 : Math.Round(sortedLags.Average(), 3),
                    DispatcherLagP95Ms = sortedLags.Length == 0 ? 0 : Math.Round(sortedLags[lagP95Index], 3),
                    DispatcherLagMaxMs = sortedLags.Length == 0 ? 0 : Math.Round(sortedLags[sortedLags.Length - 1], 3),
                    PreloadInitialWaitMs = Math.Round(_initialWaitMs, 3),
                    DispatcherOperationsPosted = postedOperationCount,
                    DispatcherOperationsStarted = startedOperationCount,
                    DispatcherOperationsStartedWithoutPostEvent = startedUnmatchedOperationCount,
                    DispatcherOperationsCompleted = completedOperations.Length,
                    DispatcherOperationsCompletedWithoutPostEvent = completedUnmatchedOperationCount,
                    DispatcherOperationsCompletedWithoutStartEvent = completedWithoutStartCount,
                    DispatcherOperationsAborted = abortedOperationCount,
                    DispatcherOperationsPendingAtEnd = pendingOperationCount,
                    DispatcherOperationSummary = operationSummary
                });
            _activePreloadScope = null;
            Interlocked.Exchange(ref _preloadCompleted, 1);
            TryFlushEventsWhenSampleComplete();
        }
    }

    private static void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Window window || window.GetType().FullName != "Ink_Canvas.Windows.SettingsViews.SettingsWindow") return;
        if (Interlocked.Exchange(ref _windowLoaded, 1) != 0) return;
        WriteEvent("settingsWindowLoaded");
        window.ContentRendered += OnSettingsWindowContentRendered;
    }

    private static void OnSettingsWindowContentRendered(object sender, EventArgs e)
    {
        if (Interlocked.Exchange(ref _windowRendered, 1) == 0)
        {
            WriteEvent("settingsWindowContentRendered");
            TryFlushEventsWhenSampleComplete();
        }
    }

    private static void OnFrameworkElementLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element ||
            element.GetType().FullName != $"Ink_Canvas.Windows.SettingsViews.Pages.{TargetPage}") return;
        if (Interlocked.Exchange(ref _pageLoaded, 1) != 0) return;
        WriteEvent("targetPageLoaded");
        element.LayoutUpdated += OnTargetPageLayoutUpdated;
        CompositionTarget.Rendering += OnRendering;
    }

    private static void OnTargetPageLayoutUpdated(object sender, EventArgs e)
    {
        if (Interlocked.Exchange(ref _pageLayoutUpdated, 1) != 0) return;
        WriteEvent("targetPageFirstLayoutUpdated");
        if (sender is FrameworkElement element) element.LayoutUpdated -= OnTargetPageLayoutUpdated;
    }

    private static void OnRendering(object sender, EventArgs e)
    {
        var frame = Interlocked.Increment(ref _renderingFrames);
        if (frame == 1) WriteEvent("targetPageFirstRendering");
        else if (frame == 2)
        {
            WriteEvent("targetPageSecondRendering");
            CompositionTarget.Rendering -= OnRendering;
            Interlocked.Exchange(ref _targetPageSecondRendering, 1);
            TryFlushEventsWhenSampleComplete();
        }
    }


    private sealed class NavigationItemExpansionSample
    {
        internal readonly Stopwatch Stopwatch = Stopwatch.StartNew();
        internal int LayoutUpdatedCount;
        internal int RenderFrames;
        internal int DescendantLayoutUpdatedCount;
        internal int VisualDescendantCount;
        internal int FrameworkElementDescendantCount;
        internal int NavigationViewItemDescendantCount;
        internal int ItemsRepeaterDescendantCount;
        internal readonly List<FrameworkElement> ObservedElements = new();
        internal EventHandler LayoutUpdatedHandler;
    }

    private static readonly ConditionalWeakTable<NavigationViewItem, object> HookedNavigationItems = new();
    private static readonly ConcurrentDictionary<NavigationViewItem, NavigationItemExpansionSample> ActiveExpansionSamples = new();
    private static int _navigationRenderingHooked;

    private static void OnNavigationViewItemLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not NavigationViewItem item || !HookedNavigationItems.TryGetValue(item, out _))
        {
            if (sender is not NavigationViewItem loadedItem) return;
            HookedNavigationItems.Add(loadedItem, new object());
            var descriptor = DependencyPropertyDescriptor.FromProperty(
                NavigationViewItem.IsExpandedProperty, typeof(NavigationViewItem));
            if (descriptor == null) return;

            descriptor.AddValueChanged(loadedItem, (_, _) => OnNavigationViewItemExpansionChanged(loadedItem));
            loadedItem.LayoutUpdated += (_, _) =>
            {
                if (ActiveExpansionSamples.TryGetValue(loadedItem, out var sample))
                    Interlocked.Increment(ref sample.LayoutUpdatedCount);
            };
        }

        if (Interlocked.Exchange(ref _navigationRenderingHooked, 1) == 0)
            CompositionTarget.Rendering += OnNavigationViewRendering;
    }


    private static void ObserveNavigationVisualSubtree(DependencyObject root, NavigationItemExpansionSample sample)
    {
        int childCount;
        try { childCount = VisualTreeHelper.GetChildrenCount(root); }
        catch { return; }

        for (var index = 0; index < childCount; index++)
        {
            DependencyObject child;
            try { child = VisualTreeHelper.GetChild(root, index); }
            catch { continue; }

            sample.VisualDescendantCount++;
            if (child is FrameworkElement element)
            {
                sample.FrameworkElementDescendantCount++;
                sample.ObservedElements.Add(element);
                element.LayoutUpdated += sample.LayoutUpdatedHandler;
            }
            if (child is NavigationViewItem) sample.NavigationViewItemDescendantCount++;
            if (child is ItemsRepeater) sample.ItemsRepeaterDescendantCount++;
            ObserveNavigationVisualSubtree(child, sample);
        }
    }

    private static void OnNavigationViewItemExpansionChanged(NavigationViewItem item)
    {
        var sample = new NavigationItemExpansionSample();
        sample.LayoutUpdatedHandler = (_, _) => Interlocked.Increment(ref sample.DescendantLayoutUpdatedCount);
        ObserveNavigationVisualSubtree(item, sample);
        ActiveExpansionSamples[item] = sample;
        WriteEvent("navigationViewItemExpansionStarted", detail:
            $"Expanded={item.IsExpanded}; Item={item.Content ?? item.GetType().Name}",
            extra: new
            {
                VisualDescendantCount = sample.VisualDescendantCount,
                FrameworkElementDescendantCount = sample.FrameworkElementDescendantCount,
                NavigationViewItemDescendantCount = sample.NavigationViewItemDescendantCount,
                ItemsRepeaterDescendantCount = sample.ItemsRepeaterDescendantCount
            });
    }

    private static void OnNavigationViewRendering(object sender, EventArgs e)
    {
        foreach (var pair in ActiveExpansionSamples.ToArray())
        {
            var sample = pair.Value;
            if (Interlocked.Increment(ref sample.RenderFrames) < 3) continue;
            if (!ActiveExpansionSamples.TryRemove(pair.Key, out _)) continue;
            foreach (var element in sample.ObservedElements)
                element.LayoutUpdated -= sample.LayoutUpdatedHandler;

            WriteMeasurement("navigationViewItemExpansionSettle",
                sample.Stopwatch.Elapsed.TotalMilliseconds,
                detail: $"Expanded={pair.Key.IsExpanded}; Item={pair.Key.Content ?? pair.Key.GetType().Name}",
                extra: new
                {
                    LayoutUpdatedCount = Volatile.Read(ref sample.LayoutUpdatedCount),
                    DescendantLayoutUpdatedCount = Volatile.Read(ref sample.DescendantLayoutUpdatedCount),
                    VisualDescendantCount = sample.VisualDescendantCount,
                    FrameworkElementDescendantCount = sample.FrameworkElementDescendantCount,
                    NavigationViewItemDescendantCount = sample.NavigationViewItemDescendantCount,
                    ItemsRepeaterDescendantCount = sample.ItemsRepeaterDescendantCount,
                    RenderFramesObserved = sample.RenderFrames,
                    ItemActualHeight = Math.Round(pair.Key.ActualHeight, 3),
                    ItemActualWidth = Math.Round(pair.Key.ActualWidth, 3)
                });
        }
    }

    private static void WriteMeasurement(string name, double durationMs, string detail = null, object extra = null)
    {
        WriteEvent(name + "Completed", durationMs, detail, extra);
    }

    private static void WriteEvent(string name, double? durationMs = null, string detail = null, object extra = null)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(OutputPath)) return;
            var payload = new Dictionary<string, object>
            {
                ["Event"] = name,
                ["ElapsedMilliseconds"] = Math.Round(Clock.Elapsed.TotalMilliseconds, 3),
                ["Page"] = TargetPage,
                ["ProcessId"] = Environment.ProcessId
            };
            if (durationMs.HasValue) payload["DurationMilliseconds"] = Math.Round(durationMs.Value, 3);
            if (!string.IsNullOrEmpty(detail)) payload["Detail"] = detail;
            if (extra != null)
            {
                foreach (var property in extra.GetType().GetProperties())
                    payload[property.Name] = property.GetValue(extra);
            }

            // Never perform synchronous file I/O from a Dispatcher callback. In particular,
            // the Input-priority heartbeat used to append every delayed tick to the JSONL file,
            // which could block the very Dispatcher latency being measured.
            PendingEventLines.Enqueue(JsonSerializer.Serialize(payload));
        }
        catch { /* Instrumentation must never change production behavior. */ }
    }

    private static void TryFlushEventsWhenSampleComplete()
    {
        if (Volatile.Read(ref _windowRendered) == 0 ||
            Volatile.Read(ref _targetPageSecondRendering) == 0 ||
            Volatile.Read(ref _preloadCompleted) == 0 ||
            string.IsNullOrWhiteSpace(OutputPath))
            return;

        if (Interlocked.CompareExchange(ref _eventsFlushScheduled, 1, 0) != 0) return;

        if (!ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                var lines = new List<string>();
                while (PendingEventLines.TryDequeue(out var line))
                    lines.Add(line);

                // This sentinel is written last. The PowerShell harness waits for it before
                // terminating ICC, ensuring that the background file flush has fully finished.
                lines.Add(JsonSerializer.Serialize(new Dictionary<string, object>
                {
                    ["Event"] = "probeEventsFlushed",
                    ["ElapsedMilliseconds"] = Math.Round(Clock.Elapsed.TotalMilliseconds, 3),
                    ["Page"] = TargetPage,
                    ["ProcessId"] = Environment.ProcessId
                }));

                var directory = Path.GetDirectoryName(OutputPath);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.WriteAllLines(OutputPath, lines, new UTF8Encoding(false));
            }
            catch
            {
                Interlocked.Exchange(ref _eventsFlushScheduled, 0);
            }
        }))
        {
            Interlocked.Exchange(ref _eventsFlushScheduled, 0);
        }
    }
}
