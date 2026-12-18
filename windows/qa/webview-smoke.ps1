$ErrorActionPreference = 'Stop'
$d = Join-Path $env:RUNNER_TEMP 'adskill-win-smoke'
New-Item $d -ItemType Directory -Force | Out-Null
$openSsl = 'C:\Program Files\Git\usr\bin\openssl.exe'
$server = $null
$cert = $null
try {
    & $openSsl req -x509 -newkey rsa:2048 -nodes -days 1 -subj '/CN=browser-qa.example.test' -addext 'subjectAltName=DNS:browser-qa.example.test' -addext 'extendedKeyUsage=serverAuth' -keyout "$d/leaf.key" -out "$d/leaf.pem"
    if ($LASTEXITCODE) { throw 'Fixture certificate generation failed' }
    & $openSsl x509 -in "$d/leaf.pem" -outform DER -out "$d/leaf.cer"
    if ($LASTEXITCODE) { throw 'Fixture certificate conversion failed' }
    Write-Host "Start trusted fixture certificate installation on disposable runner"
    $cert = [Security.Cryptography.X509Certificates.X509Certificate2]::new("$d/leaf.cer")
    $trusted = Start-Process certutil.exe -ArgumentList '-f','-addstore','Root',"$d/leaf.cer" -PassThru -RedirectStandardOutput "$d/trust.log" -RedirectStandardError "$d/trust.err"
    if (!$trusted.WaitForExit(20000)) { Stop-Process -Id $trusted.Id -Force; throw 'Timed out importing the fixture CA' }
    Get-Content "$d/trust.log"
    if ($trusted.ExitCode -ne 0) { Get-Content "$d/trust.err"; throw 'Fixture cert was not trusted' }
    Write-Host "Disposable trust installed; starting loopback"
    $server = Start-Process python -ArgumentList '-u','windows/qa/browser_fixture.py',"$d/leaf.pem","$d/leaf.key" -RedirectStandardOutput "$d/server.log" -RedirectStandardError "$d/server.err" -PassThru
    for ($i=0; $i -lt 30; $i++) {
      if ($server.HasExited) { Get-Content "$d/server.err"; throw 'TLS fixture exited' }
      if (Test-Path "$d/server.log") { if (Select-String -Quiet -SimpleMatch 'FIXTURE_READY' "$d/server.log") { break } }
      Start-Sleep -Seconds 1
    }
    if (!(Select-String -Quiet -SimpleMatch 'FIXTURE_READY' "$d/server.log")) { throw 'TLS fixture not ready on loopback' }
    $env:ADSKILL_UI_SMOKE = '1'
    $env:ADSKILL_SMOKE_RESULT = "$d/result.txt"
    $exe = (Resolve-Path './qa-dist/AdsKill.Windows.exe').Path
    $admin = (New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    Write-Host "Parent has elevated token: $admin"
    if ($admin) {
        Add-Type -Path './windows/qa/StandardSmoke.cs'
        $exit = [StandardSmoke]::Run($exe, (Split-Path $exe))
    } else {
        $p = Start-Process $exe -ArgumentList '--qa-browser' -PassThru
        if (!$p.WaitForExit(120000)) { Stop-Process -Id $p.Id -Force; throw 'UI did not finish in 120 seconds' }
        $exit = $p.ExitCode
    }
    if (Test-Path "$d/result.txt") { Get-Content "$d/result.txt" }
    Get-Content "$d/server.log"
    if ($exit -ne 0) { throw "Non-elevated UI failed (exit $exit)" }
    foreach ($marker in @('NON_ELEVATED=True','TOOLBAR_TLS_FIRST_OK','HOST_BRIDGE_BLOCKED','NAV_BACK_FORWARD_RELOAD_OK','CROSS_ORIGIN_BLOCKED')) {
        if (!(Select-String -Quiet -SimpleMatch $marker "$d/result.txt")) { throw "Missing $marker" }
    }
    $requests = Select-String -SimpleMatch 'FIXTURE /two' "$d/server.log"
    if ($requests.Count -lt 2) { throw 'Reload did not reach local TLS fixture' }
} finally {
    if ($server -and !$server.HasExited) { Stop-Process -Id $server.Id -Force }
    if ($cert) { Remove-Item ("Cert:\LocalMachine\Root\" + $cert.Thumbprint) -Force }
}
