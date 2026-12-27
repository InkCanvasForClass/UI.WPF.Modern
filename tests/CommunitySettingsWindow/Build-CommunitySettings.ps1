[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$CommunityRoot,
    [string]$PageTag = "HomePage",
    [string]$SettingKey = "",
    [ValidateSet("Compare", "Official", "Source")]
    [string]$Mode = "Compare",
    [ValidateRange(1, 10)]
    [int]$Iterations = 3,
    [string]$OfficialVersion = "latest"
)

$ErrorActionPreference = "Stop"

function Write-Step([string]$Message) {
    Write-Output ""
    Write-Output "==> $Message"
}

function Resolve-OfficialPackageVersion([string]$RequestedVersion) {
    if ($RequestedVersion -ne "latest") { return $RequestedVersion }

    $index = Invoke-RestMethod -Uri "https://api.nuget.org/v3-flatcontainer/inkore.ui.wpf.modern/index.json" -TimeoutSec 30
    $stable = @($index.versions | Where-Object { $_ -notmatch "-" } | ForEach-Object {
        try { [pscustomobject]@{ Text = $_; Parsed = [version]$_ } } catch { $null }
    } | Where-Object { $_ } | Sort-Object Parsed -Descending)

    if ($stable.Count -eq 0) { throw "NuGet returned no stable iNKORE.UI.WPF.Modern version." }
    return $stable[0].Text
}

function Invoke-CommunityBuild([string]$Variant, [string]$Destination) {
    Write-Step "Restore community/net6 with $Variant UI.WPF.Modern"
    $properties = @(
        "-p:UIWPFModernRoot=$uiRepositoryRoot",
        "-p:UIWPFModernTestMode=$Variant",
        "-p:UIWPFModernOfficialVersion=$resolvedOfficialVersion",
        "-p:UIWPFModernPerfInstrumentation=true",
        "-p:CustomAfterMicrosoftCommonTargets=$targetsPath",
        "-p:RestorePackagesWithLockFile=true",
        "-p:RestoreLockedMode=false"
    )

    $restoreArguments = @("restore", $projectPath) + $properties
    & dotnet $restoreArguments
    if ($LASTEXITCODE -ne 0) { throw "Restore for '$Variant' failed: $LASTEXITCODE" }

    Write-Step "Build production community/net6 with $Variant UI.WPF.Modern"
    $buildArguments = @($projectPath, "/m", "/p:Configuration=Debug", "/p:Platform=AnyCPU", "/p:Restore=false", "/verbosity:minimal") + $properties
    & msbuild $buildArguments
    if ($LASTEXITCODE -ne 0) { throw "Build for '$Variant' failed: $LASTEXITCODE" }

    $exe = Join-Path $CommunityRoot "Ink Canvas\bin\Debug\AnyCPU\net6.0-windows10.0.19041.0\InkCanvasForClass.exe"
    if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw "Expected AnyCPU executable was not generated: $exe" }

    if (Test-Path -LiteralPath $Destination) { Remove-Item -LiteralPath $Destination -Recurse -Force }
    New-Item -ItemType Directory -Path $Destination -Force | Out-Null
    Get-ChildItem -LiteralPath (Split-Path -Parent $exe) -Force | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $Destination -Recurse -Force
    }
    if (-not (Test-Path -LiteralPath (Join-Path $Destination "InkCanvasForClass.exe"))) {
        throw "The $Variant runtime copy is missing InkCanvasForClass.exe."
    }
    Write-Output "Copied $Variant runtime to $Destination"
}

