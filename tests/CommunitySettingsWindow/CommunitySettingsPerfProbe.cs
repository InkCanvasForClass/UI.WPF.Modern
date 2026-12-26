using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace InkCanvasForClass.CommunitySettingsWindowTest;

internal static class CommunitySettingsPerfProbe
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly string OutputPath =
        Environment.GetEnvironmentVariable("ICC_SETTINGS_PERF_OUTPUT") ?? string.Empty;
    private static readonly string TargetPage =
        Environment.GetEnvironmentVariable("ICC_SETTINGS_PERF_PAGE") ?? "HomePage";

    private static int _initialized;
    private static int _windowLoaded;
    private static int _windowRendered;
    private static int _pageLoaded;
    private static int _pageSettled;

    [ModuleInitializer]
    internal static void ModuleInitialize() => Initialize();

    internal static void Initialize()
    {
        if (Interlocked.Exchange(ref _initialized, 1) != 0 ||
            string.IsNullOrWhiteSpace(OutputPath))
        {
            return;
        }

        EventManager.RegisterClassHandler(
            typeof(Window),
            FrameworkElement.LoadedEvent,
            new RoutedEventHandler(OnWindowLoaded),
            handledEventsToo: true);

        EventManager.RegisterClassHandler(
            typeof(FrameworkElement),
            FrameworkElement.LoadedEvent,
            new RoutedEventHandler(OnFrameworkElementLoaded),
            handledEventsToo: true);

        WriteEvent("probeInitialized");
    }

    private static void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Window window ||
            !string.Equals(
                window.GetType().FullName,
                "Ink_Canvas.Windows.SettingsViews.SettingsWindow",
                StringComparison.Ordinal))
        {
            return;
        }

        if (Interlocked.Exchange(ref _windowLoaded, 1) != 0)
        {
            return;
        }

        WriteEvent("settingsWindowLoaded");
        window.ContentRendered += OnSettingsWindowContentRendered;
    }

    private static void OnSettingsWindowContentRendered(object sender, EventArgs e)
    {
        if (Interlocked.Exchange(ref _windowRendered, 1) == 0)
        {
            WriteEvent("settingsWindowContentRendered");
        }
    }

    private static void OnFrameworkElementLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element ||
            !string.Equals(
                element.GetType().FullName,
                $"Ink_Canvas.Windows.SettingsViews.Pages.{TargetPage}",
                StringComparison.Ordinal))
        {
            return;
        }

        if (Interlocked.Exchange(ref _pageLoaded, 1) != 0)
        {
            return;
        }

        WriteEvent("targetPageLoaded");
        element.Dispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle,
            new Action(() =>
            {
                if (Interlocked.Exchange(ref _pageSettled, 1) == 0)
                {
                    WriteEvent("targetPageSettled");
                }
            }));
    }

    private static void WriteEvent(string name)
    {
        try
        {
            var directory = Path.GetDirectoryName(OutputPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var line = JsonSerializer.Serialize(new
            {
                Event = name,
                ElapsedMilliseconds = Math.Round(Clock.Elapsed.TotalMilliseconds, 3),
                Page = TargetPage,
                ProcessId = Environment.ProcessId
            }) + Environment.NewLine;

            File.AppendAllText(OutputPath, line);
        }
        catch
        {
            // Benchmark instrumentation must never change the behavior of the production window.
        }
    }
}
