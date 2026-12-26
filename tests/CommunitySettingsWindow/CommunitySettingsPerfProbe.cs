using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Media;

namespace InkCanvasForClass.CommunitySettingsWindowTest;

internal static class CommunitySettingsPerfProbe
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly string OutputPath = Environment.GetEnvironmentVariable("ICC_SETTINGS_PERF_OUTPUT") ?? string.Empty;
    private static readonly string TargetPage = Environment.GetEnvironmentVariable("ICC_SETTINGS_PERF_PAGE") ?? "HomePage";
    private static int _initialized, _windowLoaded, _windowRendered, _pageLoaded, _pageLayoutUpdated, _renderingFrames;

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

    private static void OnRendering(object? sender, EventArgs e)
    {
        var frame = Interlocked.Increment(ref _renderingFrames);
        if (frame == 1) WriteEvent("targetPageFirstRendering");
        else if (frame == 2)
        {
            WriteEvent("targetPageSecondRendering");
            CompositionTarget.Rendering -= OnRendering;
        }
    }

    private static void WriteEvent(string name)
    {
        try
        {
            var directory = Path.GetDirectoryName(OutputPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.AppendAllText(OutputPath, JsonSerializer.Serialize(new {
                Event = name, ElapsedMilliseconds = Math.Round(Clock.Elapsed.TotalMilliseconds, 3),
                Page = TargetPage, ProcessId = Environment.ProcessId
            }) + Environment.NewLine);
        }
        catch { /* Instrumentation must never change production behavior. */ }
    }
}
