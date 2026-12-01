param(
    [string]$OutputName,
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
. (Join-Path $PSScriptRoot 'build-common.ps1')
if (-not $OutputName) { $OutputName = 'CodexProxyManager.exe' }
if ([IO.Path]::GetFileName($OutputName) -ne $OutputName -or $OutputName -notmatch '^[\p{L}\p{N}_. -]+\.exe$') { throw 'OutputName must be a safe EXE filename, not a path or alternate stream.' }
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $projectRoot 'app' }
$OutputDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
if ($OutputDirectory.TrimEnd('\') -eq $projectRoot.TrimEnd('\')) {
    throw 'Build into app or another output directory, not the source root; source documentation must not be overwritten.'
}
foreach ($directory in @('.git','.github','src','tests','scripts','docs','examples','resources','tools','third_party')) {
    $protected = Join-Path $projectRoot $directory
    if ($OutputDirectory -eq $protected -or $OutputDirectory.StartsWith($protected + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Build output must be separate from source directories.'
    }
}
Assert-ManagerOutputPath $OutputDirectory
$sources = $ManagerSourceFiles | ForEach-Object { Join-Path $projectRoot $_ }
$output = Join-Path $OutputDirectory $OutputName
$support = [ordered]@{'README.md'='resources/package-README.md'; 'LICENSE'='LICENSE'}
$support['third_party/YamlDotNet/LICENSE.txt'] = 'third_party/YamlDotNet/LICENSE.txt'
$support['third_party/WebView2/LICENSE.txt'] = 'third_party/WebView2/LICENSE.txt'
foreach ($name in (@($ManagerDocs) + @($ManagerTools))) { $support[$name] = $name }
Assert-ManagerOutputPath $output -File
Assert-ManagerOutputPath (Join-Path $OutputDirectory 'YamlDotNet.dll') -File
foreach ($name in $support.Keys) { Assert-ManagerOutputPath (Join-Path $OutputDirectory $name) -File }
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$yamlDependency = Get-VerifiedYamlDependency
$webDependencies = @(Get-VerifiedWebView2Dependencies)
$webReferences = @($webDependencies | Where-Object { [IO.Path]::GetFileName($_).StartsWith('Microsoft.') } | ForEach-Object { '/reference:' + $_ })
$webResources = @(Get-ManagerWebUiArguments $projectRoot)
foreach ($dependency in $webDependencies) { Assert-ManagerOutputPath (Join-Path $OutputDirectory ([IO.Path]::GetFileName($dependency))) -File }

if (-not (Test-Path -LiteralPath $compiler)) {
    throw "C# compiler not found: $compiler"
}

New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /langversion:5 /warn:4 /warnaserror+ `
    /out:$output `
    /reference:System.dll `
    /reference:System.Core.dll `
    /reference:System.Drawing.dll `
    /reference:System.Management.dll `
    /reference:System.Web.Extensions.dll `
    /reference:System.Windows.Forms.dll `
    /reference:$yamlDependency `
    $webReferences $webResources $sources

if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $output)) {
    throw 'Codex Proxy Manager build failed.'
}

Get-Item -LiteralPath $output | Select-Object FullName, Length, LastWriteTime
Copy-Item -LiteralPath $yamlDependency -Destination (Join-Path $OutputDirectory 'YamlDotNet.dll')
foreach ($dependency in $webDependencies) { Copy-Item -LiteralPath $dependency -Destination $OutputDirectory }
# Ship help beside the app; never copy private runtime or user data.
foreach ($entry in $support.GetEnumerator()) {
    $destination = Join-Path $OutputDirectory $entry.Key
    New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $projectRoot $entry.Value) -Destination $destination
}
