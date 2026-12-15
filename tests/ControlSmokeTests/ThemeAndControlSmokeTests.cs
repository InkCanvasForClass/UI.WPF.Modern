using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using iNKORE.UI.WPF.Modern.Controls;
using Xunit;

namespace iNKORE.UI.WPF.Modern.ControlSmokeTests;

public sealed class ThemeAndControlSmokeTests
{
    [Fact]
    public void Theme_resources_and_public_controls_load_on_sta()
    {
        RunOnSta(() =>
        {
            VerifyThemeResourcesAndControls();
            VerifyWheelAtBoundaryBubblesWithoutStickingAnimation();
        });
    }

    private static void VerifyThemeResourcesAndControls()
    {
        var application = Application.Current ?? new Application();
        application.ShutdownMode = ShutdownMode.OnExplicitShutdown;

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
            typeof(ListView),
            typeof(Menu),
            typeof(MenuItem),
            typeof(PasswordBox),
            typeof(ProgressBar),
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
