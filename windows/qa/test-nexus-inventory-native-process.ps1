# Offline Windows PowerShell 5.1 process-handle/exit qualification.
$ErrorActionPreference='Stop'
. "$PSScriptRoot/nexus-inventory-native-process.ps1"
$root=Join-Path ([IO.Path]::GetTempPath()) ('ads-inventory-exit-'+[guid]::NewGuid().ToString('N'))
New-Item $root -ItemType Directory | Out-Null
$out=Join-Path $root 'exit.out'
$err=Join-Path $root 'exit.err'
$shell=Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
try {
    foreach ($expected in @(0,1,2)) {
        $p=$null
        try {
            $p=Start-Process -FilePath $shell -ArgumentList '-NoLogo','-NoProfile','-NonInteractive','-Command',("Start-Sleep -Milliseconds 500; exit "+$expected) -WorkingDirectory $root -RedirectStandardOutput $out -RedirectStandardError $err -PassThru
            $actual=Wait-InventoryNativeExit $p
            if ($actual -isnot [int] -or $actual -ne $expected) { throw 'Synthetic process exit mismatch' }
        } finally {
            if ($p) {
                if (!$p.HasExited) { Stop-Process -InputObject $p -Force -ErrorAction Stop }
                if (!$p.WaitForExit(5000)) { throw 'Synthetic process did not reap' }
                $p.Dispose()
            }
        }
    }
} finally {
    if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out }
    if (Test-Path -LiteralPath $err) { Remove-Item -LiteralPath $err }
    Remove-Item -LiteralPath $root
}
Write-Host 'NEXUS_INDEX_NATIVE_EXIT_OFFLINE_PASS'
