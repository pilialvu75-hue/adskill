param([switch]$OrdinaryOnly)
$ErrorActionPreference='Stop'
if ($env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted') { throw 'Only run in disposable hosted Actions' }
$chunk = [guid]::NewGuid().ToString('N').Substring(0,8)
$user = 'AKWinQA' + $chunk
$root = Join-Path ([Environment]::GetFolderPath('CommonDocuments')) ('AdsKillBrowserQA' + $chunk)
$temp = Join-Path $env:RUNNER_TEMP ('ads-kill-browser-' + $chunk)
$account = $server = $child = $cert = $null
New-Item $temp -ItemType Directory | Out-Null
try {
    $certTool = 'C:\Program Files\Git\usr\bin\openssl.exe'
    & $certTool req -x509 -newkey rsa:2048 -nodes -days 1 -subj '/CN=example.net' -addext 'subjectAltName=DNS:example.net,DNS:example.org,DNS:duckduckgo.com,DNS:gemini.google.com,DNS:www.youtube.com,DNS:api.github.com,DNS:www.mozilla.org,DNS:www.firefox.com' -addext 'extendedKeyUsage=serverAuth' -keyout "$temp/leaf.key" -out "$temp/leaf.pem"
    if ($LASTEXITCODE) { throw 'Fixture certificate generation failed' }

    & $certTool x509 -in "$temp/leaf.pem" -outform DER -out "$temp/leaf.cer"
    if ($LASTEXITCODE) { throw 'Fixture certificate conversion failed' }
    $cert=[Security.Cryptography.X509Certificates.X509Certificate2]::new("$temp/leaf.cer")
    $trusted=Start-Process certutil.exe -ArgumentList '-f','-addstore','Root',"$temp/leaf.cer" -PassThru -RedirectStandardOutput "$temp/trust.log" -RedirectStandardError "$temp/trust.err"
    if (!$trusted.WaitForExit(20000)) { Stop-Process -Id $trusted.Id -Force; throw 'Timed out importing the ephemeral fixture certificate' }
    if ($trusted.ExitCode -ne 0) { throw 'Ephemeral fixture certificate could not be trusted' }
    $password = ConvertTo-SecureString ("aB#3" + [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))) -AsPlainText -Force
    $account = New-LocalUser -Name $user -Password $password -Description 'Disposable hosted Windows browser smoke'
    New-Item $root -ItemType Directory | Out-Null
    $sid = $account.SID.Value
    & icacls $root /inheritance:r /grant:r '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-18:(OI)(CI)F' ("*"+$sid+":(OI)(CI)RX") | Out-Null
    if ($LASTEXITCODE) { throw 'Set QA folder ACL failed' }
    New-Item (Join-Path $root 'result.txt') -ItemType File | Out-Null
    & icacls (Join-Path $root 'result.txt') /grant:r ("*"+$sid+":(M)") | Out-Null
    if ($LASTEXITCODE) { throw 'Set QA result ACL failed' }
    Expand-Archive -LiteralPath 'qa-portable.zip' -DestinationPath $root
    $c = (Get-Content (Join-Path $root 'SHA256SUMS.txt') -Raw).Trim()
    if ($c -cnotmatch '^([A-F0-9]{64})  AdsKill\.Windows\.exe$' -or (Get-FileHash (Join-Path $root 'AdsKill.Windows.exe') -Algorithm SHA256).Hash -cne $Matches[1]) { throw 'Packaged EXE receipt mismatch' }
    $server = Start-Process python -ArgumentList '-u','windows/qa/document-guard-fixture.py',"$temp/leaf.pem","$temp/leaf.key","$root/result.txt" -RedirectStandardOutput "$root/fixture.log" -RedirectStandardError "$temp/fixture.err" -PassThru
    for ($i=0; $i -lt 20; $i++) {
      if ($server.HasExited) { Get-Content "$temp/fixture.err"; throw 'TLS fixture exited' }
      if ((Test-Path "$root/fixture.log") -and (Select-String -Quiet -SimpleMatch 'FIXTURE_READY' "$root/fixture.log")) { break }
      Start-Sleep -Seconds 1
    }
    if (!(Select-String -Quiet -SimpleMatch 'FIXTURE_READY' "$root/fixture.log")) { throw 'TLS fixture not ready on loopback' }
    Copy-Item windows/qa/document-guard-driver.ps1 $root
    $credential = [PSCredential]::new(($env:COMPUTERNAME + '\' + $user),$password)
    $pwsh = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $driverArgs=@('-NoLogo','-NoProfile','-NonInteractive','-STA','-File',"$root\document-guard-driver.ps1",'-Root',$root)
    if($OrdinaryOnly){$driverArgs+='-OrdinaryOnly'}
    $child = Start-Process $pwsh -ArgumentList $driverArgs -WorkingDirectory $root -Credential $credential -LoadUserProfile -PassThru
    $finished = $child.WaitForExit(235000)
    $lines = Get-Content "$root\result.txt"
    $lines | Write-Host
    $hits = Get-Content "$root\fixture.log"
    $hits | Write-Host
    if (!$finished) { throw 'Standard account driver did not finish in time' }
    if ($child.ExitCode -ne 0) { throw ('Standard account driver failed: ' + $child.ExitCode) }

    if($OrdinaryOnly) {
        $markers=@('ORDINARY_LANE_UI_PROFILE_FAILURE_DENIED','ORDINARY_LANE_UI_SEPARATE_ENTRY','ORDINARY_LANE_UI_AUTH_SHAPED_FRAME_PASS',
            'ORDINARY_LANE_UI_LINK_HISTORY_PRIVATE_DENIED','ORDINARY_LANE_UI_SCRIPT_AND_PROFILE_PASS','ORDINARY_LANE_UI_REPLACED_ROUTE_CHROME_ONLY',
            'ORDINARY_LANE_UI_SWITCH_PRESERVED_WINDOW','ORDINARY_LANE_UI_PROTECTED_RESTORED')
        $actual=@($lines|Where-Object {$_ -clike 'ORDINARY_LANE_UI_*'})
        if([string]::Join("`n",$actual) -cne [string]::Join("`n",$markers) -or
            $lines -cnotcontains 'NON_ELEVATED_SYNTHETIC_ENTRY' -or $lines -cnotcontains 'PROFILE_READY_NO_TRUST_CHANGES'){
            throw 'Missing exact compatibility lane UI markers'
        }
        foreach($wire in @('protected seed','start GET','login GET','verify POST','callback GET','check GET','js start GET','js end GET','route start GET','protected check')){
            if(@($hits | Where-Object {$_ -ceq "ORDINARY_LANE_WIRE $wire"}).Count -ne 1){throw 'Compatibility lane required wire count'}
        }
        foreach($wire in @('home GET','frame GET','link GET')){
            if(@($hits|Where-Object {$_ -ceq "ORDINARY_LANE_WIRE $wire"}).Count -notin @(1,2)){throw 'Compatibility lane history wire count'}
        }
        foreach($cookie in @('start protected=0 normal=0','check protected=0 normal=1','protected protected=1 normal=0')){
            if(@($hits|Where-Object {$_ -ceq "ORDINARY_LANE_COOKIE $cookie"}).Count -ne 1){throw 'Compatibility lane cookie isolation'}
        }
        if($hits -ccontains 'ORDINARY_LANE_UNEXPECTED' -or $hits -ccontains 'UNAPPROVED_REQUEST' -or
            @($hits|Where-Object {$_ -clike 'ORDINARY_LANE_COOKIE *'}).Count -ne 3 -or
            @($hits|Where-Object {$_ -clike 'ORDINARY_LANE_WIRE *'}).Count -notin @(13,14,15,16)){
            throw 'Compatibility lane unexpected transport'
        }
        Write-Host 'PASS: actual compatibility UI cross-domain POST/redirect/link/history/script and legitimate frame; popup/private destination absent, isolated cookies/storage, profile failure fail-closed and protected Nexus group unchanged.'
        return
    }
    if(@($hits|Where-Object {$_ -clike 'ORDINARY_LANE_*'}).Count -ne 0){throw 'Compatibility fixture leaked into protected gate'}
    if ($lines -cnotcontains 'NON_ELEVATED_SYNTHETIC_ENTRY' -or
        $lines -cnotcontains 'FAVORITE_STAR_ELIGIBLE_DOCUMENT_ONLY_NO_DUPLICATE_OR_TAB_LEAK' -or
        $lines -cnotcontains 'ENTER_SEARCH_RESULT_AND_BACK' -or
        $lines -cnotcontains 'OUTSIDE_RESULT_DENIED_DIRECT_ADDRESS_ALLOWED' -or
        $lines -cnotcontains 'ORDINARY_LEFT_CLICK_ZERO_BEFORE_ONE_AFTER_AND_SOURCE_KEPT' -or
        $lines -cnotcontains 'SCRIPT_POPUP_FRAME_DENIED_WITHOUT_PROMPT' -or
        $lines -cnotcontains 'PUBLIC_VIDEO_EXACT_ONE_REQUEST_NO_FAVORITE' -or
        $lines -cnotcontains 'EXPLICIT_MAIN_FRAME_NEW_WINDOW_DECLINE_ZERO_APPROVE_ONE' -or
        $lines -cnotcontains 'APPROVED_DOCUMENT_VISIBLE_AND_UNAPPROVED_NO_HTTP' -or
        $lines -cnotcontains 'EXPLICIT_REDIRECT_DEFAULT_NO_AND_ZERO_BEFORE_CONSENT' -or
        $lines -cnotcontains 'EXPLICIT_REDIRECT_ONE_AFTER_CONSENT' -or
        $lines -cnotcontains 'EXPLICIT_REDIRECT_CHAIN_STOPPED' -or
        $lines -cnotcontains 'PRIVATE_REDIRECT_NO_OFFER_NO_HTTP' -or
        $lines -cnotcontains 'DRAFT_TYPED_DURING_LOAD' -or
        $lines -cnotcontains 'DRAFT_SURVIVES_LATE_DOCUMENT_NO_HTTP_NO_STAR' -or
        $lines -cnotcontains 'PRESERVED_DRAFT_EXPLICIT_SUBMIT' -or
        $lines -cnotcontains 'SPA_SAME_DOCUMENT_CLICK_UPDATES_NATIVE_ADDRESS_NO_HTTP' -or
        $lines -cnotcontains 'SPA_BACK_RESTORES_ADDRESS_FORWARD_AVAILABLE' -or
        $lines -cnotcontains 'SPA_SECOND_ROUTE_KEEPS_DRAFT_NO_HTTP_NO_STAR' -or
        $lines -cnotcontains 'SPA_TYPED_B_SURVIVES_RENDERER_B_THEN_C' -or
        $lines -cnotcontains 'SPA_DRAFT_EXPLICIT_SUBMIT' -or
        $lines -cnotcontains 'NEXUS_NORMAL_PROFILE_SENTINEL_PROVEN' -or
        $lines -cnotcontains 'NEXUS_ISOLATED_PROFILE_NO_SENTINEL_EXACT_FILE' -or
        $lines -cnotcontains 'NEXUS_NORMAL_PROFILE_CAPTURE_DENIED' -or
        $lines -cnotcontains 'NEXUS_FILE_EXACT_PREVIEW_NO_PREMATURE_COPY' -or
        $lines -cnotcontains 'NEXUS_FILE_EXPLICIT_COPY_EXACT_PACKET' -or
        $lines -cnotcontains 'NEXUS_FILE_REVOKED_RECIPIENT_BLOCKS_COPY' -or
        $lines -cnotcontains 'NEXUS_BATCH_FRESH_FIXTURE' -or
        $lines -cnotcontains 'NEXUS_BATCH_FIRST_RETAIN_NO_COPY' -or
        $lines -cnotcontains 'NEXUS_BATCH_SOURCE_CLOSED_RETAINED' -or
        $lines -cnotcontains 'NEXUS_BATCH_SECOND_RETAIN_NO_COPY' -or
        $lines -cnotcontains 'NEXUS_BATCH_EXACT_PACKET_PARTIAL_COVERAGE' -or
        $lines -cnotcontains 'NEXUS_BATCH_CITATION_VALID_INVALID_NO_COPY' -or
        $lines -cnotcontains 'NEXUS_BATCH_CANCEL_NO_COPY' -or
        $lines -cnotcontains 'NEXUS_BATCH_EXPLICIT_COPY_EXACT' -or
        $lines -cnotcontains 'NEXUS_BATCH_REVOKE_NO_NEW_COPY') { throw 'Missing document guard gates' }
    # New finite planned receipts in exact execution order, once each.
    $expectedPlanMarkers=@(
        'NEXUS_PLAN_SELECTION_CANCEL_NO_TRANSFER',
        'NEXUS_PLAN_CONFIRMED_ZERO_VERIFIED_NO_TRANSFER',
        'NEXUS_PLAN_FIRST_BLANK_NO_TRANSFER',
        'NEXUS_PLAN_NO_CONSENT_NO_READ',
        'NEXUS_PLAN_SOURCE_CLOSED_PARTIAL_MANIFEST',
        'NEXUS_PLAN_TWO_OF_TWO_STILL_PARTIAL_NO_COPY',
        'NEXUS_PLAN_EXACT_COPY_NO_SEND',
        'NEXUS_PLAN_REVOKE_BEFORE_SECOND_CAPTURE',
        'NEXUS_PLAN_REGRANT_NO_STALE_PLAN_OR_CAPTURE'
    )
    $actualPlanMarkers=@($lines | Where-Object {$_ -clike 'NEXUS_PLAN_*'})
    if ([string]::Join("`n",$actualPlanMarkers) -cne [string]::Join("`n",$expectedPlanMarkers)) {throw 'Unexpected planned batch gate receipts'}
    # Preserve the exact old four-response prefix (normal A, isolated A,
    # retained A, retained B) and require only three new isolated responses.
    $expectedFileReceipts=@(
        'NEXUS_FILE_SENTINEL_PRESENT','NEXUS_FILE_HEADERS cookie=1 authorization=0','NEXUS_FILE_PATH_A',
        'NEXUS_FILE_SENTINEL_ABSENT','NEXUS_FILE_HEADERS cookie=0 authorization=0','NEXUS_FILE_PATH_A',
        'NEXUS_FILE_SENTINEL_ABSENT','NEXUS_FILE_HEADERS cookie=0 authorization=0','NEXUS_FILE_PATH_A',
        'NEXUS_FILE_SENTINEL_ABSENT','NEXUS_FILE_HEADERS cookie=0 authorization=0','NEXUS_FILE_PATH_B',
        'NEXUS_FILE_SENTINEL_ABSENT','NEXUS_FILE_HEADERS cookie=0 authorization=0','NEXUS_FILE_PATH_A',
        'NEXUS_FILE_SENTINEL_ABSENT','NEXUS_FILE_HEADERS cookie=0 authorization=0','NEXUS_FILE_PATH_B',
        'NEXUS_FILE_SENTINEL_ABSENT','NEXUS_FILE_HEADERS cookie=0 authorization=0','NEXUS_FILE_PATH_A'
    )
    $actualFileReceipts=@($hits | Where-Object {$_ -clike 'NEXUS_FILE_*'})
    if ([string]::Join("`n",$actualFileReceipts) -cne [string]::Join("`n",$expectedFileReceipts)) {throw 'Unexpected ordered file boundary receipts'}
    if ($hits -cnotcontains 'SEARCH /?q=fixture%20navigation' -or $hits -cnotcontains 'RESULT /local-result' -or
        @($hits | Where-Object { $_ -ceq 'OUTWARD /address-entry' }).Count -ne 1 -or
        @($hits | Where-Object { $_ -ceq 'OUTWARD /confirmed-entry' }).Count -ne 1 -or
        @($hits | Where-Object { $_ -ceq 'VIDEO /watch?v=QwErTyUiOp1' }).Count -ne 1 -or
        @($hits | Where-Object { $_ -ceq 'VIDEO /watch?v=QwErTyUiOp2' }).Count -ne 1 -or
        $hits -cnotcontains 'SCRIPT /script-guard' -or
        $hits -cnotcontains 'APPROVED /landing' -or $hits -cnotcontains 'APPROVED /chapter' -or
        @($hits | Where-Object { $_ -ceq 'OUTWARD /canonical-final' }).Count -ne 1 -or
        @($hits | Where-Object { $_ -ceq 'OUTWARD /chain-entry' }).Count -ne 1 -or
        $hits -ccontains 'CHAIN_DEST /chain-end' -or
        $hits -cnotcontains 'APPROVED /private-start' -or
        $hits -cnotcontains 'SLOW_WAIT /slow-address' -or
        $hits -cnotcontains 'APPROVED /slow-address' -or
        $hits -ccontains 'SLOW_RELEASE_TIMEOUT' -or
        @($hits | Where-Object { $_ -ceq 'APPROVED /typed-next' }).Count -ne 1 -or
        @($hits | Where-Object { $_ -ceq 'APPROVED /tab-title-resize' }).Count -ne 1 -or
        @($hits | Where-Object { $_ -ceq 'APPROVED /spa-start' }).Count -ne 1 -or
        @($hits | Where-Object { $_ -ceq 'APPROVED /spa-draft' }).Count -ne 1 -or
        @($hits | Where-Object { $_ -clike 'SPA_UNEXPECTED_DOCUMENT *' }).Count -ne 0 -or
        @($hits | Where-Object { $_ -ceq 'NEXUS_SENTINEL_SEEDED' }).Count -ne 1 -or
        @($hits | Where-Object { $_ -ceq 'NEXUS_FILE_SENTINEL_PRESENT' }).Count -ne 1 -or
        @($hits | Where-Object { $_ -ceq 'NEXUS_FILE_SENTINEL_ABSENT' }).Count -ne 6 -or
        @($hits | Where-Object { $_ -ceq 'NEXUS_FILE_HEADERS cookie=1 authorization=0' }).Count -ne 1 -or
        @($hits | Where-Object { $_ -ceq 'NEXUS_FILE_HEADERS cookie=0 authorization=0' }).Count -ne 6 -or
        @($hits | Where-Object { $_ -clike 'NEXUS_FILE_HEADERS *' }).Count -ne 7 -or
        @($hits | Where-Object { $_ -ceq 'NEXUS_FILE_PATH_A' }).Count -ne 5 -or
        @($hits | Where-Object { $_ -ceq 'NEXUS_FILE_PATH_B' }).Count -ne 2 -or
        $hits -cnotcontains 'APPROVED /handoff' -or $hits -ccontains 'UNAPPROVED_REQUEST' -or @($hits | Where-Object { $_ -clike 'DEST *' }).Count -ne 0) {
        throw 'Unexpected document boundary receipt'
    }
    foreach ($marker in @('DDG_WEB_EXTRA_QUERY_NO_OFFER_NO_HTTP',
        'DDG_WEB_LOCALE_DEFAULT_NO_ZERO_BEFORE_CONSENT','DDG_WEB_LOCALE_ONE_AFTER_CONSENT')) {
        if ($lines -cnotcontains $marker) { throw 'Missing exact DDG/Gemini locale native UI receipt' }
    }
    foreach ($marker in @('DDG_NORMALIZED_PLUS_SAME_QUERY_DEFAULT_NO_ONE_AFTER_APPROVAL',
        'RENDERER_HISTORY_CROSS_ORIGIN_DENIED_NO_HTTP','NATIVE_HISTORY_BACK_FORWARD_ACROSS_APPROVED_ORIGINS',
        'DDG_DIFFERENT_QUERY_NO_OFFER_NO_HTTP','MOZILLA_EXACT_PUBLIC_QUERY_REDIRECT_DEFAULT_NO_ONE_AFTER_APPROVAL',
        'MOZILLA_CLOSE_RESTORES_EXACT_ORIGINAL_NATIVE_TAB')) {
        if (@($lines | Where-Object {$_ -ceq $marker}).Count -ne 1) {throw 'Missing exact ordinary cross-origin native receipt'}
    }
    # Browser history may restore from cache or issue an exact previously
    # authorized GET, but never a declined or unrelated document request.
    if (@($hits|Where-Object {$_ -ceq 'DDG_NORMALIZED_INITIAL'}).Count -ne 1 -or
        @($hits|Where-Object {$_ -ceq 'DDG_NORMALIZED_HISTORY_GET'}).Count -gt 2 -or
        @($hits|Where-Object {$_ -ceq 'DDG_NORMALIZED_APPROVE_HTTP'}).Count -ne 1 -or
        $hits -ccontains 'DDG_NORMALIZED_DECLINE_HTTP' -or
        $hits -ccontains 'DDG_DIFFERENT_UNEXPECTED_HTTP' -or
        @($hits|Where-Object {$_ -ceq 'NATIVE_HISTORY_DESTINATION'}).Count -notin @(1,2) -or
        @($hits|Where-Object {$_ -ceq 'MOZILLA_MIGRATION_SOURCE'}).Count -ne 2 -or
        @($hits|Where-Object {$_ -ceq 'MOZILLA_MIGRATION_TARGET'}).Count -ne 1 -or
        $hits -ccontains 'MOZILLA_MIGRATION_UNAPPROVED'){
        throw 'Unexpected ordinary cross-origin closed wire receipts'
    }
    if (@($hits | Where-Object {$_ -ceq 'SEARCH_WEB /?q=fixture%20navigation&ia=web'}).Count -ne 1 -or
        @($hits | Where-Object {$_ -ceq 'GEMINI_LOCALE /?hl=it'}).Count -ne 1 -or
        $hits -ccontains 'GEMINI_UNAPPROVED_REQUEST') {
        throw 'Unexpected DDG/Gemini locale loopback transport receipts'
    }
    foreach ($marker in @('NATIVE_HISTORY_AND_RELOAD_RESTORE_ADDRESS_AND_STAR',
        'VISIBLE_PARTIAL_HTTP_HAS_ADDRESS_STAR_AND_FRAME_STATUS_ISOLATED','VISIBLE_PARTIAL_HTTP_REOPEN_EXACT',
        'FAILED_NEW_DOCUMENT_HAS_NO_FAVORITE_OR_REOPEN')) {
        if ($lines -cnotcontains $marker) { throw 'Missing native address/favorite/partial-page receipt' }
    }
    if (@($hits | Where-Object {$_ -ceq 'APPROVED /partial-main'}).Count -ne 2 -or
        @($hits | Where-Object {$_ -ceq 'PARTIAL_SLOW_IMAGE'}).Count -ne 2 -or
        @($hits | Where-Object {$_ -ceq 'PARTIAL_ERROR_503'}).Count -ne 1 -or
        $hits -ccontains 'DEST /partial-frame') {
        throw 'Unexpected partial document or blocked child wire receipts'
    }
    foreach ($marker in @('BOOKMARK_COMPACT_FINE_NAME_CANCEL_NO_DUPLICATE','BOOKMARK_TITLE_COLD_HOME_PRESERVED','BOOKMARK_COMPACT_REMOVE_READD_NO_STALE_NAME','BOOKMARK_REMOVE_EXACT_NATIVE_IDENTITY','BOOKMARK_COMPACT_STALE_ROUTE_REFUSED','NATIVE_TITLE_CHANGE_NO_VIEWPORT_RESIZE_PLUS_STABLE','BOOKMARK_LITERAL_AMPERSAND_UIA_NO_MNEMONIC','BOOKMARK_ACCESSIBLE_ORIGINAL_AND_STALE_STATUS')) {
        if ($lines -cnotcontains $marker) { throw 'Missing compact bookmark receipt' }
    }
    if($hits -ccontains 'BOOKMARK_STALE_UNEXPECTED_HTTP'){throw 'Renderer route was fetched as a document'}
    foreach ($marker in @('READING_954_TO_955_LOCAL_OPT_IN_ORIGINAL_UNCHANGED','READING_DIAGNOSTIC_NATIVE_PRIVATE',
        'READING_FAILED_956_DID_NOT_ADVANCE','READING_COLD_HOME_RESUME_955','READING_RESET_RESUME_ORIGINAL_954',
        'READING_FRAGMENT_LINK_AND_PUSHSTATE_NEXT_FULL','READING_QUERY_PUSHSTATE_REVOKED','READING_PATH_PUSHSTATE_REVOKED')) {
        if ($lines -cnotcontains $marker) { throw 'Missing native reading progression/consent receipt' }
    }
    foreach ($marker in @('READING_JSON_TWO_RECORDS_SCALAR_EXACT','READING_POWERSHELL_PROVIDER_HELD_READER_REFUSAL_AND_CLOSED_SUCCESS',
        'SPA_INDEPENDENT_GRANT_EXACT_ORIGINAL_LAST_REVISION',
        'SPA_EXACT_NEXT_PATH_ALONE_NO_WRITE_NO_HTTP',
        'SPA_EXPLICIT_CTA_ONE_GET_ADVANCE_ORIGINAL_UNCHANGED','SPA_TIMER_FULL_GET_NO_WRITE',
        'SPA_TIMER_THEN_EXPLICIT_CTA_ONE_GET_ADVANCE','SPA_PAGE_CLICK_FULL_GET_NO_WRITE','SPA_CHANGED_QUERY_CANDIDATE_FULL_GET_NO_WRITE',
        'SPA_MANUAL_MARK_DEFAULT_NO_CANCEL_NO_WRITE_NO_HTTP','SPA_MANUAL_MARK_EXPLICIT_LOCAL_NO_HTTP_ORIGINAL_UNCHANGED',
        'SPA_MANUAL_MARK_EXISTING_RESET_CLEARS_PROVENANCE',
        'SPA_SEPARATE_FAR_ALIAS_EXACT_URL_CANCEL_NO_WRITE','SPA_SEPARATE_STALE_ROUTE_REFUSED_NO_WRITE',
        'SPA_SEPARATE_FAR_CURRENT_EXACT_SAVE_NO_HTTP_PRIOR_UNCHANGED','SPA_SEPARATE_EXACT_14_EXPLICIT_GRANT_PRIOR_UNCHANGED',
        'SPA_MULTIPLE_GRANTS_AMBIGUITY_NO_SILENT_SELECTION','SPA_AMBIGUOUS_25_EXACT_SAVE_AND_EXPLICIT_GRANT_PRIOR_UNCHANGED',
        'SPA_SEPARATE_FIXTURE_CLEANUP_PRIOR_UNCHANGED',
        'SPA_READING_FAIL_ARMED','SPA_FAILED_FULL_TARGET_NO_WRITE',
        'SPA_LAB_CLEANUP_ORIGINAL_OTHER_FAVORITES_PRESERVED')) {
        if (@($lines|Where-Object {$_ -ceq $marker}).Count -ne 1) {throw 'Missing exact SPA reading proof'}
    }
    if (@($hits|Where-Object {$_ -ceq 'SPA_READING_954_WIRE'}).Count -ne 6 -or
        @($hits|Where-Object {$_ -ceq 'SPA_READING_955_WIRE'}).Count -ne 6 -or
        @($hits|Where-Object {$_ -ceq 'SPA_SEPARATE_14_WIRE'}).Count -ne 3 -or
        @($hits|Where-Object {$_ -ceq 'SPA_SEPARATE_25_WIRE'}).Count -ne 1 -or
        @($hits|Where-Object {$_ -ceq 'SPA_READING_955_ERROR'}).Count -ne 1 -or
        $hits -ccontains 'SPA_READING_UNAPPROVED_HTTP') {throw 'Unexpected SPA reading wire receipts'}
    if (@($hits | Where-Object {$_ -ceq 'APPROVED /manga/demon-magic-emperor01/chapter-954/'}).Count -ne 3 -or
        @($hits | Where-Object {$_ -ceq 'APPROVED /manga/demon-magic-emperor01/chapter-955/'}).Count -ne 4 -or
        @($hits | Where-Object {$_ -ceq 'READING_ERROR_956'}).Count -ne 1 -or
        $hits -ccontains 'READING_ROUTE_UNEXPECTED_HTTP') {
        throw 'Unexpected reading wire receipts'
    }
    $expectedIndexUiMarkers=@(
        'NEXUS_UI_INDEX_WRONG_SOURCE_NO_GET',
        'NEXUS_UI_INDEX_FALSE_CONSENT_NO_GET',
        'NEXUS_UI_INDEX_CANCEL_NO_GET',
        'NEXUS_UI_INDEX_THREE_EXACT_GETS_NO_COPY',
        'NEXUS_UI_INDEX_LOCAL_PICKER_ZERO_READ',
        'NEXUS_UI_INDEX_NO_REPLACEMENT'
    )
    $actualIndexUiMarkers=@($lines|Where-Object {$_ -clike 'NEXUS_UI_INDEX_*'})
    if ([string]::Join("`n",$actualIndexUiMarkers) -cne [string]::Join("`n",$expectedIndexUiMarkers)) {throw 'Missing exact product inventory UI receipts'}
    $expectedIndexUiWire=@(
        'NEXUS_UI_INDEX_WIRE metadata cookie=0 authorization=0 proxy_authorization=0',
        'NEXUS_UI_INDEX_WIRE commit cookie=0 authorization=0 proxy_authorization=0',
        'NEXUS_UI_INDEX_WIRE tree cookie=0 authorization=0 proxy_authorization=0'
    )
    $actualIndexUiWire=@($hits|Where-Object {$_ -clike 'NEXUS_UI_INDEX_WIRE *'})
    if ([string]::Join("`n",$actualIndexUiWire) -cne [string]::Join("`n",$expectedIndexUiWire)) {throw 'Unexpected product inventory metadata wire receipts'}
    Write-Host 'PASS: approved same-site HTTPS documents rendered; zero HTTP requests for the unapproved destination document.'
} finally {
    if ($child -and !$child.HasExited) { Stop-Process -Id $child.Id -Force -ErrorAction Continue }
    if ($server -and !$server.HasExited) { Stop-Process -Id $server.Id -Force -ErrorAction Continue }
    if ($cert) { Remove-Item ("Cert:\LocalMachine\Root\" + $cert.Thumbprint) -Force -ErrorAction Continue }
    if ($account) {
        Get-CimInstance Win32_UserProfile -Filter ("SID='" + $account.SID.Value + "'") | Remove-CimInstance -ErrorAction Continue
        Remove-LocalUser -SID $account.SID -ErrorAction Continue
    }
    if (Test-Path $root) { Remove-Item $root -Recurse -Force -ErrorAction Continue }
    Remove-Item $temp -Recurse -Force -ErrorAction Continue
}
