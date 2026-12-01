$ManagerSourceFiles = @(
    'AppInfo.cs','UiTheme.cs','UiChrome.cs','GettingStartedForm.cs','ControllerProbe.cs','NodeCatalog.cs','OpenSourceFoundation.cs',
    'ProfileManager.cs','LocalFileImport.cs','ImportPreviewForm.cs','ImportedTopology.cs','ProcessProxyLauncher.cs','RunningApplication.cs','LaunchReadiness.cs','ApplicationConfiguration.cs','PrivacyProtection.cs',
    'ApplicationManagerForm.cs','ApplicationProcesses.cs','ApplicationProcessesForm.cs','UiButton.cs','DesktopExperience.cs','DashboardForm.cs','PrivacyLog.cs','PrivacyCenterForm.cs','BrowserPrivacyProbe.cs',
    'Diagnostics.cs','DiagnosticsForm.cs','NodeControlService.cs','StrategyGroups.cs','StrategyGroupsForm.cs','DashboardPoller.cs','SystemProxyAdapter.cs','ProxySessionService.cs','RecoveryWatchdog.cs','SessionCoordinator.cs','CodexProxyManager.cs',
    'IManagerShell.cs','WebUiResources.cs','WebUiBridge.cs','WebUiShellForm.cs','WebUiActions.cs','ProfileService.cs'
)
$ManagerSourceFiles = @($ManagerSourceFiles | ForEach-Object { 'src/CodexProxyManager/' + $_ })
$ManagerWebUiFiles = @(
    'index.html','styles.css','js/theme-init.js','js/main.js','js/ui.js',
    'components/sparkline.js','components/command-palette.js',
    'views/overview.js','views/nodes.js','views/apps.js','views/profiles.js','views/privacy.js','views/settings.js'
)
$ManagerTestFiles = @(
    'NodeCatalogTests.cs','OnboardingTests.cs','ControllerProbeTests.cs','DiagnosticsTests.cs','PrivacyTests.cs','PrivacyUiTests.cs','RunningApplicationTests.cs','ReviewTests.cs','ServiceTests.cs','LocalFileImportTests.cs','StrategyTests.cs','LaunchUxTests.cs','WebUiBridgeTests.cs','RegressionTests.cs'
) | ForEach-Object { 'tests/CodexProxyManager.Tests/' + $_ }
$ManagerBuildFiles = @(
    'build-common.ps1','build.ps1','test.ps1','package.ps1','test-package.ps1',
    'release-safety.ps1','audit-release.ps1','test-release-safety.ps1','migrate-layout.ps1','test-layout.ps1'
) | ForEach-Object { 'scripts/' + $_ }
$ManagerDocs = @('QUICKSTART.md','USER_GUIDE.md','DEVELOPMENT.md','PRIVACY.md','ARCHITECTURE.md',
    'RELEASE_CHECKLIST.md','RELEASE_NOTES.md','ACCEPTANCE.md','THIRD_PARTY_NOTICES.md','FILE_LAYOUT.md','REVIEW.md','COEXISTENCE_TEST.md','STRATEGY_GROUPS.md') |
    ForEach-Object { 'docs/' + $_ }
$ManagerTools = @('tools/Restore Codex Network.cmd','tools/restore_codex_network.ps1')
$ManagerWebView2Hashes = [ordered]@{
    'Microsoft.Web.WebView2.Core.dll' = '43319ABB99F77A74CC7E05C987E8E3DC9029BFD95BB2BBB9EEF61C4976998313'
    'Microsoft.Web.WebView2.WinForms.dll' = 'AD7FA76950F997368C17E8CC83CBAA2E75F8F9B4E66AD793CED7DB82CB66CAEC'
    'WebView2Loader.dll' = '37996D81F0F3A13E93549F74F722FCE25D70B00E93E4A470C34B75D7231BFD1D'
}
$ManagerDependencyFiles = @('third_party/YamlDotNet/YamlDotNet.dll','third_party/YamlDotNet/LICENSE.txt','third_party/YamlDotNet/README.md',
    'third_party/WebView2/LICENSE.txt','third_party/WebView2/README.md') +
    @($ManagerWebView2Hashes.Keys | ForEach-Object { 'third_party/WebView2/' + $_ })
