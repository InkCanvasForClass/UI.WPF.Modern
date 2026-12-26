# Community SettingsWindow integration test

This is a runnable WPF test host for the real settings window in
[InkCanvasForClass/community, branch net6](https://github.com/InkCanvasForClass/community/tree/net6).

It does not copy or recreate SettingsWindow.xaml. The launcher builds the community application while replacing its published
InkCanvasForClass.UI.WPF.Modern package reference with a project reference to this checkout's
source/iNKORE.UI.WPF.Modern.Controls. It then starts the built application with the community app's existing
icc://settings/<PageTag> URI. The production MainWindow creates and navigates the production
Ink_Canvas.Windows.SettingsViews.SettingsWindow.

## Run it

1. Check out the community repository on its net6 branch next to this repository, or select its root folder in the test window.
2. Open and run tests/CommunitySettingsWindow/CommunitySettingsWindowTest.csproj.
3. Choose a settings page and press **Build community/net6 and open the real SettingsWindow**.

The host can also be started with:

~~~powershell
dotnet run --project tests/CommunitySettingsWindow/CommunitySettingsWindowTest.csproj
~~~

The build script uses the .NET SDK and compiles Ink Canvas/InkCanvasForClass.csproj against the current UI.WPF.Modern source.
The local MSBuild override is supplied only for this invocation; it does not edit the community project file or its package lock file.

## Isolation and URI navigation

The community application's Advanced.IsEnableUriScheme setting defaults to false. To use the supported production
URI route without changing a developer's ICC profile, the script copies the build output into a unique folder under
%TEMP%/UI.WPF.Modern/CommunitySettingsWindowTest/, creates a test-only Settings.json that enables URI navigation,
and launches that copy with --skip-mutex-check and icc://settings/<PageTag>.

The installed ICC application, the source build output, and the community repository's tracked files are not modified.
The test copy runs the normal ICC startup path, so the floating canvas and the actual settings window are both created.
Close the test ICC process after inspection; its disposable runtime folder can then be deleted.

For unattended CI, the workflow builds the community application against the checked-out UI.WPF.Modern projects. It does not
attempt to display or interact with the GUI in the hosted runner.
