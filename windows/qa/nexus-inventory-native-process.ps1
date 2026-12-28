# Hosted synthetic QA only. Cache the exact child process handle while it is alive.
# Windows PowerShell 5.1 can otherwise return null ExitCode for redirected
# Start-Process children (PowerShell issue 5421). Never coerce null to zero.
function Wait-InventoryNativeExit([Diagnostics.Process]$Process,[scriptblock]$Stage={}) {
    & $Stage 'NativeHandle'
    $handle=$Process.Handle
    if ($handle -isnot [IntPtr] -or $handle -eq [IntPtr]::Zero) {
        throw 'Exact native QA process handle unavailable'
    }
    & $Stage 'WaitNative'
    if (!$Process.WaitForExit(120000)) { throw 'Native inventory QA exceeded bounded watchdog' }
    & $Stage 'NativeExitUnavailable'
    $exitCode=$Process.ExitCode
    if ($exitCode -isnot [int]) { throw 'Native inventory QA exit status unavailable' }
    return $exitCode
}