function Install-SettingsWindowInstrumentation {
    $script:settingsWindowSourcePath = Join-Path $CommunityRoot "Ink Canvas\Windows\SettingsViews\SettingsWindow.xaml.cs"
    if (-not (Test-Path -LiteralPath $script:settingsWindowSourcePath -PathType Leaf)) { throw "Could not find production SettingsWindow source." }
    $script:originalSettingsWindowSourceBytes = [System.IO.File]::ReadAllBytes($script:settingsWindowSourcePath)
    $source = [System.IO.File]::ReadAllText($script:settingsWindowSourcePath).Replace(([string][char]13 + [char]10), [string][char]10)
    $nl = [string][char]10
    $replacements = @(
        @{ Old = "            InitializeComponent();"; New = '            global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.MeasureInitializeComponent(this, InitializeComponent);' },
        @{ Old = "        public void NavigateToPage(string pageTag, Ink_Canvas.Plugins.PluginInfo pluginInfo = null)" + $nl + "        {"; New = "        public void NavigateToPage(string pageTag, Ink_Canvas.Plugins.PluginInfo pluginInfo = null)" + $nl + "        {" + $nl + '            using var __settingsPerfScope = global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("navigateToPage", pageTag);' },
        @{ Old = "                    cachedPage = Activator.CreateInstance(pageType);"; New = '                    using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("navigatePageCreate", pageTag))' + $nl + "                    {" + $nl + "                        cachedPage = Activator.CreateInstance(pageType);" + $nl + "                    }" },
        @{ Old = "        private void OnRootFrameNavigated(object sender, NavigationEventArgs e)" + $nl + "        {"; New = "        private void OnRootFrameNavigated(object sender, NavigationEventArgs e)" + $nl + "        {" + $nl + '            using var __settingsPerfScope = global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("onRootFrameNavigated", (e.Content?.GetType().Name ?? "unknown") + "|isNavigating=" + _isNavigating);' },
        @{ Old = "                SetMaxSizeAndCenter();"; New = '                using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("startupSetMaxSizeAndCenter"))' + $nl + "                {" + $nl + "                    SetMaxSizeAndCenter();" + $nl + "                }" },
        @{ Old = "                RegisterDpiChangedListener();"; New = '                using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("startupRegisterDpiChangedListener"))' + $nl + "                {" + $nl + "                    RegisterDpiChangedListener();" + $nl + "                }" },
        @{ Old = '                        NavigateToPage("HomePage");'; New = '                        using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("startupNavigateHomePage"))' + $nl + "                        {" + $nl + '                            NavigateToPage("HomePage");' + $nl + "                        }" },
        @{ Old = "                        LoadPluginSettingsPages();"; New = '                        using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("startupLoadPluginSettingsPages"))' + $nl + "                        {" + $nl + "                            LoadPluginSettingsPages();" + $nl + "                        }" },
        @{ Old = "                        UpdateUpdateBadgeVisibility();"; New = '                        using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("startupUpdateUpdateBadgeVisibility"))' + $nl + "                        {" + $nl + "                            UpdateUpdateBadgeVisibility();" + $nl + "                        }" },
        @{ Old = "                        UpdateAnnouncementUnreadBadge();"; New = '                        using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("startupUpdateAnnouncementUnreadBadge"))' + $nl + "                        {" + $nl + "                            UpdateAnnouncementUnreadBadge();" + $nl + "                        }" },
        @{ Old = "                        Ink_Canvas.Helpers.LocalizationHelper.BindToggleSwitchesInWindow(this);"; New = '                        using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("startupBindToggleSwitchLocalization"))' + $nl + "                        {" + $nl + "                            Ink_Canvas.Helpers.LocalizationHelper.BindToggleSwitchesInWindow(this);" + $nl + "                        }" },
        @{ Old = "                rootFrame.Navigate(cachedPage);"; New = '                using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("navigateFrame", pageTag))' + $nl + "                {" + $nl + "                    rootFrame.Navigate(cachedPage);" + $nl + "                }" },
        @{ Old = "        private async System.Threading.Tasks.Task PreloadAllPagesAsync()" + $nl + "        {"; New = "        private async System.Threading.Tasks.Task PreloadAllPagesAsync()" + $nl + "        {" + $nl + '            using var __settingsPerfScope = global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginPreloadScope();' },
        @{ Old = "            await System.Threading.Tasks.Task.Delay(1000);"; New = "            await System.Threading.Tasks.Task.Delay(1000);" + $nl + '            global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.MarkPreloadWaitCompleted();' },
        @{ Old = "                            var page = Activator.CreateInstance(type);" + $nl + "                            _pages[tag] = page;"; New = '                            using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginPreloadPageScope(tag, type))' + $nl + "                            {" + $nl + "                                var page = Activator.CreateInstance(type);" + $nl + "                                _pages[tag] = page;" + $nl + "                            }" }
    )
    foreach ($replacement in $replacements) {
        if (-not $source.Contains($replacement.Old)) { throw "Instrumentation anchor not found: $($replacement.Old.Split([char]10)[0])" }
        $source = $source.Replace($replacement.Old, $replacement.New)
    }
    [System.IO.File]::WriteAllText($script:settingsWindowSourcePath, $source, [System.Text.UTF8Encoding]::new($false))

    # Attribute the remaining ToolbarPage DataBindEngine work to the two likely entry points:
    # constructing its XAML tree and resolving the AvailableItems ItemsSource binding.
    $script:toolbarPageSourcePath = Join-Path $CommunityRoot "Ink Canvas\Windows\SettingsViews\Pages\ToolbarPage.xaml.cs"
    if (-not (Test-Path -LiteralPath $script:toolbarPageSourcePath -PathType Leaf)) { throw "Could not find production ToolbarPage source." }
    $script:originalToolbarPageSourceBytes = [System.IO.File]::ReadAllBytes($script:toolbarPageSourcePath)
    $toolbarSource = [System.IO.File]::ReadAllText($script:toolbarPageSourcePath).Replace(([string][char]13 + [char]10), [string][char]10)
    $toolbarReplacements = @(
        @{
            Old = "        public IReadOnlyList<IToolbarItem> AvailableItems => ToolbarRegistry.Discover()" + $nl + '            .Where(i => i.Id != "builtin.videoBooth")' + $nl + "            .ToList();"
            New = "        public IReadOnlyList<IToolbarItem> AvailableItems" + $nl + "        {" + $nl + "            get" + $nl + "            {" + $nl + '                using var __settingsPerfScope = global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("toolbarAvailableItems");' + $nl + "                return ToolbarRegistry.Discover()" + $nl + '                    .Where(i => i.Id != "builtin.videoBooth")' + $nl + "                    .ToList();" + $nl + "            }" + $nl + "        }"
        },
        @{
            Old = "            GroupDropHandler = new GroupChildrenDropHandler(this);" + $nl + "            InitializeComponent();" + $nl + "            DataContext = this;"
            New = "            GroupDropHandler = new GroupChildrenDropHandler(this);" + $nl + '            using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("toolbarInitializeComponent"))' + $nl + "            {" + $nl + "                InitializeComponent();" + $nl + "            }" + $nl + '            using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("toolbarSetDataContext"))' + $nl + "            {" + $nl + "                DataContext = this;" + $nl + "            }"
        }
    )
    foreach ($replacement in $toolbarReplacements) {
        if (-not $toolbarSource.Contains($replacement.Old)) { throw "ToolbarPage instrumentation anchor not found: $($replacement.Old.Split([char]10)[0])" }
        $toolbarSource = $toolbarSource.Replace($replacement.Old, $replacement.New)
    }
    [System.IO.File]::WriteAllText($script:toolbarPageSourcePath, $toolbarSource, [System.Text.UTF8Encoding]::new($false))

    # Attribute startup work that overlaps SettingsWindow's initial one-second preload wait.
    $script:appSourcePath = Join-Path $CommunityRoot "Ink Canvas\App.xaml.cs"
    if (-not (Test-Path -LiteralPath $script:appSourcePath -PathType Leaf)) { throw "Could not find production App source." }
    $script:originalAppSourceBytes = [System.IO.File]::ReadAllBytes($script:appSourcePath)
    $appSource = [System.IO.File]::ReadAllText($script:appSourcePath).Replace(([string][char]13 + [char]10), [string][char]10)
    $appReplacements = @(
        @{
            Old = "                    await IACoreDllExtractor.ExtractIACoreDllsAsync();"
            New = '                    using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("startupDeferredIACoreExtraction"))' + $nl + "                    {" + $nl + "                        await IACoreDllExtractor.ExtractIACoreDllsAsync();" + $nl + "                    }"
        },
        @{
            Old = "                        bool ipcStarted = IpcIACoreClient.Instance.Start();"
            New = '                        bool ipcStarted;' + $nl + '                        using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("startupDeferredIpcHelperStart"))' + $nl + "                        {" + $nl + "                            ipcStarted = IpcIACoreClient.Instance.Start();" + $nl + "                        }"
        },
        @{
            Old = "                    FileAssociationManager.RegisterFileAssociation();" + $nl + "                    FileAssociationManager.ShowFileAssociationStatus();"
            New = '                    using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("startupDeferredFileAssociation"))' + $nl + "                    {" + $nl + "                        FileAssociationManager.RegisterFileAssociation();" + $nl + "                        FileAssociationManager.ShowFileAssociationStatus();" + $nl + "                    }"
        },
        @{
            Old = "                    FileAssociationManager.StartIpcListener();"
            New = '                    using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("startupDeferredIpcListener"))' + $nl + "                    {" + $nl + "                        FileAssociationManager.StartIpcListener();" + $nl + "                    }"
        },
        @{
            Old = "                    Helpers.UploadHelper.Initialize();"
            New = '                    using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("startupDeferredUploadHelper"))' + $nl + "                    {" + $nl + "                        Helpers.UploadHelper.Initialize();" + $nl + "                    }"
        },
        @{
            Old = "                    PluginManager.Instance.InitializeAdvancedServices(PluginMarketService.Instance);" + $nl + "                    await PluginManager.Instance.LoadAllAsync();"
            New = '                    using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("startupDeferredPluginServiceInit"))' + $nl + "                    {" + $nl + "                        PluginManager.Instance.InitializeAdvancedServices(PluginMarketService.Instance);" + $nl + "                    }" + $nl + '                    using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("startupDeferredPluginLoad"))' + $nl + "                    {" + $nl + "                        await PluginManager.Instance.LoadAllAsync();" + $nl + "                    }"
        },
        @{
            Old = "                    await Dispatcher.InvokeAsync(() =>" + $nl + "                    {" + $nl + "                        if (Current.MainWindow is MainWindow window)" + $nl + "                            window.RebuildToolbar();" + $nl + "                    }, DispatcherPriority.Loaded);"
            New = '                    using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("startupDeferredToolbarRebuild"))' + $nl + "                    {" + $nl + "                        await Dispatcher.InvokeAsync(() =>" + $nl + "                        {" + $nl + "                            if (Current.MainWindow is MainWindow window)" + $nl + "                                window.RebuildToolbar();" + $nl + "                        }, DispatcherPriority.Loaded);" + $nl + "                    }"
        },
        @{
            Old = "                    DeviceIdentifier.RecordAppLaunch();" + $nl + "                    var systemVersion = DeviceIdentifier.GetSystemVersion();"
            New = '                    using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("startupDeferredTelemetry"))' + $nl + "                    {" + $nl + "                        DeviceIdentifier.RecordAppLaunch();" + $nl + "                        var systemVersion = DeviceIdentifier.GetSystemVersion();" + $nl + "                        LogHelper.WriteLogToFile($" + '"App | 系统版本: {systemVersion}"' + ");" + $nl + "                        LogHelper.WriteLogToFile($" + '"App | 设备ID: {DeviceIdentifier.GetDeviceId()}"' + ");" + $nl + "                        LogHelper.WriteLogToFile($" + '"App | 使用频率: {DeviceIdentifier.GetUsageFrequency()}"' + ");" + $nl + "                        LogHelper.WriteLogToFile($" + '"App | 更新优先级: {DeviceIdentifier.GetUpdatePriority()}"' + ");" + $nl + "                    }"
        }
    )
    foreach ($replacement in $appReplacements) {
        if (-not $appSource.Contains($replacement.Old)) { throw "App startup instrumentation anchor not found: $($replacement.Old.Split([char]10)[0])" }
        $appSource = $appSource.Replace($replacement.Old, $replacement.New)
    }
    [System.IO.File]::WriteAllText($script:appSourcePath, $appSource, [System.Text.UTF8Encoding]::new($false))

    $script:uriHandlerSourcePath = Join-Path $CommunityRoot "Ink Canvas\MainWindow_cs\MW_UriHandler.cs"
    if (-not (Test-Path -LiteralPath $script:uriHandlerSourcePath -PathType Leaf)) { throw "Could not find production URI handler source." }
    $script:originalUriHandlerSourceBytes = [System.IO.File]::ReadAllBytes($script:uriHandlerSourcePath)
    $uriSource = [System.IO.File]::ReadAllText($script:uriHandlerSourcePath).Replace(([string][char]13 + [char]10), [string][char]10)
    $uriReplacements = @(
        @{
            Old = "                                ni.IsExpanded = true;"
            New = '                                using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("startupUriExpandNavigationGroup"))' + $nl + "                                {" + $nl + "                                    ni.IsExpanded = true;" + $nl + "                                }"
        },
        @{
            Old = "                    navView.SelectedItem = navItem;"
            New = '                    using (global::InkCanvasForClass.CommunitySettingsWindowTest.CommunitySettingsPerfProbe.BeginScope("startupUriSelectNavigationItem"))' + $nl + "                    {" + $nl + "                        navView.SelectedItem = navItem;" + $nl + "                    }"
        }
    )
    foreach ($replacement in $uriReplacements) {
        if (-not $uriSource.Contains($replacement.Old)) { throw "URI startup instrumentation anchor not found: $($replacement.Old.Split([char]10)[0])" }
        $uriSource = $uriSource.Replace($replacement.Old, $replacement.New)
    }
    [System.IO.File]::WriteAllText($script:uriHandlerSourcePath, $uriSource, [System.Text.UTF8Encoding]::new($false))
    Write-Output "Temporarily instrumented SettingsWindow, ToolbarPage, App deferred startup, and URI navigation; all originals will be restored in finally."
}

