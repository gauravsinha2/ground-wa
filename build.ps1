param([switch]$Test,[switch]$TransferTest)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if ((Get-ItemPropertyValue 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' Release) -lt 528040) { throw 'Install .NET Framework 4.8.' }
$output = if ($TransferTest) { 'bin\TransferTest' } else { 'bin\Release' }
$exe = if ($TransferTest) { 'WhatsAppBackupTest.exe' } else { 'WhatsAppBackup.exe' }
$app = Join-Path $output $exe
New-Item -ItemType Directory -Force $output | Out-Null
$options = @('/nologo','/optimize+','/warnaserror+','/platform:anycpu','/codepage:65001','/r:System.Runtime.Serialization.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll')
$extra = @()
if ($TransferTest) {
    $options += '/define:TRANSFER_TEST'
    $extra += 'experiment\*.cs'
}
& $compiler @options /target:winexe /win32manifest:app.manifest "/out:$app" src\*.cs @extra
if ($LASTEXITCODE) { throw 'Build failed' }
if ($Test) {
    $testExe = Join-Path $PSScriptRoot (Join-Path $output 'SyntheticTests.exe')
    & $compiler @options /target:exe /main:Tests "/out:$testExe" "/reference:$app" tests\*.cs
    if ($LASTEXITCODE) { throw 'Test build failed' }
    & $testExe
    Remove-Item -LiteralPath $testExe -ErrorAction SilentlyContinue
    if ($LASTEXITCODE) { throw 'Tests failed' }
}
