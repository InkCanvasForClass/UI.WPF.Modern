using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ListViewPerformance;

public partial class MainWindow : Window
{
    public ObservableCollection<BenchmarkItem> BaselineItems { get; } = new();
    public ObservableCollection<BenchmarkItem> ModernItems { get; } = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = this;
    }

    private async void RunComparison_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button) button.IsEnabled = false;
        try
        {
            var count = int.Parse((string)((ComboBoxItem)ItemCountBox.SelectedItem).Tag);
            BaselineItems.Clear();
            ModernItems.Clear();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            var items = CreateItems(count);
            var baselineWatch = Stopwatch.StartNew();
            foreach (var item in items) BaselineItems.Add(item);
            await WaitForLayoutAsync(BaselineList);
            baselineWatch.Stop();
            var baselineContainers = CountRealizedItems(BaselineList);

            var modernWatch = Stopwatch.StartNew();
            foreach (var item in items) ModernItems.Add(item);
            await WaitForLayoutAsync(ModernList);
            modernWatch.Stop();
            var modernContainers = CountRealizedItems(ModernList);

            var report = new StringBuilder();
            report.AppendLine($"Items: {count:N0}");
            report.AppendLine($"WPF baseline: {baselineWatch.Elapsed.TotalMilliseconds:N1} ms; realized containers: {baselineContainers:N0}");
            report.AppendLine($"Modern style: {modernWatch.Elapsed.TotalMilliseconds:N1} ms; realized containers: {modernContainers:N0}");
            report.AppendLine($"Managed heap after both lists are populated: {GC.GetTotalMemory(false) / 1024d / 1024d:N1} MiB");
            report.AppendLine("Note: timings include ObservableCollection population and the first dispatcher layout pass; run several times and compare medians.");
            ResultsText.Text = report.ToString();
            StatusText.Text = "Completed";
        }
        catch (Exception ex)
        {
            ResultsText.Text = ex.ToString();
            StatusText.Text = "Failed";
        }
        finally
        {
            if (sender is Button runButton) runButton.IsEnabled = true;
        }
    }

    private async void AppendItems_Click(object sender, RoutedEventArgs e)
    {
        var start = Math.Max(BaselineItems.Count, ModernItems.Count);
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < 1000; i++)
        {
            var item = CreateItem(start + i);
            BaselineItems.Add(item);
            ModernItems.Add(item);
        }
        await WaitForLayoutAsync(ModernList);
        watch.Stop();
        StatusText.Text = $"Appended 1,000 items in {watch.Elapsed.TotalMilliseconds:N1} ms";
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        BaselineItems.Clear();
        ModernItems.Clear();
        ResultsText.Clear();
        StatusText.Text = "Cleared";
    }

    private static List<BenchmarkItem> CreateItems(int count)
    {
        var items = new List<BenchmarkItem>(count);
        for (var i = 0; i < count; i++) items.Add(CreateItem(i));
        return items;
    }

    private static BenchmarkItem CreateItem(int index) =>
        new(index, $"Synthetic row {index:N0} — representative text for measuring ListView item template cost.");

    private static Task WaitForLayoutAsync(FrameworkElement element)
    {
        var completion = new TaskCompletionSource<bool>();
        element.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            element.UpdateLayout();
            element.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => completion.SetResult(true)));
        }));
        return completion.Task;
    }

    private static int CountRealizedItems(ItemsControl itemsControl)
    {
        var count = 0;
        for (var i = 0; i < itemsControl.Items.Count; i++)
        {
            if (itemsControl.ItemContainerGenerator.ContainerFromIndex(i) is not null) count++;
        }
        return count;
    }
}

public sealed record BenchmarkItem(int Id, string Description);
