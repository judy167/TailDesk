[CmdletBinding()]
param([switch]$Test, [switch]$SkipPdfRenderer)
$ErrorActionPreference = 'Stop'
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fx 'csc.exe'
$metadata = Join-Path $env:WINDIR 'System32\WinMetadata'
if (!(Test-Path -LiteralPath $csc)) { throw 'Install .NET Framework 4.8 on 64-bit Windows first.' }
$out = Join-Path $PSScriptRoot 'build'
$tempDir = Join-Path $out 'temp'
[void][IO.Directory]::CreateDirectory($tempDir)
$oldTemp, $oldTmp = $env:TEMP, $env:TMP

function Invoke-TailDeskCompiler([string[]]$Options) {
    & $csc /nologo /utf8output /optimize+ @Options
    if ($LASTEXITCODE -ne 0) { throw "C# compiler exited with code $LASTEXITCODE" }
}

Push-Location -LiteralPath $PSScriptRoot
try {
    $env:TEMP = $env:TMP = $tempDir
    $options = @(
        '/target:winexe', '/platform:anycpu', '/nowarn:0649',
        '/win32manifest:src\app.manifest',
        '/win32icon:src\app.ico', '/resource:src\app.ico,app.ico', '/resource:src\Main.xaml,Main.xaml',
        '/r:System.Xaml.dll', '/r:System.Web.Extensions.dll', '/r:System.Windows.Forms.dll',
        '/r:System.Drawing.dll', '/r:System.IO.Compression.dll'
    )
    foreach ($lib in 'WindowsBase', 'PresentationCore', 'PresentationFramework') {
        $options += "/r:$fx\WPF\$lib.dll"
    }
    foreach ($lib in 'System.Runtime', 'System.Runtime.WindowsRuntime', 'System.Runtime.InteropServices.WindowsRuntime', 'System.Threading.Tasks', 'System.IO') {
        if (Test-Path -LiteralPath "$fx\$lib.dll") { $options += "/r:$fx\$lib.dll" }
    }
    foreach ($lib in 'Data', 'Foundation', 'Storage', 'Graphics', 'System', 'UI') {
        $options += "/r:$metadata\Windows.$lib.winmd"
    }
    $facade = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10\UnionMetadata\Facade\Windows.winmd'
    if (Test-Path -LiteralPath $facade) { $options += "/r:$facade" }
    $sources = @(Get-ChildItem -LiteralPath '.\src' -Filter '*.cs' -File | Sort-Object Name | ForEach-Object FullName)
    if ($Test) {
        $run = Join-Path $out ('test-' + [Guid]::NewGuid().ToString('N').Substring(0,8))
        [void][IO.Directory]::CreateDirectory($run)
        Copy-Item -LiteralPath 'tests\Mock.cs','src\Main.xaml','tests\fixtures\sample.pdf','tests\fixtures\sample.png' -Destination $run
        Invoke-TailDeskCompiler @('/target:exe',"/out:$run\Mock.exe",'tests\Mock.cs')
        $symbols = if ($SkipPdfRenderer) { '/define:TEST,NO_DESKTOP_PDF' } else { '/define:TEST' }
        Invoke-TailDeskCompiler ($options + @($symbols,"/out:$run\Test.exe",'tests\Tests.cs','tests\Integration.cs') + $sources)
        $testProcess = Start-Process -FilePath "$run\Test.exe" -ArgumentList '--test' -WorkingDirectory $run -PassThru -Wait -WindowStyle Hidden
        if ($testProcess.ExitCode -ne 0 -or !(Test-Path -LiteralPath "$run\passed.txt")) {
            Get-ChildItem -LiteralPath $run -File | Select-Object -ExpandProperty Name
            Get-ChildItem -LiteralPath $run -Filter '*error.txt' | ForEach-Object {
                Get-Content -LiteralPath $_.FullName -Encoding UTF8
            }
            if ($env:GITHUB_ACTIONS -eq 'true') {
                Get-WinEvent -FilterHashtable @{LogName='Application'; Id=1000,1026; StartTime=(Get-Date).AddMinutes(-5)} -ErrorAction SilentlyContinue |
                    Where-Object { $_.Message -match 'Test\.exe' } | Select-Object -First 3 -ExpandProperty Message
            }
            throw "TailDesk integration tests failed with process exit code $($testProcess.ExitCode)."
        }
        Get-Content -LiteralPath "$run\passed.txt"
    }
    Invoke-TailDeskCompiler ($options + @("/out:$out\TailDesk.exe") + $sources)
    Get-FileHash -Algorithm SHA256 -LiteralPath "$out\TailDesk.exe"
} finally {
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
    Pop-Location
}