function Read-PerfEvents([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return @() }
    $items = @()
    foreach ($line in Get-Content -LiteralPath $Path -ErrorAction SilentlyContinue) {
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        try { $items += ($line | ConvertFrom-Json) } catch { }
    }
    return $items
}

function Invoke-SettingsWindowSample([string]$Variant, [int]$Iteration) {
    $runtimeRoot = Join-Path $runtimeBase ("{0}-{1}" -f $Variant, $Iteration)
    New-Item -ItemType Directory -Path $runtimeRoot -Force | Out-Null
    Get-ChildItem -LiteralPath $variantRuntimeRoots[$Variant] -Force | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $runtimeRoot -Recurse -Force
    }

    # net6 stores user settings under Configs/Settings.json (not beside the executable).
    $configDirectory = Join-Path $runtimeRoot "Configs"
    New-Item -ItemType Directory -Path $configDirectory -Force | Out-Null
    [System.IO.File]::WriteAllText(
        (Join-Path $configDirectory "Settings.json"),
        '{"advanced":{"isEnableUriScheme":true},"startup":{"hasShownOobe":true}}',
        [System.Text.UTF8Encoding]::new($false))

    $eventsPath = Join-Path $runtimeRoot "settings-performance.jsonl"
    $exe = Join-Path $runtimeRoot "InkCanvasForClass.exe"
    $uri = "icc://settings/$PageTag"
    if (-not [string]::IsNullOrWhiteSpace($SettingKey)) {
        $uri += "?key=$([Uri]::EscapeDataString($SettingKey))"
    }

    $oldOutput = $env:ICC_SETTINGS_PERF_OUTPUT
    $oldPage = $env:ICC_SETTINGS_PERF_PAGE
    $env:ICC_SETTINGS_PERF_OUTPUT = $eventsPath
    $env:ICC_SETTINGS_PERF_PAGE = $PageTag
    $process = $null

    try {
        $startInfo = [System.Diagnostics.ProcessStartInfo]::new()
        $startInfo.FileName = $exe
        $startInfo.WorkingDirectory = $runtimeRoot
        $startInfo.UseShellExecute = $false
        $startInfo.CreateNoWindow = $false
        $startInfo.ArgumentList.Add("--skip-mutex-check")
        $startInfo.ArgumentList.Add($uri)
        $startInfo.Environment["ICC_SETTINGS_PERF_OUTPUT"] = $eventsPath
        $startInfo.Environment["ICC_SETTINGS_PERF_PAGE"] = $PageTag
        $process = [System.Diagnostics.Process]::Start($startInfo)
        if ($null -eq $process) { throw "Failed to start the $Variant ICC process." }

        $deadline = [DateTime]::UtcNow.AddSeconds(240)
        $events = @()

        while ([DateTime]::UtcNow -lt $deadline) {
            Start-Sleep -Milliseconds 250
            $events = @(Read-PerfEvents -Path $eventsPath)
            if (($events.Event -contains "targetPageSecondRendering") -and
                ($events.Event -contains "settingsWindowContentRendered") -and
                ($events.Event -contains "preloadAllPagesAsyncCompleted") -and
                ($events.Event -contains "probeEventsFlushed")) { break }

            $process.Refresh()
            if ($process.HasExited) {
                throw "$Variant ICC exited with code $($process.ExitCode) before '$PageTag' loaded. Runtime: $runtimeRoot"
            }
        }

        if ($events.Event -notcontains "probeInitialized") {
            $observed = ($events | ForEach-Object { $_.Event }) -join ", "
            throw "The ICC startup probe did not initialize for $Variant. Events: [$observed]. Runtime: $runtimeRoot"
        }
        if ($events.Event -notcontains "targetPageSecondRendering" -or
            $events.Event -notcontains "preloadAllPagesAsyncCompleted" -or
            $events.Event -notcontains "probeEventsFlushed") {
            $observed = ($events | ForEach-Object { $_.Event }) -join ", "
            throw "Timed out waiting for page render, preload completion, and buffered event flush for '$PageTag' in $Variant ICC. Events: [$observed]. Runtime: $runtimeRoot"
        }

        $times = @{}
        foreach ($event in $events) { $times[$event.Event] = [double]$event.ElapsedMilliseconds }
        foreach ($name in @("settingsWindowLoaded", "settingsWindowContentRendered", "targetPageLoaded", "targetPageFirstLayoutUpdated", "targetPageFirstRendering", "targetPageSecondRendering")) {
            if (-not $times.ContainsKey($name)) { throw "Probe did not record '$name' for $Variant." }
        }

        $initializeMeasurement = $events | Where-Object Event -eq "settingsWindowInitializeComponentCompleted" | Select-Object -First 1
        $navigateMeasurement = $events | Where-Object Event -eq "navigateToPageCompleted" | Select-Object -First 1
        $rootFrameMeasurements = @($events | Where-Object Event -eq "onRootFrameNavigatedCompleted")
        $rootFrameFull = $rootFrameMeasurements | Where-Object { $_.Detail -match "isNavigating=False" } | Select-Object -First 1
        if ($null -eq $rootFrameFull -and $rootFrameMeasurements.Count -gt 0) { $rootFrameFull = $rootFrameMeasurements | Select-Object -First 1 }
        $preloadMeasurement = $events | Where-Object Event -eq "preloadAllPagesAsyncCompleted" | Select-Object -First 1
        foreach ($required in @(
            @{ Name = "settingsWindowInitializeComponentCompleted"; Value = $initializeMeasurement },
            @{ Name = "navigateToPageCompleted"; Value = $navigateMeasurement },
            @{ Name = "onRootFrameNavigatedCompleted"; Value = $rootFrameFull },
            @{ Name = "preloadAllPagesAsyncCompleted"; Value = $preloadMeasurement }
        )) { if ($null -eq $required.Value) { throw "Probe did not record '$($required.Name)' for $Variant." } }

        $rawPath = Join-Path $artifactsRoot ("{0}-{1}-events.jsonl" -f $Variant, $Iteration)
        Copy-Item -LiteralPath $eventsPath -Destination $rawPath -Force

        return [pscustomobject]@{
            Variant = $Variant
            Iteration = $Iteration
            PageTag = $PageTag
            SettingsWindowLoadedMs = $times["settingsWindowLoaded"]
            SettingsWindowContentRenderedMs = $times["settingsWindowContentRendered"]
            TargetPageLoadedMs = $times["targetPageLoaded"]
            TargetPageFirstLayoutUpdatedMs = $times["targetPageFirstLayoutUpdated"]
            TargetPageFirstRenderingMs = $times["targetPageFirstRendering"]
            PageLoadedToFirstLayoutMs = [Math]::Round($times["targetPageFirstLayoutUpdated"] - $times["targetPageLoaded"], 3)
            PageLoadedToFirstRenderingMs = [Math]::Round($times["targetPageFirstRendering"] - $times["targetPageLoaded"], 3)
            InitializeComponentMs = [double]$initializeMeasurement.DurationMilliseconds
            ResourceInventoryBeforeCaptureMs = [double]$initializeMeasurement.ResourceInventoryBeforeCaptureMs
            ResourceInventoryAfterCaptureMs = [double]$initializeMeasurement.ResourceInventoryAfterCaptureMs
            NavigateToPageMs = [double]$navigateMeasurement.DurationMilliseconds
            OnRootFrameNavigatedMs = [double]$rootFrameFull.DurationMilliseconds
            OnRootFrameNavigatedDetail = [string]$rootFrameFull.Detail
            OnRootFrameNavigatedCallCount = $rootFrameMeasurements.Count
            PreloadAllPagesAsyncMs = [double]$preloadMeasurement.DurationMilliseconds
            PreloadDispatcherHeartbeatCount = [int]$preloadMeasurement.DispatcherHeartbeatCount
            PreloadDispatcherLagAverageMs = [double]$preloadMeasurement.DispatcherLagAverageMs
            PreloadDispatcherLagP95Ms = [double]$preloadMeasurement.DispatcherLagP95Ms
            PreloadDispatcherLagMaxMs = [double]$preloadMeasurement.DispatcherLagMaxMs
            NavigatePageCreateMs = [double](($events | Where-Object Event -eq "navigatePageCreateCompleted" | Select-Object -First 1).DurationMilliseconds)
            NavigateFrameMs = [double](($events | Where-Object Event -eq "navigateFrameCompleted" | Select-Object -First 1).DurationMilliseconds)
            StartupPhaseTimings = @($events | Where-Object { $_.Event -like "startup*Completed" } | ForEach-Object {
                [pscustomobject]@{ Phase = $_.Event -replace "Completed$", ""; DurationMs = [double]$_.DurationMilliseconds }
            })
            InitializeComponentResourceInventory = [pscustomobject]@{
                ResourceDictionariesBefore = [int]$initializeMeasurement.ResourceDictionariesBefore
                ResourceDictionariesAfter = [int]$initializeMeasurement.ResourceDictionariesAfter
                ResourceKeysBefore = [int]$initializeMeasurement.ResourceKeysBefore
                ResourceKeysAfter = [int]$initializeMeasurement.ResourceKeysAfter
                ImplicitStylesBefore = [int]$initializeMeasurement.ImplicitStylesBefore
                ImplicitStylesAfter = [int]$initializeMeasurement.ImplicitStylesAfter
                MergedDictionariesAfter = [int]$initializeMeasurement.MergedDictionariesAfter
            }
            PreloadPageTimings = @($events | Where-Object Event -eq "preloadPageCreateCompleted" | ForEach-Object {
                $parts = ([string]$_.Detail).Split("|", 2)
                [pscustomobject]@{ Tag = $parts[0]; Type = if ($parts.Count -gt 1) { $parts[1] } else { "" }; DurationMs = [double]$_.DurationMilliseconds }
            })
            ToolbarPageStageTimings = @($events | Where-Object {
                $_.Event -eq "toolbarInitializeComponentCompleted" -or
                $_.Event -eq "toolbarSetDataContextCompleted" -or
                $_.Event -eq "toolbarAvailableItemsCompleted"
            } | ForEach-Object {
                [pscustomobject]@{
                    Event = [string]$_.Event
                    DurationMs = [double]$_.DurationMilliseconds
                    Detail = [string]$_.Detail
                }
            })
            PreloadDispatcherLagEvents = @($events | Where-Object Event -eq "preloadDispatcherLag" | ForEach-Object {
                [pscustomobject]@{ Page = $_.Detail; LagMs = [double]$_.DurationMilliseconds; ElapsedMs = [double]$_.ElapsedMilliseconds }
            })
            PreloadInitialWaitMs = [double](($events | Where-Object Event -eq "preloadInitialWaitCompleted" | Select-Object -First 1).DurationMilliseconds)
            PreloadDispatcherOperationCounts = [pscustomobject]@{
                Posted = [int]$preloadMeasurement.DispatcherOperationsPosted
                Started = [int]$preloadMeasurement.DispatcherOperationsStarted
                StartedWithoutPost = [int]$preloadMeasurement.DispatcherOperationsStartedWithoutPostEvent
                Completed = [int]$preloadMeasurement.DispatcherOperationsCompleted
                CompletedWithoutPost = [int]$preloadMeasurement.DispatcherOperationsCompletedWithoutPostEvent
                CompletedWithoutStart = [int]$preloadMeasurement.DispatcherOperationsCompletedWithoutStartEvent
                Aborted = [int]$preloadMeasurement.DispatcherOperationsAborted
                PendingAtEnd = [int]$preloadMeasurement.DispatcherOperationsPendingAtEnd
            }
            PreloadDispatcherOperationSummary = @($preloadMeasurement.DispatcherOperationSummary)
            PreloadDispatcherSlowOperations = @($events | Where-Object {
                $_.Event -eq "preloadDispatcherOperationSlow" -or
                $_.Event -eq "preloadDispatcherOperationCompletedWithoutStart"
            } | ForEach-Object {
                $isSlow = $_.Event -eq "preloadDispatcherOperationSlow"
                [pscustomobject]@{
                    Event = [string]$_.Event
                    OperationId = [int]$_.OperationId
                    OperationStatus = if ($isSlow) { [string]$_.OperationStatus } else { "CompletedWithoutStartEvent" }
                    PostedPhase = [string]$_.PostedPhase
                    StartedPhase = [string]$_.StartedPhase
                    Priority = [string]$_.Priority
                    QueueWaitMs = if ($null -ne $_.QueueWaitMs) { [double]$_.QueueWaitMs } else { 0.0 }
                    InactiveDeferredMs = if ($null -ne $_.InactiveDeferredMs) { [double]$_.InactiveDeferredMs } else { 0.0 }
                    ExecutionMs = if ($null -ne $_.ExecutionMs) { [double]$_.ExecutionMs } else { 0.0 }
                    StartedEventObserved = [bool]$_.StartedEventObserved
                    PostingStack = [string]$_.PostingStack
                    ElapsedMs = [double]$_.ElapsedMilliseconds
                }
            })
            RuntimeDirectory = $runtimeRoot
            RawEvents = $rawPath
        }
    }
    finally {
        if ($null -ne $process) {
            $process.Refresh()
            if (-not $process.HasExited) {
                Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
                $process.WaitForExit(5000) | Out-Null
            }
        }
        $env:ICC_SETTINGS_PERF_OUTPUT = $oldOutput
        $env:ICC_SETTINGS_PERF_PAGE = $oldPage
    }
}

