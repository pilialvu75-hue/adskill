$ErrorActionPreference='Stop'
if ($env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted') { throw 'Disposable hosted runner only' }
$chunk=[guid]::NewGuid().ToString('N')
$temp=Join-Path $env:RUNNER_TEMP ("ordinary-strict-"+$chunk)
$ordinary=Join-Path $temp 'ordinary-profile'
$strict=Join-Path $temp 'strict-profile'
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
    $server=Start-Process python -ArgumentList '-u','prototypes/ordinary-strict-browser-qa/fixture.py',"$temp/leaf.pem","$temp/leaf.key" -PassThru -RedirectStandardOutput "$temp/server.log" -RedirectStandardError "$temp/server.err"
    for($i=0;$i -lt 20;$i++){
        if($server.HasExited){
            $finite=@(Get-Content "$temp/server.log" -ErrorAction SilentlyContinue|Where-Object {$_ -cin @('LANE_STARTUP_HTTP_BIND','LANE_STARTUP_HTTPS_BIND','LANE_STARTUP_TLS')})
            if($finite.Count -eq 1){Write-Host $finite[0]}else{Write-Host 'LANE_STARTUP_UNKNOWN'}
            throw 'Closed loopback server exited'
        }
        if((Test-Path "$temp/server.log") -and (Select-String -Quiet -SimpleMatch 'LANE_FIXTURE_READY' "$temp/server.log")){break}
        Start-Sleep -Seconds 1
    }
    if(!(Select-String -Quiet -SimpleMatch 'LANE_FIXTURE_READY' "$temp/server.log")){throw 'Closed loopback server not ready'}
    $app=Join-Path $env:GITHUB_WORKSPACE 'prototypes/ordinary-strict-browser-qa/bin/Release/net10.0-windows/Ordinary.Strict.Browser.Qa.dll'
    $extension=Join-Path $temp ('extension-'+[guid]::NewGuid().ToString('N'))
    New-Item $extension -ItemType Directory | Out-Null
    Copy-Item 'prototypes/ordinary-strict-browser-qa/extension/manifest.json','prototypes/ordinary-strict-browser-qa/extension/rules.json' $extension
    $extension=[IO.Path]::GetFullPath($extension)
    if((Test-Path $ordinary) -or (Test-Path $strict)){throw 'Profiles must not exist'}
    $argsText='"'+$app+'" "'+$ordinary+'" "'+$strict+'" "'+$extension+'" "'+"$temp/server.log"+'"'
    $proc=Start-Process dotnet -ArgumentList $argsText -PassThru -RedirectStandardOutput "$temp/app.log" -RedirectStandardError "$temp/app.err"
    if(!$proc.WaitForExit(200000)){Stop-Process -Id $proc.Id -Force;throw 'Ordinary/strict fixture timeout'}
    $appLines=Get-Content "$temp/app.log"
    $appLines|Write-Host
    Get-Content "$temp/app.err"|Write-Host
    $serverLines=Get-Content "$temp/server.log"
    $serverLines|Write-Host
    if($proc.ExitCode -ne 0){throw ('Ordinary/strict lab exited '+$proc.ExitCode)}
    foreach($marker in @('LANE_ORDINARY_EXTENSION_ADDED','LANE_ORDINARY_AUTH_SHAPED_PASS','LANE_ORDINARY_LINK_HISTORY_PASS','LANE_ORDINARY_SCRIPT_PASS','LANE_ORDINARY_POPUP_DENIED','LANE_UNSAFE_DENIED http','LANE_UNSAFE_DENIED private','LANE_UNSAFE_DENIED file','LANE_UNSAFE_DENIED external','LANE_ORDINARY_TRANSPORT_DENIED http','LANE_STRICT_ZERO_WIRE_PROFILE_PASS','LANE_EXTENSION_REMOVED_RESTORED_PASS','LANE_LAB_PASS')){
        if($appLines -cnotcontains $marker){throw "Missing $marker"}
    }
    foreach($marker in @('LANE_WIRE baseline GET','LANE_WIRE start GET','LANE_WIRE login GET','LANE_WIRE verify POST','LANE_WIRE callback GET','LANE_WIRE home GET','LANE_WIRE link GET','LANE_WIRE check GET','LANE_COOKIE check present=1','LANE_WIRE js_start GET','LANE_WIRE js_end GET','LANE_WIRE strict_check GET','LANE_COOKIE strict_check present=0','LANE_WIRE strict_start GET','LANE_WIRE restored GET')){
        if($serverLines -cnotcontains $marker){throw "Missing $marker"}
    }
    if(@($serverLines|Where-Object {$_ -ceq 'LANE_UNAPPROVED_WIRE' -or $_ -ceq 'LANE_UNSAFE_HTTP_WIRE' -or $_ -clike 'LANE_WIRE strict_denied *' -or $_ -clike 'LANE_WIRE strict_child *' -or $_ -clike 'LANE_WIRE strict_popup *' -or $_ -clike 'LANE_WIRE popup *' -or $_ -ceq 'LANE_COOKIE strict_check present=1'}).Count -ne 0){throw 'Unexpected wire or profile crossover'}
    foreach($ad in @('ad_frame','ad_script')){
        if(@($serverLines|Where-Object {$_ -ceq "LANE_WIRE $ad GET"}).Count -ne 2){throw 'Targeted extension baseline/restore count'}
    }
    foreach($legit in @('legit_frame','legit_script')){
        if(@($serverLines|Where-Object {$_ -ceq "LANE_WIRE $legit GET"}).Count -lt 3){throw 'Legitimate frame/script not preserved'}
    }
    Write-Host 'LANE_CLOSED_NETWORK_PASS'
} finally {
    if($proc -and !$proc.HasExited){Stop-Process -Id $proc.Id -Force -ErrorAction Continue}
    if($server -and !$server.HasExited){Stop-Process -Id $server.Id -Force -ErrorAction Continue}
    if($cert){
        $certPath="Cert:\LocalMachine\Root\"+$cert.Thumbprint
        if(Test-Path $certPath){Remove-Item $certPath -Force}
        if(Test-Path $certPath){throw 'Disposable certificate cleanup failed'}
        Write-Host 'LANE_CERT_CLEANUP_CONFIRMED'
    }
    for($i=0;$i -lt 12 -and (Test-Path $temp);$i++){Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue; if(Test-Path $temp){Start-Sleep -Milliseconds 500}}
    if(Test-Path $temp){throw 'Disposable profile cleanup incomplete'}
    Write-Host 'LANE_DISPOSABLE_PROFILES_REMOVED'
}
