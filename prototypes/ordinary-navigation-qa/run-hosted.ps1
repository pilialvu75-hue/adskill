$ErrorActionPreference='Stop'
if ($env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted') { throw 'Disposable hosted runner only' }
$chunk=[guid]::NewGuid().ToString('N')
$temp=Join-Path $env:RUNNER_TEMP ("ordinary-nav-"+$chunk)
$profile=Join-Path $temp 'profile'
New-Item $temp -ItemType Directory | Out-Null
$server=$proc=$cert=$null
try {
    foreach ($key in @('WEBVIEW2_BROWSER_EXECUTABLE_FOLDER','WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS','WEBVIEW2_USER_DATA_FOLDER','HTTPS_PROXY','HTTP_PROXY','ALL_PROXY','NO_PROXY')) { [Environment]::SetEnvironmentVariable($key,$null,'Process') }
    # Reuse the established closed-browser fixture recipe (one-day disposable
    # runner-only certificate, exact three reserved SANs, explicit removal).
    $openssl='C:\Program Files\Git\usr\bin\openssl.exe'
    & $openssl req -x509 -newkey rsa:2048 -nodes -days 1 -subj '/CN=reader.example.com' -addext 'subjectAltName=DNS:reader.example.com,DNS:identity.example.net,DNS:end.example.org' -addext 'extendedKeyUsage=serverAuth' -keyout "$temp/leaf.key" -out "$temp/leaf.pem"
    if($LASTEXITCODE){throw 'Fixture cert generation failed'}
    & $openssl x509 -in "$temp/leaf.pem" -outform DER -out "$temp/leaf.cer"
    if($LASTEXITCODE){throw 'Fixture cert conversion failed'}
    $cert=[Security.Cryptography.X509Certificates.X509Certificate2]::new("$temp/leaf.cer")
    $trusted=Start-Process certutil.exe -ArgumentList '-f','-addstore','Root',"$temp/leaf.cer" -PassThru -RedirectStandardOutput "$temp/trust.log" -RedirectStandardError "$temp/trust.err"
    if(!$trusted.WaitForExit(20000)){Stop-Process -Id $trusted.Id -Force;throw 'Fixture trust timeout'}
    if($trusted.ExitCode -ne 0){throw 'Fixture trust import failed'}
    if(!(Test-Path ("Cert:\LocalMachine\Root\"+$cert.Thumbprint))){throw 'Fixture trust receipt absent'}
    $server=Start-Process python -ArgumentList '-u','prototypes/ordinary-navigation-qa/fixture.py',"$temp/leaf.pem","$temp/leaf.key" -PassThru -RedirectStandardOutput "$temp/server.log" -RedirectStandardError "$temp/server.err"
    for($i=0;$i -lt 20;$i++){
        if($server.HasExited){
            $finite=@(Get-Content "$temp/server.log" -ErrorAction SilentlyContinue|Where-Object {$_ -cin @('NAV_FIXTURE_STARTUP_HTTP_BIND','NAV_FIXTURE_STARTUP_HTTPS_BIND','NAV_FIXTURE_STARTUP_TLS')})
            if($finite.Count -eq 1){Write-Host $finite[0]}else{Write-Host 'NAV_FIXTURE_STARTUP_UNKNOWN'}
            throw 'Closed loopback server exited'
        }
        if((Test-Path "$temp/server.log") -and (Select-String -Quiet -SimpleMatch 'NAV_FIXTURE_READY' "$temp/server.log")){break}
        Start-Sleep -Seconds 1
    }
    if(!(Select-String -Quiet -SimpleMatch 'NAV_FIXTURE_READY' "$temp/server.log")){throw 'Closed loopback server not ready'}
    $app=Join-Path $env:GITHUB_WORKSPACE 'prototypes/ordinary-navigation-qa/bin/Release/net10.0-windows/Ordinary.Navigation.Qa.dll'
    if(Test-Path $profile){throw 'Profile must not exist'}
    $argsText='"'+$app+'" "'+$profile+'" "'+"$temp/server.log"+'"'
    $proc=Start-Process dotnet -ArgumentList $argsText -PassThru -RedirectStandardOutput "$temp/app.log" -RedirectStandardError "$temp/app.err"
    if(!$proc.WaitForExit(170000)){Stop-Process -Id $proc.Id -Force;throw 'Navigation fixture timeout'}
    $appLines=Get-Content "$temp/app.log"
    $appLines|Write-Host
    Get-Content "$temp/app.err"|Write-Host
    $serverLines=Get-Content "$temp/server.log"
    $serverLines|Write-Host
    if($proc.ExitCode -ne 0){throw ('Navigation lab exited '+$proc.ExitCode)}
    foreach($marker in @('NAV_PHASE_PASS login','NAV_PHASE_PASS home','NAV_PHASE_PASS link','NAV_HISTORY_PASS','NAV_PHASE_PASS js_end','NAV_STRICT_SEPARATION_PASS','NAV_LAB_PASS','NAV_POPUP_BLOCKED','NAV_CHILD_EVENT','NAV_UNSAFE_BLOCKED')){
        if($appLines -cnotcontains $marker){throw "Missing $marker"}
    }
    foreach($marker in @('NAV_WIRE start GET','NAV_WIRE login GET','NAV_WIRE verify POST','NAV_WIRE callback GET','NAV_WIRE home GET','NAV_WIRE link GET','NAV_WIRE js_start GET','NAV_WIRE js_end GET','NAV_WIRE strict_start GET')){
        if($serverLines -cnotcontains $marker){throw "Missing $marker"}
    }
    if(@($serverLines|Where-Object {$_ -clike 'NAV_UNAPPROVED_WIRE' -or $_ -clike 'NAV_UNSAFE_HTTP_WIRE' -or $_ -clike 'NAV_WIRE strict_denied *' -or $_ -clike 'NAV_WIRE popup *' -or $_ -clike 'NAV_WIRE unsafe *'}).Count -ne 0){throw 'Unexpected wire'}
    Write-Host 'NAV_CLOSED_NETWORK_PASS'
} finally {
    if($proc -and !$proc.HasExited){Stop-Process -Id $proc.Id -Force -ErrorAction Continue}
    if($server -and !$server.HasExited){Stop-Process -Id $server.Id -Force -ErrorAction Continue}
    if($cert){
        $certPath="Cert:\LocalMachine\Root\"+$cert.Thumbprint
        if(Test-Path $certPath){Remove-Item $certPath -Force}
        if(Test-Path $certPath){throw 'Disposable certificate cleanup failed'}
        Write-Host 'NAV_CERT_CLEANUP_CONFIRMED'
    }
    for($i=0;$i -lt 12 -and (Test-Path $temp);$i++){Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue; if(Test-Path $temp){Start-Sleep -Milliseconds 500}}
    if(Test-Path $temp){throw 'Disposable profile cleanup incomplete'}
    Write-Host 'NAV_DISPOSABLE_PROFILE_REMOVED'
}
