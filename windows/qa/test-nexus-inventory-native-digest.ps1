# Bounded offline fixture, run by both PowerShell editions during hosted QA.
$ErrorActionPreference='Stop'
. "$PSScriptRoot/nexus-inventory-native-digest.ps1"
$root=Join-Path ([IO.Path]::GetTempPath()) ('ads-inventory-digest-'+[guid]::NewGuid().ToString('N'))
New-Item $root -ItemType Directory | Out-Null
$exe=Join-Path $root 'test.exe'
$receipt=Join-Path $root 'digest.txt'
$expected='BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD'
try {
    [IO.File]::WriteAllBytes($exe,[Text.Encoding]::ASCII.GetBytes('abc'))
    if ((Get-InventorySha256 $exe) -cne $expected) { throw 'SHA256 known vector mismatch' }
    foreach ($suffix in @('',"`n","`r`n")) {
        [IO.File]::WriteAllText($receipt,($expected+$suffix),[Text.Encoding]::ASCII)
        if ((Assert-InventoryDigest $exe $receipt) -cne $expected) { throw 'Valid receipt rejected' }
    }
    foreach ($invalid in @($expected.ToLowerInvariant(),(' '+$expected),($expected+" `n"),($expected+"`n`n"),('A'*67),'')) {
        [IO.File]::WriteAllText($receipt,$invalid,[Text.Encoding]::ASCII)
        $rejected=$false
        try { $null=Assert-InventoryDigest $exe $receipt } catch { if ($_.Exception.Message -cne 'Incorrect synthetic digest receipt grammar') { throw }; $rejected=$true }
        if (!$rejected) { throw 'Malformed receipt accepted' }
    }
    [IO.File]::WriteAllText($receipt,$expected,[Text.Encoding]::ASCII)
    [IO.File]::WriteAllBytes($exe,[byte[]]@(1,2,3))
    $rejected=$false
    try { $null=Assert-InventoryDigest $exe $receipt } catch { if ($_.Exception.Message -cne 'Incorrect native QA executable digest') { throw }; $rejected=$true }
    if (!$rejected) { throw 'Changed executable accepted' }
} finally {
    # Delete only the two exact created test paths and then the unique empty directory.
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe }
    if (Test-Path -LiteralPath $receipt) { Remove-Item -LiteralPath $receipt }
    Remove-Item -LiteralPath $root
}
Write-Host 'NEXUS_INDEX_DIGEST_OFFLINE_PASS'
