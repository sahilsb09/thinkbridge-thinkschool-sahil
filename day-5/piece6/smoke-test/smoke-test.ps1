# Week 1 smoke test: calls every endpoint of the deployed QuotesApi and
# compares each HTTP status code with the expected one.
#
# Run from C:\Thinkschool:
#   powershell -ExecutionPolicy Bypass -File day-5\piece6\smoke-test\smoke-test.ps1
#
# Notes:
# - Production has no users (the user seeder runs only in Development), so
#   login and token-protected writes can only be checked on their rejection
#   paths (401). That gap is part of the findings, not a script bug.
# - Step 8 creates one real collection in the Azure SQL database.
# - Plain ASCII on purpose: Windows PowerShell 5.1 misreads UTF-8 without BOM.

param(
    [string]$BaseUrl = "https://quotes-api.wittysky-c3ed2bf4.centralindia.azurecontainerapps.io",
    [int]$TimeoutSeconds = 120,
    # Everything printed is also written here (UTF-8), with full trace ids and
    # response bodies. Start-Transcript can't see the output of a separate
    # "powershell -File" process, so the script keeps its own log.
    [string]$LogPath = "",
    # Password of the smoke-test user test@example.com (seeded in Azure from
    # the SEED_USER_PASSWORD secret). Empty: the logged-in steps are skipped.
    #   -SeedPassword (azd env get-value SEED_USER_PASSWORD)
    [string]$SeedPassword = ""
)

$log = New-Object System.Collections.Generic.List[string]
function Write-Line {
    param([string]$Text = "", [string]$Color = "Gray")
    Write-Host $Text -ForegroundColor $Color
    $log.Add($Text)
}

Add-Type -AssemblyName System.Net.Http
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$client = New-Object System.Net.Http.HttpClient
$client.Timeout = [TimeSpan]::FromSeconds($TimeoutSeconds)
$results = New-Object System.Collections.Generic.List[object]

function Invoke-Check {
    param(
        [string]$Step,
        [string]$Method,
        [string]$Path,
        [int]$Expected,
        [string]$Body = $null,
        [string]$BearerToken = $null
    )

    $request = New-Object System.Net.Http.HttpRequestMessage(
        (New-Object System.Net.Http.HttpMethod($Method)), "$BaseUrl$Path")
    if ($Body) {
        $request.Content = New-Object System.Net.Http.StringContent(
            $Body, [Text.Encoding]::UTF8, "application/json")
    }
    if ($BearerToken) {
        $request.Headers.Authorization =
            New-Object System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", $BearerToken)
    }

    $stopwatch = [Diagnostics.Stopwatch]::StartNew()
    $status = "ERR"
    $text = ""
    $traceId = ""
    try {
        $response = $client.SendAsync($request).GetAwaiter().GetResult()
        $status = [int]$response.StatusCode
        $text = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        try { $traceId = @($response.Headers.GetValues("X-Trace-Id"))[0] } catch { }
    }
    catch {
        $text = $_.Exception.GetBaseException().Message
    }
    $stopwatch.Stop()

    $ok = ($status -eq $Expected)
    # Tokens never go to the screen or the log file.
    $short = ($text -replace "\s+", " ") -replace '"(access_token|refresh_token)":"[^"]*"', '"$1":"<redacted>"'
    if ($short.Length -gt 70) { $short = $short.Substring(0, 70) + "..." }

    $results.Add([pscustomobject]@{
        Step     = $Step
        Request  = "$Method $Path"
        Expected = $Expected
        Actual   = $status
        Result   = $(if ($ok) { "PASS" } else { "FAIL" })
        Ms       = $stopwatch.ElapsedMilliseconds
        TraceId  = $traceId
        Body     = $short
    })

    $color = $(if ($ok) { "Green" } else { "Red" })
    Write-Line ("{0,-4} {1,-4} {2,-5} {3,6} ms  {4} {5}" -f $Step,
        $(if ($ok) { "PASS" } else { "FAIL" }), $status,
        $stopwatch.ElapsedMilliseconds, $Method, $Path) $color
    if (-not $ok) { Write-Line "          expected $Expected, body: $short" "Red" }

    return $text
}

Write-Line "Smoke test of $BaseUrl"
Write-Line ("Started {0:yyyy-MM-dd HH:mm:ss zzz}" -f (Get-Date))
Write-Line ""

# 0. Warm-up: the app scales to zero, so the first call may include a cold start.
Invoke-Check "0"  GET "/health/live" 200 | Out-Null

# Health
Invoke-Check "1"  GET "/health" 200 | Out-Null
Invoke-Check "2"  GET "/health/live" 200 | Out-Null

# Quotes (read, validation, not found, protected writes)
Invoke-Check "3"  GET "/api/quotes?page=1&size=10" 200 | Out-Null
Invoke-Check "4"  GET "/api/quotes?page=0&size=10" 400 | Out-Null
Invoke-Check "5"  GET "/api/quotes/999999" 404 | Out-Null
Invoke-Check "6"  POST "/api/quotes" 401 -Body '{"author":"Smoke","text":"Smoke test quote"}' | Out-Null
Invoke-Check "7"  POST "/api/quotes" 401 -Body '{"author":"Smoke","text":"Smoke test quote"}' -BearerToken "not-a-real-token" | Out-Null
Invoke-Check "8"  DELETE "/api/quotes/1" 401 | Out-Null