$ManagerReleaseSourceFiles = @($ManagerSourceFiles) + @($ManagerTestFiles) + @($ManagerBuildFiles) +
    @($ManagerWebUiFiles | ForEach-Object { 'src/CodexProxyManager/webui/' + $_ }) +
    @($ManagerDocs) + @($ManagerTools) + @($ManagerDependencyFiles) + @('LICENSE','README.md','.gitignore','.gitattributes','examples/config.example.yaml','resources/package-README.md')
function Get-PackageFileMap {
    $map = [ordered]@{'README.md'='resources/package-README.md'; 'LICENSE'='LICENSE'}
    $map['YamlDotNet.dll'] = 'third_party/YamlDotNet/YamlDotNet.dll'
    $map['third_party/YamlDotNet/LICENSE.txt'] = 'third_party/YamlDotNet/LICENSE.txt'
    $map['third_party/WebView2/LICENSE.txt'] = 'third_party/WebView2/LICENSE.txt'
    foreach ($name in $ManagerWebView2Hashes.Keys) { $map[$name] = 'third_party/WebView2/' + $name }
    foreach ($name in (@($ManagerDocs) + @($ManagerTools))) { $map[$name] = $name }
    foreach ($name in $ManagerReleaseSourceFiles) { $map['source/' + $name] = $name }
    return $map
}
function Get-VerifiedWebView2Dependencies {
    $root = Split-Path -Parent $PSScriptRoot
    foreach ($name in $ManagerWebView2Hashes.Keys) {
        $path = Join-Path $root ('third_party/WebView2/' + $name)
        Assert-ManagerOutputPath $path -File
        if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $ManagerWebView2Hashes[$name]) {
            throw 'WebView2 dependency hash mismatch.'
        }
        $path
    }
}
function Get-ManagerWebUiArguments([string]$Root) {
    foreach ($name in $ManagerWebUiFiles) {
        $file = Join-Path $Root ('src/CodexProxyManager/webui/' + $name)
        Assert-ManagerOutputPath $file -File
        if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw 'Missing Web UI resource.' }
        '/resource:' + $file + ',CodexProxyManager.webui.' + $name
    }
}
function Assert-ManagerOutputPath([string]$Path, [switch]$File) {
    $full = [IO.Path]::GetFullPath($Path)
    $root = [IO.Path]::GetPathRoot($full)
    if ($full.Substring($root.Length).Contains(':') -or $full.StartsWith('\\?\') -or $full.StartsWith('\\.\')) {
        throw 'Output path must not use a device or alternate stream.'
    }
    $cursor = $full
    while ($cursor) {
        try { $item = Get-Item -LiteralPath $cursor -Force -ErrorAction Stop }
        catch [System.Management.Automation.ItemNotFoundException] { $item = $null }
        if ($item -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Output must not pass through linked files or directories.'
        }
        if ($item -and $cursor -eq $full -and $File -and $item.PSIsContainer) {
            throw 'A directory occupies an output file path.'
        }
        if ($cursor -eq $root) { break }
        $cursor = [IO.Path]::GetDirectoryName($cursor.TrimEnd('\','/'))
    }
}
function Get-VerifiedYamlDependency {
    $path = Join-Path (Split-Path -Parent $PSScriptRoot) 'third_party/YamlDotNet/YamlDotNet.dll'
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne '9172f0758ed76963e0ede3b5ca9a1fb5b82f64c7e7a92cb3a6de39efa933a668') {
        throw 'YamlDotNet dependency hash mismatch.'
    }
    return $path
}
function Get-ManagerVersion {
    $source = Get-Content -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'src/CodexProxyManager/AppInfo.cs') -Raw
    $match = [regex]::Match($source, 'const string Version = "(\d+\.\d+\.\d+)";')
    if (-not $match.Success) { throw 'AppInfo.cs must contain a numeric three-part version.' }
    return $match.Groups[1].Value
}
function Get-ManagerPackageChannel {
    if (([version](Get-ManagerVersion)).Major -ge 1) { return 'manager-only' }
    return 'manager-only-preview'
}
function Get-ManagerPackageName {
    return ('CodexProxyManager-v' + (Get-ManagerVersion) + '-' + (Get-ManagerPackageChannel))
}