function Get-GitRevision([string]$Root) {
    $revision = @(& git -C $Root rev-parse HEAD 2>$null)
    if ($revision.Count -gt 0 -and -not [string]::IsNullOrWhiteSpace([string]$revision[0])) {
        return [string]$revision[0]
    }
    return "unknown"
}

function Get-Median([double[]]$Values) {
    $sorted = @($Values | Sort-Object)
    if ($sorted.Count -eq 0) { return 0.0 }
    $mid = [int][Math]::Floor($sorted.Count / 2)
    if (($sorted.Count % 2) -eq 1) { return [Math]::Round($sorted[$mid], 3) }
    return [Math]::Round(($sorted[$mid - 1] + $sorted[$mid]) / 2, 3)
}

function Get-Stats([object[]]$Samples, [string]$Property) {
    $values = @($Samples | ForEach-Object { [double]$_.$Property })
    $measure = $values | Measure-Object -Average -Minimum -Maximum
    return [pscustomobject]@{
        MedianMs = Get-Median -Values $values
        MeanMs = if ($values.Count) { [Math]::Round($measure.Average, 3) } else { 0.0 }
        MinMs = if ($values.Count) { [Math]::Round($measure.Minimum, 3) } else { 0.0 }
        MaxMs = if ($values.Count) { [Math]::Round($measure.Maximum, 3) } else { 0.0 }
    }
}