# Collections (write, read back, validation, error paths)
$name = "Smoke test {0:yyyyMMdd-HHmmss}" -f (Get-Date)
$created = Invoke-Check "9" POST "/api/collections" 201 -Body ('{"name":"' + $name + '","ownerId":1}')
$collectionId = $null
try { $collectionId = ($created | ConvertFrom-Json).id } catch { }

if ($collectionId) {
    Invoke-Check "10" GET "/api/collections/$collectionId" 200 | Out-Null
    Invoke-Check "11" GET "/api/collections/$collectionId/quotes" 200 | Out-Null
    Invoke-Check "12" POST "/api/collections/$collectionId/items" 404 -Body '{"quoteId":999999}' | Out-Null
    Invoke-Check "13" DELETE "/api/collections/$collectionId/items/999999" 404 | Out-Null
}
else {
    Write-Line "10-13 SKIPPED: step 9 did not return a collection id" "Yellow"
}
Invoke-Check "14" POST "/api/collections" 400 -Body '{"name":"ab","ownerId":1}' | Out-Null
Invoke-Check "15" GET "/api/collections/999999" 404 | Out-Null

# Auth rejection paths. The API's JSON name is "refresh_token"; the first
# version of this script sent "refreshToken", so step 17 only ever tested an
# empty token.
Invoke-Check "16" POST "/api/auth/login" 401 -Body '{"email":"nobody@example.com","password":"wrong-password"}' | Out-Null
Invoke-Check "17" POST "/api/auth/refresh" 401 -Body '{"refresh_token":"not-a-real-token"}' | Out-Null
Invoke-Check "18" POST "/api/auth/logout" 204 -Body '{"refresh_token":"not-a-real-token"}' | Out-Null

# Unknown route
Invoke-Check "19" GET "/" 404 | Out-Null

# Logged-in flow with the seeded smoke-test user.
function Get-Field([string]$Json, [string]$Name) {
    try { return ($Json | ConvertFrom-Json).$Name } catch { return $null }
}
function New-LoginBody([string]$Password) {
    return (@{ email = "test@example.com"; password = $Password } | ConvertTo-Json -Compress)
}

if ($SeedPassword) {
    Invoke-Check "20" POST "/api/auth/login" 401 -Body (New-LoginBody "wrong-password") | Out-Null

    $login = Invoke-Check "21" POST "/api/auth/login" 200 -Body (New-LoginBody $SeedPassword)
    $access = Get-Field $login "access_token"
    $refresh1 = Get-Field $login "refresh_token"

    if ($access -and $refresh1) {
        # A login token has no "scope: quotes.write" claim, and creating a
        # quote requires it: 403 here means the token WAS accepted (else 401)
        # but the policy refused it.
        Invoke-Check "22" POST "/api/quotes" 403 -Body '{"author":"Smoke","text":"Smoke test quote"}' -BearerToken $access | Out-Null

        # Token accepted and the handler ran: 404 for an unknown quote, not 401.
        Invoke-Check "23" DELETE "/api/quotes/999999" 404 -BearerToken $access | Out-Null

        # Refresh-token rotation and reuse detection.
        $rotated = Invoke-Check "24" POST "/api/auth/refresh" 200 -Body ('{"refresh_token":"' + $refresh1 + '"}')
        $refresh2 = Get-Field $rotated "refresh_token"
        Invoke-Check "25" POST "/api/auth/refresh" 401 -Body ('{"refresh_token":"' + $refresh1 + '"}') | Out-Null
        if ($refresh2) {
            # Reuse of the old token revoked the whole family, the new one too.
            Invoke-Check "26" POST "/api/auth/refresh" 401 -Body ('{"refresh_token":"' + $refresh2 + '"}') | Out-Null
        }

        # Logout revokes the refresh token.
        $refresh3 = Get-Field (Invoke-Check "27" POST "/api/auth/login" 200 -Body (New-LoginBody $SeedPassword)) "refresh_token"
        if ($refresh3) {
            Invoke-Check "28" POST "/api/auth/logout" 204 -Body ('{"refresh_token":"' + $refresh3 + '"}') | Out-Null
            Invoke-Check "29" POST "/api/auth/refresh" 401 -Body ('{"refresh_token":"' + $refresh3 + '"}') | Out-Null
        }
    }
    else {
        Write-Line "22-29 SKIPPED: login (step 21) returned no tokens" "Yellow"
    }
}
else {
    Write-Line "20-29 SKIPPED: no -SeedPassword given" "Yellow"
}

$client.Dispose()

$passed = @($results | Where-Object Result -eq "PASS").Count
$failed = @($results | Where-Object Result -eq "FAIL").Count
Write-Line ""
Write-Line "Summary: $passed passed, $failed failed, $($results.Count) checks" $(if ($failed -eq 0) { "Green" } else { "Red" })
if ($collectionId) { Write-Line "Created collection id: $collectionId (test data left in the database)" }

# Full table, including trace ids (searchable in App Insights: operation_Id).
$table = $results | Format-Table Step, Result, Expected, Actual, Ms, Request, TraceId -AutoSize |
    Out-String -Width 300
Write-Host $table

if ($LogPath) {
    $log.Add("")
    $log.Add($table.TrimEnd())
    $log.Add("")
    $log.Add("Response bodies (first 70 characters):")
    foreach ($r in $results) { $log.Add(("{0,-4} {1,-5} {2}" -f $r.Step, $r.Actual, $r.Body)) }
    [IO.File]::WriteAllLines(
        [IO.Path]::GetFullPath($LogPath), $log.ToArray(), (New-Object Text.UTF8Encoding($false)))
    Write-Host "Log written to $LogPath"
}
