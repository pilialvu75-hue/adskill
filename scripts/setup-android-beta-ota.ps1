param(
    [string]$KeystorePath = (Join-Path $env:LOCALAPPDATA 'AdsKill\BetaSigning\ads-kill-beta.p12'),
    [switch]$CreateNewKey
)
$ErrorActionPreference = 'Stop'
$repository = 'pilialvu75-hue/adskill'
$environment = 'android-beta-signing'
$alias = 'ads-kill-beta'
$fingerprintName = 'ADS_KILL_BETA_CERT_SHA256'
$secretNames = @('ADS_KILL_BETA_KEYSTORE_BASE64','ADS_KILL_BETA_STORE_PASSWORD',
                 'ADS_KILL_BETA_KEY_ALIAS','ADS_KILL_BETA_KEY_PASSWORD')

function Check-CliExit([string]$operation) {
    if ($LASTEXITCODE -ne 0) { throw "Operazione non riuscita: $operation" }
}

function Set-SecretStdin([string]$name, [string]$value) {
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = (Get-Command gh).Source
    $info.Arguments = "secret set $name --repo $repository --env $environment"
    $info.UseShellExecute = $false
    $info.RedirectStandardInput = $true
    $info.CreateNoWindow = $true
    $process = [System.Diagnostics.Process]::Start($info)
    try {
        $process.StandardInput.Write($value)
        $process.StandardInput.Close()
        $process.WaitForExit()
        if ($process.ExitCode -ne 0) { throw "GitHub non ha accettato $name" }
    } finally { $process.Dispose() }
}

Get-Command gh, keytool -ErrorAction Stop | Out-Null
& gh auth status
Check-CliExit 'accesso GitHub'
$variablesJson = & gh variable list --repo $repository --env $environment --json name,value
Check-CliExit 'lettura delle variabili del canale'
$secretsJson = & gh secret list --repo $repository --env $environment --json name
Check-CliExit 'lettura dei soli nomi dei segreti'
$remote = @(($variablesJson | ConvertFrom-Json) | Where-Object name -eq $fingerprintName)
$remoteNames = @(($secretsJson | ConvertFrom-Json) | ForEach-Object name)
$alreadyConfigured = @($secretNames | Where-Object { $remoteNames -contains $_ })

if (!(Test-Path -LiteralPath $KeystorePath)) {
    if ($remote.Count -gt 0 -or $alreadyConfigured.Count -gt 0) {
        throw 'Firma beta gia impostata nel repository. Recupera la chiave originale; nessuna chiave verra sostituita.'
    }
    if (!$CreateNewKey) {
        throw 'Archivio assente. Solo per il primo avvio, riesegui con -CreateNewKey.'
    }
    $folder = Split-Path -Parent $KeystorePath
    if ($folder) { New-Item -ItemType Directory -Path $folder -Force | Out-Null }
    & keytool -genkeypair -keystore $KeystorePath -storetype PKCS12 -alias $alias -keyalg RSA -keysize 3072 -validity 10000 -dname 'CN=ADS Kill Android Beta, O=ADS Kill, C=FR'
    Check-CliExit 'creazione della chiave beta'
}
if ($alreadyConfigured.Count -gt 0 -and $remote.Count -eq 0) {
    throw 'Esistono gia segreti senza impronta confermata. Non li sovrascrivo.'
}

$password = Read-Host 'Password dell archivio della chiave beta' -AsSecureString
$ptr = [IntPtr]::Zero
$plain = $null
$encoded = $null
try {
    $ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($password)
    $plain = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr)
    if ([string]::IsNullOrWhiteSpace($plain)) { throw 'Password vuota.' }
    $passEnv = 'ADSKILL_BETA_KEYTOOL_' + [Guid]::NewGuid().ToString('N')
    try {
        [Environment]::SetEnvironmentVariable($passEnv, $plain, 'Process')
        $pem = & keytool -exportcert -rfc -keystore $KeystorePath -storetype PKCS12 -alias $alias -storepass:env $passEnv
        Check-CliExit 'verifica della chiave locale'
    } finally {
        [Environment]::SetEnvironmentVariable($passEnv, $null, 'Process')
    }
    $cert = (($pem -join '') -replace '-----BEGIN CERTIFICATE-----|-----END CERTIFICATE-----|\s','')
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $hash = [BitConverter]::ToString($sha.ComputeHash([Convert]::FromBase64String($cert))).Replace('-','').ToLowerInvariant() }
    finally { $sha.Dispose() }
    if ($remote.Count -gt 0 -and $remote[0].value.ToLowerInvariant() -ne $hash) {
        throw 'La chiave locale non corrisponde al certificato beta gia impostato. Nessuna modifica.'
    }
    if ($remote.Count -eq 0) {
        & gh variable set $fingerprintName --repo $repository --env $environment --body $hash
        Check-CliExit 'registrazione impronta pubblica'
    }
    if ($alreadyConfigured.Count -lt $secretNames.Count) {
        $encoded = [Convert]::ToBase64String([IO.File]::ReadAllBytes($KeystorePath))
        $values = @($encoded,$plain,$alias,$plain)
        for ($i=0; $i -lt $secretNames.Count; $i++) {
            if ($alreadyConfigured -notcontains $secretNames[$i]) {
                Set-SecretStdin $secretNames[$i] $values[$i]
            }
        }
        $values = $null
    }
    Write-Host "Firma del canale Beta pronta. Conserva una copia cifrata del file .p12 e la password."
} finally {
    $plain = $null
    $encoded = $null
    if ($ptr -ne [IntPtr]::Zero) {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr)
    }
    $password.Dispose()
}
