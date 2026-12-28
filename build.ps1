[CmdletBinding()]
param([switch]$Test)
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
        Invoke-TailDeskCompiler ($options + @('/define:TEST',"/out:$run\Test.exe",'tests\Tests.cs','tests\Integration.cs') + $sources)
        $testProcess = Start-Process -FilePath "$run\Test.exe" -ArgumentList '--test' -WorkingDirectory $run -PassThru -Wait -WindowStyle Hidden
        if ($testProcess.ExitCode -ne 0 -or !(Test-Path -LiteralPath "$run\passed.txt")) {
            if (Test-Path -LiteralPath "$run\error.txt") { Get-Content -LiteralPath "$run\error.txt" -Encoding UTF8 }
            throw 'TailDesk integration tests failed.'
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