$CommunityRoot = (Resolve-Path -LiteralPath $CommunityRoot).Path
$uiRepositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$projectPath = Join-Path $CommunityRoot "Ink Canvas\InkCanvasForClass.csproj"
$targetsPath = Join-Path $PSScriptRoot "UseLocalUIWPFModern.targets"
if (-not (Test-Path -LiteralPath $projectPath -PathType Leaf)) { throw "Invalid community root: $CommunityRoot" }
if (-not (Test-Path -LiteralPath $targetsPath -PathType Leaf)) { throw "Missing MSBuild override: $targetsPath" }

# Restore may rewrite package lock files for each dependency variant. Keep exact byte copies and
# restore the caller's files even when restore, build, or a benchmark sample fails.
$originalLockFiles = @{}
$settingsWindowSourcePath = Join-Path $CommunityRoot "Ink Canvas\Windows\SettingsViews\SettingsWindow.xaml.cs"
$originalSettingsWindowSourceBytes = $null
$toolbarPageSourcePath = Join-Path $CommunityRoot "Ink Canvas\Windows\SettingsViews\Pages\ToolbarPage.xaml.cs"
$originalToolbarPageSourceBytes = $null
$script:appSourcePath = Join-Path $CommunityRoot "Ink Canvas\App.xaml.cs"
$script:originalAppSourceBytes = $null
$script:uriHandlerSourcePath = Join-Path $CommunityRoot "Ink Canvas\MainWindow_cs\MW_UriHandler.cs"
$script:originalUriHandlerSourceBytes = $null
Get-ChildItem -LiteralPath $CommunityRoot -Filter "packages.lock.json" -File -Recurse |
    ForEach-Object { $originalLockFiles[$_.FullName] = [System.IO.File]::ReadAllBytes($_.FullName) }

