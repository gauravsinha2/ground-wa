param([switch]$TransferTest)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
& .\build.ps1 -Test -TransferTest:$TransferTest
$dist = Join-Path $PSScriptRoot 'dist'
$name = if ($TransferTest) { 'WhatsAppBackupTest' } else { 'WhatsAppBackup' }
$source = if ($TransferTest) { 'bin\TransferTest' } else { 'bin\Release' }
$folder = Join-Path $dist $name
$archive = Join-Path $dist ($name+'.zip')
$names = @(($name+'.exe'),'README.txt','LICENSE.txt')
New-Item -ItemType Directory -Force $folder | Out-Null
# Keep the owner's existing settings in place. Only the three named files enter the ZIP.
if (Get-ChildItem -LiteralPath $folder -Force | Where-Object { $_.Name -notin $names -and $_.Name -ne 'settings.json' }) {
    throw 'Portable folder has extra files. Preserve them and package in a clean workspace.'
}
Copy-Item -LiteralPath (Join-Path $source $names[0]),'README.txt','LICENSE.txt' -Destination $folder -Force
$files = $names | ForEach-Object { Join-Path $folder $_ }
Compress-Archive -LiteralPath $files -DestinationPath $archive -Force
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead($archive)
try {
    if ($zip.Entries.Count -ne $names.Count -or (Compare-Object $names $zip.Entries.FullName)) { throw 'Unexpected ZIP contents.' }
    $zip.Entries | Select-Object FullName,Length
} finally { $zip.Dispose() }

$smoke = Join-Path $PSScriptRoot ('bin\Clean USB test ' + [Guid]::NewGuid().ToString('N'))
Expand-Archive -LiteralPath $archive -DestinationPath $smoke
foreach ($name in $names) {
    $extracted = Join-Path $smoke $name
    if ((Get-FileHash -LiteralPath $extracted).Hash -ne (Get-FileHash -LiteralPath (Join-Path $folder $name)).Hash) {
        throw 'Extracted content mismatch'
    }
}
# The application starts idle. Do not click Refresh or run ADB in this test.
$exe = Join-Path $smoke $names[0]
$app = Start-Process -FilePath $exe -WorkingDirectory $smoke -WindowStyle Hidden -PassThru
try {
    if (!$app.WaitForInputIdle(15000)) { throw 'Window failed to initialize' }
    Start-Sleep -Milliseconds 750
    $app.Refresh()
    if ($app.HasExited -or !$app.Responding) { throw 'Extracted application launch failed' }
    Write-Output 'PASS clean extraction, SHA-256 comparison and idle WinForms launch in a path with spaces'
} finally {
    if (!$app.HasExited) {
        if (!$app.CloseMainWindow() -or !$app.WaitForExit(4000)) {
            if (!$app.HasExited) { $app.Kill(); $app.WaitForExit() }
        }
    }
    $app.Dispose()
}
foreach ($name in $names) { Remove-Item -LiteralPath (Join-Path $smoke $name) }
[IO.Directory]::Delete($smoke)
Get-FileHash -LiteralPath $archive,(Join-Path $folder $names[0]) | Format-List Path,Hash
