param(
    [switch]$Test,
    [switch]$Live
)

$ErrorActionPreference = 'Stop'
$locator = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$msbuild = if (Test-Path -LiteralPath $locator) {
    & $locator -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' |
        Select-Object -First 1
}
if (-not $msbuild) { $msbuild = (Get-Command 'MSBuild.exe' -ErrorAction SilentlyContinue).Source }
if (-not $msbuild) { throw 'MSBuild with .NET Framework 4.8 and WPF build tools is required.' }

Push-Location -LiteralPath $PSScriptRoot
try {
    $project = if ($Test -or $Live) { 'tests\AltLang.Tests.csproj' } else { 'src\AltLang.csproj' }
    & $msbuild $project /nologo /v:minimal /nr:false /p:Configuration=Release /p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    if ($Test -or $Live) {
        $arguments = if ($Live) { '--live' }
        & '.\tests\bin\Release\AltLang.Tests.exe' $arguments
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    }

    Copy-Item -LiteralPath '.\src\bin\Release\AltLang.exe' -Destination '.\AltLang.exe' -Force
    Compress-Archive -LiteralPath '.\AltLang.exe', '.\README.txt' -DestinationPath '.\AltLang.zip' -Force
    Get-Item -LiteralPath '.\AltLang.exe', '.\AltLang.zip' | Select-Object FullName, Length
}
finally {
    Pop-Location
}