try {
Install-SettingsWindowInstrumentation
$originalSettingsWindowSourceBytes = $script:originalSettingsWindowSourceBytes
$toolbarPageSourcePath = $script:toolbarPageSourcePath
$originalToolbarPageSourceBytes = $script:originalToolbarPageSourceBytes
$branchOutput = @(& git -C $CommunityRoot branch --show-current 2>$null)
$branch = if ($branchOutput.Count -gt 0) { [string]$branchOutput[0] } else { "" }
if ([string]::IsNullOrWhiteSpace($branch)) {
    # PR candidate checkouts use FETCH_HEAD and are intentionally detached.
    # Avoid calling instance methods on empty command output.
    $revisionOutput = @(& git -C $CommunityRoot rev-parse --short HEAD 2>$null)
    $shortRevision = if ($revisionOutput.Count -gt 0) { [string]$revisionOutput[0] } else { "unknown" }
    $branch = "detached@$shortRevision"
}
if ($branch -ne "net6" -and -not $branch.StartsWith("detached@", [StringComparison]::Ordinal)) {
    Write-Warning "Selected checkout is on '$branch', not 'net6'; building its current working tree."
}

$resolvedOfficialVersion = Resolve-OfficialPackageVersion -RequestedVersion $OfficialVersion
$artifactsRoot = Join-Path $uiRepositoryRoot "artifacts"
New-Item -ItemType Directory -Path $artifactsRoot -Force | Out-Null
$runtimeBase = Join-Path $env:TEMP ("UI.WPF.Modern\CommunitySettingsWindowBenchmark\" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $runtimeBase -Force | Out-Null
$variantRuntimeRoots = @{
    official = Join-Path $runtimeBase "built-official"
    source = Join-Path $runtimeBase "built-source"
}

Write-Step "Benchmark configuration"
Write-Output "Community branch: $branch"
Write-Output "Official NuGet: iNKORE.UI.WPF.Modern $resolvedOfficialVersion"
Write-Output "Repository source: $uiRepositoryRoot"
Write-Output "Page: $PageTag; runs per variant: $Iterations; mode: $Mode"

$variants = switch ($Mode) {
    "Official" { @("official") }
    "Source" { @("source") }
    default { @("official", "source") }
}
foreach ($variant in $variants) {
    Invoke-CommunityBuild -Variant $variant -Destination $variantRuntimeRoots[$variant]
}

if ($Mode -ne "Compare") {
    $sample = Invoke-SettingsWindowSample -Variant $variants[0] -Iteration 1
    $singlePath = Join-Path $artifactsRoot "community-settings-window-single-sample.json"
    $sample | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $singlePath -Encoding UTF8
    Write-Output "Result: $singlePath"
    return
}

$samples = @()
for ($i = 1; $i -le $Iterations; $i++) {
    $order = if (($i % 2) -eq 1) { @("official", "source") } else { @("source", "official") }
    foreach ($variant in $order) {
        Write-Step "Measure $variant run $i/$Iterations"
        $samples += Invoke-SettingsWindowSample -Variant $variant -Iteration $i
    }
}

$metricNames = @(
    "SettingsWindowLoadedMs",
    "SettingsWindowContentRenderedMs",
    "TargetPageLoadedMs",
    "TargetPageFirstLayoutUpdatedMs",
    "TargetPageFirstRenderingMs",
    "PageLoadedToFirstLayoutMs",
    "PageLoadedToFirstRenderingMs",
    "InitializeComponentMs",
    "ResourceInventoryBeforeCaptureMs",
    "ResourceInventoryAfterCaptureMs",
    "NavigateToPageMs",
    "NavigatePageCreateMs",
    "NavigateFrameMs",
    "OnRootFrameNavigatedMs",
    "PreloadAllPagesAsyncMs",
    "PreloadInitialWaitMs",
    "PreloadDispatcherLagAverageMs",
    "PreloadDispatcherLagP95Ms",
    "PreloadDispatcherLagMaxMs"
)
$summary = @()
foreach ($variant in @("official", "source")) {
    $variantSamples = @($samples | Where-Object { $_.Variant -eq $variant })
    $metricStats = [ordered]@{}
    foreach ($metric in $metricNames) {
        $metricStats[$metric] = Get-Stats -Samples $variantSamples -Property $metric
    }
    $package = if ($variant -eq "official") { "iNKORE.UI.WPF.Modern $resolvedOfficialVersion" } else { "UI.WPF.Modern repository source" }
    $summary += [pscustomobject]@{
        Variant = $variant
        Package = $package
        SampleCount = $variantSamples.Count
        Metrics = $metricStats
    }
}

$officialSummary = $summary | Where-Object Variant -eq "official"
$sourceSummary = $summary | Where-Object Variant -eq "source"
$comparison = @()
foreach ($metric in $metricNames) {
    $official = [double]$officialSummary.Metrics[$metric].MedianMs
    $source = [double]$sourceSummary.Metrics[$metric].MedianMs
    $delta = [Math]::Round($source - $official, 3)
    $percent = if ($official -gt 0) { [Math]::Round(($delta / $official) * 100, 2) } else { 0.0 }
    $comparison += [pscustomobject]@{
        Metric = $metric
        OfficialMedianMs = $official
        SourceMedianMs = $source
        SourceMinusOfficialMs = $delta
        SourceVsOfficialPercent = $percent
    }
}

$report = [pscustomobject]@{
    GeneratedAtUtc = [DateTime]::UtcNow.ToString("o")
    CommunityRoot = $CommunityRoot
    CommunityBranch = $branch
    CommunityRevision = Get-GitRevision -Root $CommunityRoot
    UiWpfModernRevision = Get-GitRevision -Root $uiRepositoryRoot
    OfficialPackageId = "iNKORE.UI.WPF.Modern"
    OfficialPackageVersion = $resolvedOfficialVersion
    TargetPage = $PageTag
    IterationsPerVariant = $Iterations
    TimingOrigin = "Probe module initialization; temporary source scopes measure SettingsWindow methods; preload uses a 16ms Input heartbeat and Dispatcher.Hooks to capture operation queue wait and execution duration by priority and phase"
    Samples = $samples
    PreloadPageSummary = @(
        $samples | ForEach-Object {
            $variant = $_.Variant
            $_.PreloadPageTimings | ForEach-Object {
                [pscustomobject]@{ Variant = $variant; Tag = $_.Tag; Type = $_.Type; DurationMs = $_.DurationMs }
            }
        } |
        Group-Object { "$($_.Variant)|$($_.Tag)" } | ForEach-Object {
            $durations = @($_.Group | ForEach-Object { [double]$_.DurationMs })
            [pscustomobject]@{
                Variant = ($_.Group | Select-Object -First 1).Variant
                Tag = ($_.Group | Select-Object -First 1).Tag
                Type = ($_.Group | Select-Object -First 1).Type
                SampleCount = $durations.Count
                MedianMs = Get-Median -Values $durations
                MeanMs = if ($durations.Count) { [Math]::Round(($durations | Measure-Object -Average).Average, 3) } else { 0 }
                MaxMs = if ($durations.Count) { [Math]::Round(($durations | Measure-Object -Maximum).Maximum, 3) } else { 0 }
            }
        } | Sort-Object MedianMs -Descending
    )
    ToolbarPageStageSummary = @(
        $samples | ForEach-Object {
            $variant = $_.Variant
            $_.ToolbarPageStageTimings | ForEach-Object {
                [pscustomobject]@{ Variant = $variant; Event = $_.Event; DurationMs = [double]$_.DurationMs; Detail = $_.Detail }
            }
        } |
        Group-Object { "$($_.Variant)|$($_.Event)" } | ForEach-Object {
            $durations = @($_.Group | ForEach-Object { [double]$_.DurationMs })
            [pscustomobject]@{
                Variant = ($_.Group | Select-Object -First 1).Variant
                Event = ($_.Group | Select-Object -First 1).Event
                SampleCount = $durations.Count
                MedianMs = Get-Median -Values $durations
                MeanMs = if ($durations.Count) { [Math]::Round(($durations | Measure-Object -Average).Average, 3) } else { 0 }
                MaxMs = if ($durations.Count) { [Math]::Round(($durations | Measure-Object -Maximum).Maximum, 3) } else { 0 }
            }
        }
    )
    PreloadDispatcherLagEvents = @($samples | ForEach-Object { $_.PreloadDispatcherLagEvents })
    PreloadDispatcherOperationSummary = @($samples | ForEach-Object {
        $variant = $_.Variant
        $_.PreloadDispatcherOperationSummary | ForEach-Object {
            [pscustomobject]@{
                Variant = $variant
                PostedPhase = $_.PostedPhase
                StartedPhase = $_.StartedPhase
                Priority = $_.Priority
                Count = [int]$_.Count
                CompletedWithoutStartEventCount = [int]$_.CompletedWithoutStartEventCount
                QueueWaitP95Ms = [double]$_.QueueWaitP95Ms
                QueueWaitMaxMs = [double]$_.QueueWaitMaxMs
                InactiveDeferredP95Ms = [double]$_.InactiveDeferredP95Ms
                InactiveDeferredMaxMs = [double]$_.InactiveDeferredMaxMs
                ExecutionP95Ms = [double]$_.ExecutionP95Ms
                ExecutionMaxMs = [double]$_.ExecutionMaxMs
            }
        }
    })
    PreloadDispatcherOperationCounts = @($samples | ForEach-Object {
        [pscustomobject]@{
            Variant = $_.Variant
            Iteration = $_.Iteration
            Posted = [int]$_.PreloadDispatcherOperationCounts.Posted
            Started = [int]$_.PreloadDispatcherOperationCounts.Started
            StartedWithoutPost = [int]$_.PreloadDispatcherOperationCounts.StartedWithoutPost
            Completed = [int]$_.PreloadDispatcherOperationCounts.Completed
            CompletedWithoutPost = [int]$_.PreloadDispatcherOperationCounts.CompletedWithoutPost
            CompletedWithoutStart = [int]$_.PreloadDispatcherOperationCounts.CompletedWithoutStart
            Aborted = [int]$_.PreloadDispatcherOperationCounts.Aborted
            PendingAtEnd = [int]$_.PreloadDispatcherOperationCounts.PendingAtEnd
        }
    })
    PreloadDispatcherSlowOperations = @($samples | ForEach-Object {
        $variant = $_.Variant
        $iteration = $_.Iteration
        $_.PreloadDispatcherSlowOperations | ForEach-Object {
            [pscustomobject]@{
                Variant = $variant
                Iteration = $iteration
                Event = $_.Event
                OperationId = [int]$_.OperationId
                OperationStatus = [string]$_.OperationStatus
                PostedPhase = $_.PostedPhase
                StartedPhase = $_.StartedPhase
                Priority = $_.Priority
                QueueWaitMs = [double]$_.QueueWaitMs
                InactiveDeferredMs = [double]$_.InactiveDeferredMs
                ExecutionMs = [double]$_.ExecutionMs
                StartedEventObserved = [bool]$_.StartedEventObserved
                PostingStack = [string]$_.PostingStack
            }
        }
    })
    StartupPhaseSummary = @(
        $samples | ForEach-Object { $_.StartupPhaseTimings } |
        Group-Object Phase | ForEach-Object {
            $durations = @($_.Group | ForEach-Object { [double]$_.DurationMs })
            [pscustomobject]@{ Phase = $_.Name; SampleCount = $durations.Count; MedianMs = Get-Median -Values $durations; MeanMs = if ($durations.Count) { [Math]::Round(($durations | Measure-Object -Average).Average, 3) } else { 0 }; MaxMs = if ($durations.Count) { [Math]::Round(($durations | Measure-Object -Maximum).Maximum, 3) } else { 0 } }
        } | Sort-Object MedianMs -Descending
    )
    Summary = $summary
    Comparison = $comparison
}
$reportPath = Join-Path $artifactsRoot "community-settings-window-performance.json"
$report | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $reportPath -Encoding UTF8

$markdownPath = Join-Path $artifactsRoot "community-settings-window-performance.md"
$markdown = @(
    "# Community SettingsWindow performance comparison",
    "",
    "- Official package: iNKORE.UI.WPF.Modern $resolvedOfficialVersion",
    "- Community revision: $($report.CommunityRevision)",
    "- UI.WPF.Modern revision: $($report.UiWpfModernRevision)",
    "- Page: $PageTag",
    "- Samples per variant: $Iterations",
    "- Each sample launches a fresh ICC process; run order alternates.",
    "- InitializeComponentMs measures only the production SettingsWindow XAML method; resource dictionary enumeration is timed separately as probe overhead.",
    "- NavigateToPageMs includes page construction/cache lookup and Frame.Navigate; NavigatePageCreateMs and NavigateFrameMs split the cold path.",
    "- OnRootFrameNavigatedMs measures the navigation callback including selection traversal, scrolling setup and input-handler binding; detail records _isNavigating.",
    "- PreloadAllPagesAsyncMs includes its initial 1-second delay and all page construction/yields; PreloadInitialWaitMs ends when that delay continuation actually resumes on the Dispatcher.",
    "- Preload Dispatcher lag is sampled with a 16ms Dispatcher Input-priority heartbeat. Dispatcher.Hooks separately records operation queue wait and execution duration by priority and the phase in which each operation was posted.",
    "- PageLoadedToFirstLayoutMs and PageLoadedToFirstRenderingMs include the page instance Loaded handler (settings population).",
    "- Window ContentRendered is a separate window-level milestone and may occur before or after target-page navigation.",
    "",
    "| Metric | Official NuGet median | Repository source median | Source delta | Source vs official |",
    "|---|---:|---:|---:|---:|"
)
foreach ($item in $comparison) {
    $markdown += "| $($item.Metric) | $($item.OfficialMedianMs) ms | $($item.SourceMedianMs) ms | $($item.SourceMinusOfficialMs) ms | $($item.SourceVsOfficialPercent)% |"
}
$markdown += @(
    "",
    "## Startup work before page preloading",
    "",
    "| Operation | Median | Mean | Max |",
    "|---|---:|---:|---:|"
)
foreach ($item in $report.StartupPhaseSummary) {
    $markdown += "| $($item.Phase) | $($item.MedianMs) ms | $($item.MeanMs) ms | $($item.MaxMs) ms |"
}
$markdown += @(
    "",
    "## ToolbarPage construction and ItemsSource binding",
    "",
    "These scopes separate XAML tree construction, DataContext attachment, and evaluation of the AvailableItems ItemsSource getter. They are temporary measurements injected into the source checkout and restored after each sample.",
    "",
    "| Variant | Stage | Samples | Median | Mean | Max |",
    "|---|---|---:|---:|---:|---:|"
)
foreach ($item in $report.ToolbarPageStageSummary) {
    $markdown += "| $($item.Variant) | $($item.Event) | $($item.SampleCount) | $($item.MedianMs) ms | $($item.MeanMs) ms | $($item.MaxMs) ms |"
}
$markdown += @(
    "",
    "## Dispatcher operation queue and execution attribution",
    "",
    "Queue wait measures only time spent at an eligible Dispatcher priority. Time spent at DispatcherPriority.Inactive is reported separately as Inactive Deferred; OperationPriorityChanged splits these intervals when an operation is promoted or demoted. Execution is OperationStarted to OperationCompleted. Operations completed without an observed OperationStarted hook are counted separately and excluded from execution-time calculations. Posted and started phases are both retained so operations crossing the preload-wait boundary are visible.",
    "",
    "| Variant | Posted phase | Started phase | Priority | Count | No start hook | Active queue P95/max | Inactive deferred P95/max | Execution P95/max |",
    "|---|---|---|---:|---:|---:|---:|---:|---:|"
)
foreach ($item in $report.PreloadDispatcherOperationSummary) {
    $markdown += "| $($item.Variant) | $($item.PostedPhase) | $($item.StartedPhase) | $($item.Priority) | $($item.Count) | $($item.CompletedWithoutStartEventCount) | $($item.QueueWaitP95Ms)/$($item.QueueWaitMaxMs) ms | $($item.InactiveDeferredP95Ms)/$($item.InactiveDeferredMaxMs) ms | $($item.ExecutionP95Ms)/$($item.ExecutionMaxMs) ms |"
}
$markdown += @(
    "",
    "## Dispatcher hook event accounting",
    "",
    "| Variant | Sample | Posted | Started | Started without post | Completed | Completed without post | Completed without start | Aborted | Pending |",
    "|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|"
)
foreach ($item in $report.PreloadDispatcherOperationCounts) {
    $markdown += "| $($item.Variant) | $($item.Iteration) | $($item.Posted) | $($item.Started) | $($item.StartedWithoutPost) | $($item.Completed) | $($item.CompletedWithoutPost) | $($item.CompletedWithoutStart) | $($item.Aborted) | $($item.PendingAtEnd) |"
}
$markdown += @(
    "",
    "## Slow Dispatcher operations (posting call sites)",
    "",
    "The sample config marks the first-run OOBE as already completed, so modal onboarding does not contaminate SettingsWindow measurements. Posting stacks are bounded caller-side samples, not delegate identities.",
    "",
    "| Variant | Sample | Operation ID | Priority | Operation status | Posted → started phase | Queue | Inactive | Execution | Posting call stack |",
    "|---|---:|---:|---|---|---|---:|---:|---:|---|"
)
foreach ($item in @($report.PreloadDispatcherSlowOperations | Where-Object { -not [string]::IsNullOrWhiteSpace($_.PostingStack) } | Sort-Object { [Math]::Max([double]$_.QueueWaitMs, [Math]::Max([double]$_.InactiveDeferredMs, [double]$_.ExecutionMs)) } -Descending | Select-Object -First 30)) {
    $stack = ([string]$item.PostingStack -replace '\r?\n', ' <- ')
    if ($stack.Length -gt 220) { $stack = $stack.Substring(0, 217) + "..." }
    $phase = "$($item.PostedPhase) → $($item.StartedPhase)"
    $markdown += "| $($item.Variant) | $($item.Iteration) | $($item.OperationId) | $($item.Priority) | $($item.OperationStatus) | $phase | $($item.QueueWaitMs) ms | $($item.InactiveDeferredMs) ms | $($item.ExecutionMs) ms | $stack |"
}
$markdown += @(
    "",
    "## Slowest preloaded pages (constructor time)",
    "",
    "| Variant | Page | Median | Mean | Max |",
    "|---|---|---:|---:|---:|"
)
foreach ($item in @($report.PreloadPageSummary | Sort-Object MedianMs -Descending | Select-Object -First 12)) {
    $markdown += "| $($item.Variant) | $($item.Tag) | $($item.MedianMs) ms | $($item.MeanMs) ms | $($item.MaxMs) ms |"
}
$markdown += @(
    "",
    "## SettingsWindow resource inventory",
    "",
    "The per-sample JSON records resource dictionary/key counts and implicit-style counts before and after InitializeComponent. These are inventory counts, not per-dictionary load timings.",
    "",
    "| Variant | Inventory before capture median/max | Inventory after capture median/max |",
    "|---|---:|---:|"
)
foreach ($variant in @("official", "source")) {
    $items = @($samples | Where-Object Variant -eq $variant)
    $before = @($items | ForEach-Object { [double]$_.ResourceInventoryBeforeCaptureMs })
    $after = @($items | ForEach-Object { [double]$_.ResourceInventoryAfterCaptureMs })
    $markdown += "| $variant | $(Get-Median -Values $before) / $(($before | Measure-Object -Maximum).Maximum) ms | $(Get-Median -Values $after) / $(($after | Measure-Object -Maximum).Maximum) ms |"
}
$markdown += ""
$markdown | Set-Content -LiteralPath $markdownPath -Encoding UTF8

Write-Step "Performance summary (median / mean / min / max; milliseconds)"
foreach ($item in $summary) {
    Write-Output "[$($item.Variant)] $($item.Package)"
    foreach ($metric in $metricNames) {
        $stats = $item.Metrics[$metric]
        Write-Output ("  {0}: {1} / {2} / {3} / {4}" -f $metric, $stats.MedianMs, $stats.MeanMs, $stats.MinMs, $stats.MaxMs)
    }
}
Write-Step "Source minus official (negative means repository source is faster)"
$comparison | Format-Table -AutoSize | Out-String | Write-Output
Write-Output "JSON report: $reportPath"
Write-Output "Markdown report: $markdownPath"
}
finally {
    Get-ChildItem -LiteralPath $CommunityRoot -Filter "packages.lock.json" -File -Recurse |
        ForEach-Object {
            if (-not $originalLockFiles.ContainsKey($_.FullName)) {
                Remove-Item -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue
            }
        }

    if ($null -ne $originalSettingsWindowSourceBytes -and (Test-Path -LiteralPath $settingsWindowSourcePath)) { [System.IO.File]::WriteAllBytes($settingsWindowSourcePath, $originalSettingsWindowSourceBytes) }
    if ($null -ne $originalToolbarPageSourceBytes -and (Test-Path -LiteralPath $toolbarPageSourcePath)) { [System.IO.File]::WriteAllBytes($toolbarPageSourcePath, $originalToolbarPageSourceBytes) }
    if ($null -ne $script:originalAppSourceBytes -and (Test-Path -LiteralPath $script:appSourcePath)) { [System.IO.File]::WriteAllBytes($script:appSourcePath, $script:originalAppSourceBytes) }
    if ($null -ne $script:originalUriHandlerSourceBytes -and (Test-Path -LiteralPath $script:uriHandlerSourcePath)) { [System.IO.File]::WriteAllBytes($script:uriHandlerSourcePath, $script:originalUriHandlerSourceBytes) }

    foreach ($lockPath in $originalLockFiles.Keys) {
        [System.IO.File]::WriteAllBytes($lockPath, $originalLockFiles[$lockPath])
    }
}
