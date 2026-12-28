# Hosted synthetic fixture only; .NET hashing is identical in pwsh and Windows PowerShell.
function Read-InventoryDigest([string]$Path,[scriptblock]$Stage={}) {
    & $Stage 'ReceiptOpen'
    $stream=$null
    try {
        $stream=[IO.File]::Open($Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
        $buffer=New-Object byte[] 67
        $count=0
        while ($count -lt $buffer.Length) {
            $read=$stream.Read($buffer,$count,$buffer.Length-$count)
            if ($read -eq 0) { break }
            $count+=$read
        }
    } catch { throw 'Synthetic digest receipt unavailable' }
    finally { if ($stream) { $stream.Dispose() } }
    & $Stage 'ReceiptFormat'
    $value=[Text.Encoding]::ASCII.GetString($buffer,0,$count)
    if ($value -cnotmatch '\A[A-F0-9]{64}(?:\r\n|\n)?\z') {
        throw 'Incorrect synthetic digest receipt grammar'
    }
    return $value.Substring(0,64)
}
function Get-InventorySha256([string]$Path,[scriptblock]$Stage={}) {
    & $Stage 'ExeOpen'
    $stream=$null
    $sha=$null
    try {
        try {
            $stream=[IO.File]::Open($Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
        } catch { throw 'Synthetic executable unavailable' }
        & $Stage 'Hash'
        try {
            $sha=[Security.Cryptography.SHA256]::Create()
            return [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','')
        } catch { throw 'Synthetic executable SHA256 unavailable' }
    } finally {
        if ($sha) { $sha.Dispose() }
        if ($stream) { $stream.Dispose() }
    }
}
function Assert-InventoryDigest([string]$Exe,[string]$Receipt,[scriptblock]$Stage={}) {
    $expected=Read-InventoryDigest $Receipt $Stage
    $actual=Get-InventorySha256 $Exe $Stage
    & $Stage 'Mismatch'
    if ($actual -cne $expected) { throw 'Incorrect native QA executable digest' }
    return $expected
}
