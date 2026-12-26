using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Forms = System.Windows.Forms;

namespace CommunitySettingsWindowTest;

public partial class MainWindow : Window
{
    private readonly string? _uiRepositoryRoot;

    public MainWindow()
    {
        InitializeComponent();

        _uiRepositoryRoot = FindUiRepositoryRoot(AppContext.BaseDirectory);
        CommunityRootTextBox.Text = FindCommunityRepositoryRoot(_uiRepositoryRoot);
    }

    private void BrowseCommunityRoot_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new Forms.FolderBrowserDialog
        {
            Description = "Select the InkCanvasForClass/community repository root",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false
        };

        var currentPath = CommunityRootTextBox.Text.Trim();
        if (Directory.Exists(currentPath))
        {
            dialog.SelectedPath = currentPath;
        }

        if (dialog.ShowDialog() == Forms.DialogResult.OK)
        {
            CommunityRootTextBox.Text = dialog.SelectedPath;
        }
    }

    private async void BuildAndOpen_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_uiRepositoryRoot))
        {
            SetStatus("Could not locate iNKORE.UI.WPF.Modern.sln above this test project.");
            return;
        }

        var communityRoot = CommunityRootTextBox.Text.Trim();
        if (!Directory.Exists(communityRoot) ||
            !File.Exists(Path.Combine(communityRoot, "Ink Canvas", "InkCanvasForClass.csproj")))
        {
            SetStatus("Select the root folder of InkCanvasForClass/community. It must contain 'Ink Canvas/InkCanvasForClass.csproj'.");
            return;
        }

        var selectedPage = PageTagComboBox.SelectedItem as ComboBoxItem;
        var pageTag = selectedPage?.Tag as string;
        if (string.IsNullOrWhiteSpace(pageTag))
        {
            SetStatus("Select a valid SettingsWindow page.");
            return;
        }

        if (!int.TryParse(IterationsTextBox.Text.Trim(), out var iterations) ||
            iterations < 1 || iterations > 10)
        {
            SetStatus("Measured runs must be an integer between 1 and 10.");
            return;
        }

        var scriptPath = Path.Combine(
            _uiRepositoryRoot,
            "tests",
            "CommunitySettingsWindow",
            "Build-CommunitySettings.ps1");

        if (!File.Exists(scriptPath))
        {
            SetStatus($"Build script was not found: {scriptPath}");
            return;
        }

        BuildAndOpenButton.IsEnabled = false;
        SetStatus($"Building official NuGet and repository-source variants, then measuring {iterations} fresh processes each. Results are saved under the repository artifacts folder.");

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                WorkingDirectory = _uiRepositoryRoot,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            startInfo.ArgumentList.Add("-NoLogo");
            startInfo.ArgumentList.Add("-NoProfile");
            startInfo.ArgumentList.Add("-ExecutionPolicy");
            startInfo.ArgumentList.Add("Bypass");
            startInfo.ArgumentList.Add("-File");
            startInfo.ArgumentList.Add(scriptPath);
            startInfo.ArgumentList.Add("-CommunityRoot");
            startInfo.ArgumentList.Add(communityRoot);
            startInfo.ArgumentList.Add("-PageTag");
            startInfo.ArgumentList.Add(pageTag);
            startInfo.ArgumentList.Add("-Mode");
            startInfo.ArgumentList.Add("Compare");
            startInfo.ArgumentList.Add("-Iterations");
            startInfo.ArgumentList.Add(iterations.ToString(System.Globalization.CultureInfo.InvariantCulture));

            var settingKey = SettingKeyTextBox.Text.Trim();
            if (!string.IsNullOrEmpty(settingKey))
            {
                startInfo.ArgumentList.Add("-SettingKey");
                startInfo.ArgumentList.Add(settingKey);
            }

            using var process = new Process { StartInfo = startInfo };
            if (!process.Start())
            {
                SetStatus("PowerShell did not start.");
                return;
            }

            var standardOutputTask = process.StandardOutput.ReadToEndAsync();
            var standardErrorTask = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();

            var standardOutput = await standardOutputTask;
            var standardError = await standardErrorTask;
            var combinedOutput = string.Join(
                Environment.NewLine,
                new[] { standardOutput.Trim(), standardError.Trim() }.Where(value => !string.IsNullOrEmpty(value)));

            if (process.ExitCode == 0)
            {
                SetStatus(string.IsNullOrWhiteSpace(combinedOutput)
                    ? "The performance comparison completed."
                    : $"The performance comparison completed.{Environment.NewLine}{Tail(combinedOutput, 24)}");
            }
            else
            {
                SetStatus($"Build or launch failed (exit code {process.ExitCode}).{Environment.NewLine}{Tail(combinedOutput, 28)}");
            }
        }
        catch (Exception ex)
        {
            SetStatus($"Could not build or launch the community SettingsWindow: {ex}");
        }
        finally
        {
            BuildAndOpenButton.IsEnabled = true;
        }
    }

    private void SetStatus(string message)
    {
        StatusTextBlock.Text = message;
    }

    private static string Tail(string value, int lineCount)
    {
        var lines = value.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(Environment.NewLine, lines.TakeLast(lineCount));
    }

    private static string? FindUiRepositoryRoot(string startDirectory)
    {
        var directory = new DirectoryInfo(startDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "iNKORE.UI.WPF.Modern.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return null;
    }

    private static string FindCommunityRepositoryRoot(string? uiRepositoryRoot)
    {
        var configuredRoot = Environment.GetEnvironmentVariable("ICC_COMMUNITY_ROOT");
        if (!string.IsNullOrWhiteSpace(configuredRoot) && Directory.Exists(configuredRoot))
        {
            return configuredRoot;
        }

        if (string.IsNullOrWhiteSpace(uiRepositoryRoot))
        {
            return string.Empty;
        }

        var candidates = new[]
        {
            Path.Combine(Directory.GetParent(uiRepositoryRoot)?.FullName ?? uiRepositoryRoot, "community"),
            Path.Combine(uiRepositoryRoot, "community")
        };

        return candidates.FirstOrDefault(candidate =>
            File.Exists(Path.Combine(candidate, "Ink Canvas", "InkCanvasForClass.csproj"))) ?? candidates[0];
    }
}
