<#
.SYNOPSIS
    Runs every Diclin end-to-end test suite against a freshly started local API and prints one results table.

.DESCRIPTION
    For each suite: start Diclin.Api (http://localhost:5009, Development) → run the suite → stop the API → delete the
    test data (cleanup.sql). A fresh API per suite resets the login limit (5 per minute). Two extra checks run a
    Production copy on port 5019: the documentation must be hidden, and /health/ready must report a broken database.

    Requirements: .NET 10 SDK, Python 3, sqlcmd, LocalDB with the DiclinDb database (created by the API on first run),
    and diclin\Diclin.Api\appsettings.Development.json (SeedAdmin + Jwt:SecretKey). Stop any running Diclin.Api first.
    Logs and outputs go to tests\e2e\out (git-ignored). Exit code 1 when any suite fails.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tests\e2e\run_all.ps1
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tests\e2e\run_all.ps1 -Only queue,billing -SkipBuild
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tests\e2e\run_all.ps1 -Database DiclinDb_E2E   (separate test database)
#>
param(
    [string[]]$Only = @(),
    [switch]$SkipBuild,
    # LocalDB database the suites use. Another name (e.g. DiclinDb_E2E) keeps the dev database untouched:
    # the API creates and migrates it on first start, and cleanup.sql runs there too.
    [string]$Database = 'DiclinDb'
)

$ErrorActionPreference = 'Stop'
# With "powershell -File", -Only auth,unit arrives as ONE string: split it into names
$Only = @($Only | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$TestsDir     = $PSScriptRoot
$RepoRoot     = Split-Path (Split-Path $TestsDir -Parent) -Parent
$SolutionDir  = Join-Path $RepoRoot 'diclin'
$ApiProject   = Join-Path $SolutionDir 'Diclin.Api'
$DevSettings  = Join-Path $ApiProject 'appsettings.Development.json'
$OutDir       = Join-Path $TestsDir 'out'
$Python       = (Get-Command python -ErrorAction Stop).Source
$Results      = New-Object System.Collections.Generic.List[object]

if (-not (Test-Path $DevSettings)) { throw "Missing $DevSettings (copy appsettings.Development.example.json and fill SeedAdmin + Jwt:SecretKey)." }
New-Item -ItemType Directory -Force $OutDir | Out-Null

function Test-PortListening([int]$Port) {
    return [bool](Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue)
}

function Start-Api([string]$Name, [int]$Port = 5009, [hashtable]$Environment = @{}) {
    # Child processes inherit the current environment: set the variables only while starting this copy
    if ($Database -ne 'DiclinDb' -and -not $Environment.ContainsKey('ConnectionStrings__ClinicDb')) {
        $Environment = $Environment.Clone()
        $Environment['ConnectionStrings__ClinicDb'] = "Server=(localdb)\MSSQLLocalDB;Database=$Database;Trusted_Connection=True;MultipleActiveResultSets=true"
    }
    $saved = @{}
    foreach ($key in $Environment.Keys) { $saved[$key] = [Environment]::GetEnvironmentVariable($key); [Environment]::SetEnvironmentVariable($key, $Environment[$key]) }
    if ($Port -eq 5009) { $arguments = @('run', '--project', "`"$ApiProject`"", '--launch-profile', 'http', '--no-build') }
    else { $arguments = @('run', '--project', "`"$ApiProject`"", '--no-launch-profile', '--no-build') }
    $process = Start-Process dotnet -ArgumentList $arguments -PassThru -NoNewWindow `
        -RedirectStandardOutput (Join-Path $OutDir "api_$Name.log") -RedirectStandardError (Join-Path $OutDir "api_$Name.err.log")
    foreach ($key in $Environment.Keys) { [Environment]::SetEnvironmentVariable($key, $saved[$key]) }

    for ($second = 0; $second -lt 90; $second++) {
        if (Test-PortListening $Port) { return $process }
        Start-Sleep -Seconds 1
    }
    throw "Diclin.Api did not start on port $Port for '$Name' (see out\api_$Name.log)."
}

function Stop-Api($Process, [int]$Port = 5009) {
    Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue |
        ForEach-Object { Stop-Process -Id $_.OwningProcess -Force -ErrorAction SilentlyContinue }
    if ($Process -and -not $Process.HasExited) { Stop-Process -Id $Process.Id -Force -ErrorAction SilentlyContinue }
    for ($second = 0; $second -lt 30 -and (Test-PortListening $Port); $second++) { Start-Sleep -Seconds 1 }
}

function Invoke-Sql([string[]]$SqlArguments) {
    $output = & sqlcmd -S '(localdb)\MSSQLLocalDB' -d $Database -I -W -h -1 @SqlArguments
    if ($LASTEXITCODE -ne 0) { throw "sqlcmd failed: $output" }
    return $output
}

function Invoke-Cleanup { return ((Invoke-Sql @('-i', (Join-Path $TestsDir 'cleanup.sql'))) | Select-Object -Last 1) }

function Invoke-Python([string]$Name, [string[]]$Arguments, [switch]$Append) {
    $outFile = Join-Path $OutDir "$Name.txt"
    $errFile = Join-Path $OutDir "$Name.err.txt"
    $quoted = @('-I', '-X', 'utf8') + ($Arguments | ForEach-Object { "`"$_`"" })
    $process = Start-Process $Python -ArgumentList $quoted -Wait -PassThru -NoNewWindow -RedirectStandardOutput "$outFile.part" -RedirectStandardError $errFile
    $text = Get-Content "$outFile.part" -Raw -Encoding UTF8
    Remove-Item "$outFile.part"
    if ($Append) { Add-Content $outFile $text -Encoding UTF8 } else { Set-Content $outFile $text -Encoding UTF8 }
    return $process.ExitCode
}

function Add-Result([string]$Name, [string]$LogName) {
    $outFile = Join-Path $OutDir "$Name.txt"
    $summary = Select-String -Path $outFile -Pattern '^\d+/\d+ passed' -ErrorAction SilentlyContinue | Select-Object -Last 1
    $serverErrors = @(Select-String -Path (Join-Path $OutDir "api_$LogName.log") -Pattern ' ERR | FTL ' -ErrorAction SilentlyContinue).Count
    $passed = $false; $text = 'NO SUMMARY (crashed? see out\' + $Name + '.err.txt)'
    if ($summary) {
        $text = $summary.Line.Trim()
        $numbers = [regex]::Match($text, '^(\d+)/(\d+)')
        $passed = $numbers.Groups[1].Value -eq $numbers.Groups[2].Value
    }
    $Results.Add([pscustomobject]@{ Suite = $Name; Result = $text; ServerErrors = $serverErrors; Ok = ($passed -and $serverErrors -eq 0) })
    Write-Host ("{0,-20} {1,-14} server errors: {2}" -f $Name, $text, $serverErrors) -ForegroundColor ($(if ($passed -and $serverErrors -eq 0) { 'Green' } else { 'Red' }))
}

function Invoke-Suite([string]$Name, [string[]]$Arguments = @($DevSettings), [switch]$NeedsStaff) {
    if ($Only.Count -gt 0 -and $Only -notcontains $Name) { return }
    if ($NeedsStaff) {
        # The older appointment suites expect three staff accounts; prep_staff.py creates them through the API
        $prepApi = Start-Api "prep_$Name"
        Invoke-Python "prep_$Name" @((Join-Path $TestsDir 'prep_staff.py'), $DevSettings) | Out-Null
        Stop-Api $prepApi
    }
    $api = Start-Api $Name
    try { Invoke-Python $Name (@((Join-Path $TestsDir "$($Name)_test.py")) + $Arguments) | Out-Null }
    finally { Stop-Api $api }
    Add-Result $Name $Name
    Invoke-Cleanup | Out-Null
}

# ---------- Start ----------
if (Test-PortListening 5009) { throw 'Something already listens on port 5009 (Diclin.Api running in Visual Studio?). Stop it first.' }
if (-not $SkipBuild) {
    Write-Host 'Building the solution...'
    & dotnet build (Join-Path $SolutionDir 'Diclin.sln') -nologo -v q | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
}
if ((& sqlcmd -S '(localdb)\MSSQLLocalDB' -d master -I -W -h -1 -Q "SET NOCOUNT ON; SELECT DB_ID('$Database')" | Select-Object -First 1).Trim() -eq 'NULL') {
    Write-Host "Creating the test database $Database..."
    Stop-Api (Start-Api 'create_database')   # the API migrates the new database and seeds the admin on start
}
Invoke-Cleanup | Out-Null

Invoke-Suite auth
Invoke-Suite patients
Invoke-Suite archive
Invoke-Suite appointments -NeedsStaff
Invoke-Suite appointments_rules -NeedsStaff
Invoke-Suite family -NeedsStaff
Invoke-Suite staff
Invoke-Suite patient_password
Invoke-Suite treatments
Invoke-Suite billing
Invoke-Suite inventory
Invoke-Suite queue
Invoke-Suite dashboard

# Notifications: setup → back-date the visits and prepare a stale reminder in SQL → check (same API session)
if ($Only.Count -eq 0 -or $Only -contains 'notif') {
    $api = Start-Api 'notif'
    try {
        Invoke-Python 'notif' @((Join-Path $TestsDir 'notif_test.py'), $DevSettings, 'setup') | Out-Null
        $setupLine = Select-String -Path (Join-Path $OutDir 'notif.txt') -Pattern '^SETUP ' | Select-Object -Last 1
        $ids = $setupLine.Line.Substring(6) | ConvertFrom-Json
        $backdateTemplate = "SET NOCOUNT ON; UPDATE Treatments SET VisitDate = DATEADD(month,-8,GETUTCDATE()) WHERE PatientId = {0}; " +
            "UPDATE Treatments SET VisitDate = DATEADD(month,-7,GETUTCDATE()) WHERE PatientId IN ({1}); " +
            "UPDATE Notifications SET ScheduledAt = DATEADD(minute,-1,GETUTCDATE()) WHERE AppointmentId = {2}; " +
            "UPDATE Appointments SET Status = 'Cancelled' WHERE Id = {2}"
        $backdateQuery = $backdateTemplate -f $ids.backdate8, ($ids.backdate7 -join ','), $ids.staleAppointment
        Invoke-Sql @('-Q', $backdateQuery) | Out-Null
        Invoke-Python 'notif' @((Join-Path $TestsDir 'notif_test.py'), 'unused', 'check') -Append | Out-Null
    }
    finally { Stop-Api $api; Remove-Item (Join-Path $TestsDir 'notif_state.json') -ErrorAction SilentlyContinue }
    Add-Result 'notif' 'notif'
    Invoke-Cleanup | Out-Null
}

Invoke-Suite versioning
Invoke-Suite swagger -Arguments @()
Invoke-Suite health -Arguments @($DevSettings, 'up')
Invoke-Suite security

# Production copy on port 5019: documentation hidden, and /health/ready reports a broken database
if ($Only.Count -eq 0 -or $Only -contains 'production') {
    $jwtKey = -join ((1..48) | ForEach-Object { '{0:x}' -f (Get-Random -Maximum 16) })
    $prodApi = Start-Api 'production_docs' 5019 @{ ASPNETCORE_ENVIRONMENT = 'Production'; ASPNETCORE_URLS = 'http://localhost:5019'; Jwt__SecretKey = $jwtKey }
    try { Invoke-Python 'production_docs' @((Join-Path $TestsDir 'swagger_test.py'), 'http://localhost:5019', 'prod') | Out-Null }
    finally { Stop-Api $prodApi 5019 }
    Add-Result 'production_docs' 'production_docs'

    $brokenDb = 'Server=127.0.0.1,1;Database=Nope;User Id=x;Password=x;Connect Timeout=2;TrustServerCertificate=True'
    $downApi = Start-Api 'production_db_down' 5019 @{ ASPNETCORE_ENVIRONMENT = 'Production'; ASPNETCORE_URLS = 'http://localhost:5019'; Jwt__SecretKey = $jwtKey; ConnectionStrings__ClinicDb = $brokenDb }
    try { Invoke-Python 'production_db_down' @((Join-Path $TestsDir 'health_test.py'), $DevSettings, 'down', 'http://localhost:5019') | Out-Null }
    finally { Stop-Api $downApi 5019 }
    # This copy has no database on purpose: its "round failed" log lines are expected, so only the checks count here
    $Results.Add([pscustomobject]@{ Suite = 'production_db_down'; Result = ((Select-String -Path (Join-Path $OutDir 'production_db_down.txt') -Pattern '^\d+/\d+ passed' | Select-Object -Last 1).Line); ServerErrors = 'expected'; Ok = [bool](Select-String -Path (Join-Path $OutDir 'production_db_down.txt') -Pattern '^(\d+)/\1 passed') })
}

# ---------- Unit tests ----------
if ($Only.Count -eq 0 -or $Only -contains 'unit') {
    foreach ($unitProject in @('Diclin.Application.Tests', 'Diclin.Api.Tests')) {
        $unitOutput = & dotnet test (Join-Path $SolutionDir $unitProject) --no-build -nologo 2>&1 | Out-String
        $unitOk = ($unitOutput -match 'Passed!') -and -not ($unitOutput -match 'Failed!')
        $Results.Add([pscustomobject]@{ Suite = "unit: $unitProject"; Result = ([regex]::Match($unitOutput, '(Passed|Failed)!.*?Total:\s+\d+').Value); ServerErrors = '-'; Ok = $unitOk })
    }
}

Write-Host ''
if ($Results.Count -eq 0) { Write-Host "No suite matched -Only $($Only -join ',')." -ForegroundColor Red; exit 1 }
$Results | Format-Table Suite, Result, ServerErrors, Ok -AutoSize | Out-String -Width 200 | Write-Host
$failed = @($Results | Where-Object { -not $_.Ok })
if ($failed.Count -gt 0) { Write-Host "$($failed.Count) suite(s) failed. Outputs: $OutDir" -ForegroundColor Red; exit 1 }
Write-Host 'All suites passed.' -ForegroundColor Green
