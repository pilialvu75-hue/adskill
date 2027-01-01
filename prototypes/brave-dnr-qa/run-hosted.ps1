$ErrorActionPreference='Stop'
if ($env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted') { throw 'Disposable hosted runner only' }
$temp=Join-Path $env:RUNNER_TEMP ("brave-dnr-profile-"+[guid]::NewGuid().ToString('N'))
$profile=Join-Path $temp 'profile'
New-Item $temp -ItemType Directory | Out-Null
$proc=$null
try {
    foreach ($key in @('WEBVIEW2_BROWSER_EXECUTABLE_FOLDER','WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS','WEBVIEW2_USER_DATA_FOLDER','HTTPS_PROXY','HTTP_PROXY','ALL_PROXY','NO_PROXY')) { [Environment]::SetEnvironmentVariable($key,$null,'Process') }
    if(Test-Path $profile){throw 'Profile must not exist'}
    $app=Join-Path $env:GITHUB_WORKSPACE 'prototypes/brave-dnr-qa/bin/Release/net10.0-windows/Brave.Dnr.Qa.dll'
    $argsText='"'+$app+'" "'+$profile+'"'
    $proc=Start-Process dotnet -ArgumentList $argsText -PassThru -RedirectStandardOutput "$temp/app.log" -RedirectStandardError "$temp/app.err"
    if(!$proc.WaitForExit(60000)){Stop-Process -Id $proc.Id -Force;throw 'Profile diagnostic timeout'}
    $appLines=Get-Content "$temp/app.log"
    $appLines|Write-Host
    Get-Content "$temp/app.err"|Write-Host
    if($proc.ExitCode -ne 0){throw ('Profile precondition diagnostic refused: '+$proc.ExitCode)}
    if($appLines -cnotcontains 'DNR_PROFILE_PRECONDITION_PASS_NO_INSTALL'){throw 'Missing diagnostic-only success receipt'}
} finally {
    if($proc -and !$proc.HasExited){Stop-Process -Id $proc.Id -Force -ErrorAction Continue}
    if(Test-Path $temp){Remove-Item $temp -Recurse -Force -ErrorAction Continue}
}
