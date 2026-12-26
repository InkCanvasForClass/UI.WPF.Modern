using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace InkCanvasForClass.CommunitySettingsWindowTest;

internal static class CommunitySettingsPerfProbe
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly string OutputPath = Environment.GetEnvironmentVariable("ICC_SETTINGS_PERF_OUTPUT") ?? string.Empty;
    private static readonly string TargetPage = Environment.GetEnvironmentVariable("ICC_SETTINGS_PERF_PAGE") ?? "HomePage";
    private static int _initialized, _windowLoaded, _windowRendered, _pageLoaded, _pageLayoutUpdated, _renderingFrames;
    private static string _lastPreloadPage = "startup";
    private static readonly object PreloadPageLock = new object();

    [ModuleInitializer]
    internal static void ModuleInitialize() => Initialize();

    internal static void Initialize()
    {
        if (Interlocked.Exchange(ref _initialized, 1) != 0 || string.IsNullOrWhiteSpace(OutputPath)) return;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
            new RoutedEventHandler(OnWindowLoaded), handledEventsToo: true);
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
        var before = CaptureResources(owner as FrameworkElement);
        var stopwatch = Stopwatch.StartNew();
        try { action(); }
        finally
        {
            var after = CaptureResources(owner as FrameworkElement);
            WriteMeasurement("settingsWindowInitializeComponent", stopwatch.Elapsed.TotalMilliseconds,
                detail: "XAML object construction and resource dictionary inventory",
                extra: new
                {
                    ResourceDictionariesBefore = before.DictionaryCount,
                    ResourceDictionariesAfter = after.DictionaryCount,
                    ResourceKeysBefore = before.KeyCount,
                    ResourceKeysAfter = after.KeyCount,
                    ImplicitStylesBefore = before.ImplicitStyleCount,
                    ImplicitStylesAfter = after.ImplicitStyleCount,
                    MergedDictionariesAfter = after.MergedDictionaryCount,
                    ResourceSourcesAfter = string.Join(";", after.Sources)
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
        return new MeasurementScope(name, detail);
    }

    internal static IDisposable BeginPreloadScope()
    {
        SetPreloadAttribution("preload-wait");
        return new PreloadMeasurementScope();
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
        private readonly Stopwatch _stopwatch = Stopwatch.StartNew();
        private readonly Stopwatch _heartbeat = Stopwatch.StartNew();
        private readonly List<double> _dispatcherLags = new List<double>();
        private readonly DispatcherTimer _timer;
        private double _nextTickMs = 16;
        private int _disposed;

        internal PreloadMeasurementScope()
        {
            WriteEvent("preloadAllPagesAsyncStarted");
            _timer = new DispatcherTimer(DispatcherPriority.Input)
            {
                Interval = TimeSpan.FromMilliseconds(16)
            };
            _timer.Tick += OnTick;
            _timer.Start();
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

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            _timer.Stop();
            _timer.Tick -= OnTick;
            SetPreloadAttribution("preload-complete");
            var sorted = _dispatcherLags.OrderBy(value => value).ToArray();
            var p95Index = sorted.Length == 0 ? 0 : (int)Math.Ceiling(sorted.Length * 0.95) - 1;
            WriteMeasurement("preloadAllPagesAsync", _stopwatch.Elapsed.TotalMilliseconds,
                detail: "Dispatcher Input-priority 16ms heartbeat",
                extra: new
                {
                    DispatcherHeartbeatCount = sorted.Length,
                    DispatcherLagAverageMs = sorted.Length == 0 ? 0 : Math.Round(sorted.Average(), 3),
                    DispatcherLagP95Ms = sorted.Length == 0 ? 0 : Math.Round(sorted[p95Index], 3),
                    DispatcherLagMaxMs = sorted.Length == 0 ? 0 : Math.Round(sorted[sorted.Length - 1], 3)
                });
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
        if (Interlocked.Exchange(ref _windowRendered, 1) == 0) WriteEvent("settingsWindowContentRendered");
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
            var directory = Path.GetDirectoryName(OutputPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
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
            File.AppendAllText(OutputPath, JsonSerializer.Serialize(payload) + Environment.NewLine);
        }
        catch { /* Instrumentation must never change production behavior. */ }
    }
}
