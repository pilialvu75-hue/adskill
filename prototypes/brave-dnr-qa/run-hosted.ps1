$ErrorActionPreference='Stop'
if ($env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted') { throw 'Disposable hosted runner only' }
$chunk=[guid]::NewGuid().ToString('N')
$temp=Join-Path $env:RUNNER_TEMP ("brave-dnr-"+$chunk)
$profile=Join-Path $temp 'profile'
New-Item $temp -ItemType Directory | Out-Null
$server=$proc=$cert=$null
try {
    foreach ($key in @('WEBVIEW2_BROWSER_EXECUTABLE_FOLDER','WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS','WEBVIEW2_USER_DATA_FOLDER','HTTPS_PROXY','HTTP_PROXY','ALL_PROXY','NO_PROXY')) { [Environment]::SetEnvironmentVariable($key,$null,'Process') }
    # Reuse the established closed-browser fixture recipe (one-day disposable
    # runner-only certificate, exact three reserved SANs, explicit removal).
    $openssl='C:\Program Files\Git\usr\bin\openssl.exe'
    & $openssl req -x509 -newkey rsa:2048 -nodes -days 1 -subj '/CN=reader.example.com' -addext 'subjectAltName=DNS:reader.example.com,DNS:ads.example.net,DNS:unrelated.example.org' -addext 'extendedKeyUsage=serverAuth' -keyout "$temp/leaf.key" -out "$temp/leaf.pem"
    if($LASTEXITCODE){throw 'Fixture cert generation failed'}
    & $openssl x509 -in "$temp/leaf.pem" -outform DER -out "$temp/leaf.cer"
    if($LASTEXITCODE){throw 'Fixture cert conversion failed'}
    $cert=[Security.Cryptography.X509Certificates.X509Certificate2]::new("$temp/leaf.cer")
    $trusted=Start-Process certutil.exe -ArgumentList '-f','-addstore','Root',"$temp/leaf.cer" -PassThru -RedirectStandardOutput "$temp/trust.log" -RedirectStandardError "$temp/trust.err"
    if(!$trusted.WaitForExit(20000)){Stop-Process -Id $trusted.Id -Force;throw 'Fixture trust timeout'}
    if($trusted.ExitCode -ne 0){throw 'Fixture trust import failed'}
    if(!(Test-Path ("Cert:\LocalMachine\Root\"+$cert.Thumbprint))){throw 'Fixture trust receipt absent'}
    $server=Start-Process python -ArgumentList '-u','prototypes/brave-dnr-qa/fixture.py',"$temp/leaf.pem","$temp/leaf.key" -PassThru -RedirectStandardOutput "$temp/server.log" -RedirectStandardError "$temp/server.err"
    for($i=0;$i -lt 20;$i++){
        if($server.HasExited){throw 'Closed loopback server exited'}
        if((Test-Path "$temp/server.log") -and (Select-String -Quiet -SimpleMatch 'DNR_FIXTURE_READY' "$temp/server.log")){break}
        Start-Sleep -Seconds 1
    }
    if(!(Select-String -Quiet -SimpleMatch 'DNR_FIXTURE_READY' "$temp/server.log")){throw 'Closed loopback server not ready'}
    $app=Join-Path $env:GITHUB_WORKSPACE 'prototypes/brave-dnr-qa/bin/Release/net10.0-windows/Brave.Dnr.Qa.dll'
    $extension=Join-Path $temp ('extension-'+[guid]::NewGuid().ToString('N'))
    New-Item $extension -ItemType Directory | Out-Null
    Copy-Item 'prototypes/brave-dnr-qa/extension/manifest.json','prototypes/brave-dnr-qa/extension/rules.json' $extension
    $extension=[IO.Path]::GetFullPath($extension)
    if(Test-Path $profile){throw 'Profile must not exist'}
    $argsText='"'+$app+'" "'+$extension+'" "'+$profile+'" "'+"$temp/server.log"+'"'
    $proc=Start-Process dotnet -ArgumentList $argsText -PassThru -RedirectStandardOutput "$temp/app.log" -RedirectStandardError "$temp/app.err"
    if(!$proc.WaitForExit(170000)){Stop-Process -Id $proc.Id -Force;throw 'DNR fixture timeout'}
    $appLines=Get-Content "$temp/app.log"
    $appLines|Write-Host
    Get-Content "$temp/app.err"|Write-Host
    $serverLines=Get-Content "$temp/server.log"
    $serverLines|Write-Host
    if($proc.ExitCode -ne 0){throw ('DNR lab exited '+$proc.ExitCode)}
    foreach($marker in @('DNR_BASELINE_ALL_ROUTES_PASS','DNR_EXTENSION_ADDED_ENABLED_EXACT_DELTA','DNR_EXTENSION_REMOVED_BASELINE_RESTORED','DNR_LAB_DOM_ALL_PHASES_PASS')){
        if($appLines -cnotcontains $marker){throw "Missing $marker"}
    }
    if($serverLines -ccontains 'DNR_UNAPPROVED_REQUEST'){throw 'Unapproved fixture request'}
    foreach($phase in @('base','base_unrelated','base_firstparty','enabled','unrelated','firstparty','removed','removed_unrelated','removed_firstparty')){
        $blocked=$phase -ceq 'enabled'
        $outcome=if($blocked){'blocked'}else{'loaded'}
        if($appLines -cnotcontains "DNR_DOM_PASS $phase ads=$outcome exception=loaded legitimate=loaded content=loaded"){throw "DOM outcome missing $phase"}
        foreach($kind in @('document','exception','content_image','content_script','legitimate','media')){
            if($serverLines -cnotcontains "DNR_SERVER $phase $kind"){throw "Expected neutral closed network hit $phase $kind"}
        }
        foreach($kind in @('ad_image','ad_script')){
            $seen=$serverLines -ccontains "DNR_SERVER $phase $kind"
            if($seen -eq $blocked){throw "Actual TLS hit contradicts expected DNR outcome $phase $kind"}
        }
    }
    Write-Host 'DNR_NETWORK_PASS baseline allow, enabled block + exception, unrelated third party allow, first party allow, removed restore; no app request interception.'
} finally {
    if($proc -and !$proc.HasExited){Stop-Process -Id $proc.Id -Force -ErrorAction Continue}
    if($server -and !$server.HasExited){Stop-Process -Id $server.Id -Force -ErrorAction Continue}
    if($cert){
        $certPath="Cert:\LocalMachine\Root\"+$cert.Thumbprint
        if(Test-Path $certPath){Remove-Item $certPath -Force}
        if(Test-Path $certPath){throw 'Disposable certificate cleanup failed'}
        Write-Host 'DNR_CERT_CLEANUP_CONFIRMED'
    }
    for($i=0;$i -lt 12 -and (Test-Path $temp);$i++){Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue; if(Test-Path $temp){Start-Sleep -Milliseconds 500}}
    if(Test-Path $temp){throw 'Disposable profile cleanup incomplete'}
    Write-Host 'DNR_DISPOSABLE_PROFILE_REMOVED'
}
