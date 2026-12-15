using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using iNKORE.UI.WPF.Modern.Controls;
using Xunit;

namespace iNKORE.UI.WPF.Modern.ControlSmokeTests;

public sealed class ThemeAndControlSmokeTests
{
    [Fact]
    public void Theme_resources_and_public_controls_load_on_sta()
    {
        RunOnSta(VerifyThemeResourcesAndControls);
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
