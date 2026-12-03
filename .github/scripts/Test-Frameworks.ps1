function Get-MonoVSTest([string]$Dotnet = 'dotnet') {
    # SDK 11's VSTest removed Mono support. Retain SDK 10's runner while compiling with SDK 11.
    $sdk = & $Dotnet --list-sdks | Where-Object { $_ -match '^10\.\d+\.\d+ \[' } |
        Sort-Object { [version]($_ -split ' ')[0] } | Select-Object -Last 1
    if (-not $sdk -or $sdk -notmatch '^(10\.\d+\.\d+) \[(.+)\]$') {
        throw 'Mono tests require an installed .NET 10 SDK test runner.'
    }
    $runner = Join-Path (Join-Path $Matches[2] $Matches[1]) 'vstest.console.dll'
    if (-not (Test-Path $runner)) { throw "Mono test runner is missing: $runner" }
    return $runner
}

function Test-TrxSucceeded([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $false }
    try {
        $document = [System.Xml.XmlDocument]::new()
        $document.XmlResolver = $null
        $document.Load((Resolve-Path -LiteralPath $Path).Path)
        $summaries = $document.SelectNodes('/*[local-name()="TestRun"]/*[local-name()="ResultSummary"]')
        if ($summaries.Count -ne 1 -or $summaries[0].GetAttribute('outcome') -ne 'Completed') { return $false }
        $counters = $summaries[0].SelectNodes('*[local-name()="Counters"]')
        if ($counters.Count -ne 1) { return $false }
        $counts = @{}
        foreach ($name in @('total', 'executed', 'passed', 'failed', 'error', 'timeout', 'aborted', 'passedButRunAborted', 'notRunnable', 'disconnected', 'inProgress', 'pending')) {
            $value = 0L
            if (-not [long]::TryParse($counters[0].GetAttribute($name), [ref]$value) -or $value -lt 0) { return $false }
            $counts[$name] = $value
        }
        if ($counts.executed -le 0 -or $counts.passed -le 0 -or $counts.executed -gt $counts.total -or $counts.passed -gt $counts.executed) { return $false }
        foreach ($name in @('failed', 'error', 'timeout', 'aborted', 'passedButRunAborted', 'notRunnable', 'disconnected', 'inProgress', 'pending')) {
            if ($counts[$name] -ne 0) { return $false }
        }
        $results = $document.SelectNodes('/*[local-name()="TestRun"]/*[local-name()="Results"]//*[local-name()="UnitTestResult"]')
        if ($results.Count -eq 0) { return $false }
        $passed = @($results | Where-Object { $_.GetAttribute('outcome') -eq 'Passed' }).Count
        $inconclusive = @($results | Where-Object { $_.GetAttribute('outcome') -eq 'Inconclusive' }).Count
        $unexpected = @($results | Where-Object { $_.GetAttribute('outcome') -notin @('Passed', 'NotExecuted', 'Inconclusive') }).Count
        return $results.Count -eq $counts.total -and $passed -eq $counts.passed `
            -and ($passed + $inconclusive) -eq $counts.executed -and $unexpected -eq 0
    } catch {
        return $false
    }
}

# NUnitLite writes an NUnit 3 report. The same rules apply as for a TRX report.
function Test-NUnitSucceeded([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $false }
    try {
        $document = [System.Xml.XmlDocument]::new()
        $document.XmlResolver = $null
        $document.Load((Resolve-Path -LiteralPath $Path).Path)
        $run = $document.SelectSingleNode('/test-run')
        if (-not $run -or -not $run.GetAttribute('end-time')) { return $false }
        $counts = @{}
        foreach ($name in @('total', 'passed', 'failed', 'inconclusive', 'skipped')) {
            $value = 0L
            if (-not [long]::TryParse($run.GetAttribute($name), [ref]$value) -or $value -lt 0) { return $false }
            $counts[$name] = $value
        }
        if ($counts.passed -le 0 -or $counts.failed -ne 0) { return $false }
        $cases = $run.SelectNodes('//test-case')
        $passed = @($cases | Where-Object { $_.GetAttribute('result') -eq 'Passed' }).Count
        $unexpected = @($cases | Where-Object { $_.GetAttribute('result') -notin @('Passed', 'Skipped', 'Inconclusive') }).Count
        return $cases.Count -eq $counts.total -and $passed -eq $counts.passed `
            -and ($counts.passed + $counts.inconclusive + $counts.skipped) -eq $counts.total -and $unexpected -eq 0
    } catch {
        return $false
    }
}

# A test process that hangs must not hold the job until its timeout.
function Invoke-TestProcess([string]$FileName, [string[]]$Arguments, [TimeSpan]$Timeout, [string]$Name, [string]$WorkingDirectory) {
    $startInfo = [System.Diagnostics.ProcessStartInfo]::new()
    $startInfo.FileName = $FileName
    $startInfo.UseShellExecute = $false
    if ($WorkingDirectory) { $startInfo.WorkingDirectory = $WorkingDirectory }
    foreach ($argument in $Arguments) {
        [void]$startInfo.ArgumentList.Add($argument)
    }

    $process = [System.Diagnostics.Process]::Start($startInfo)
    if (-not $process.WaitForExit([int]$Timeout.TotalMilliseconds)) {
        try {
            $process.Kill($true)
        } catch {
            $process.Kill()
        }
        $process.WaitForExit()
        throw "Timed out after $($Timeout.TotalMinutes) minutes waiting for $Name."
    }

    if ($process.ExitCode -ne 0) {
        throw "$Name exited $($process.ExitCode)"
    }
}

# Every framework runs even after an earlier failure. Test invocations must also produce their own completed report.
function Invoke-FrameworkChecks(
    [string[]]$Frameworks,
    [scriptblock]$Action,
    [string]$Operation = 'Tests',
    [string]$ResultPrefix,
    [string]$ResultsDirectory = 'TestResults',
    [ValidateSet('trx', 'xml')][string]$ResultExtension = 'trx'
) {
    if ($Frameworks.Count -eq 0) { throw "$Operation selected no target frameworks" }
    $failures = @()
    foreach ($framework in $Frameworks) {
        try {
            $report = if ($ResultPrefix) { Join-Path $ResultsDirectory "$ResultPrefix-$framework.$ResultExtension" }
            # A previous attempt must not supply the success report for this invocation.
            if ($report -and (Test-Path -LiteralPath $report)) { Remove-Item -LiteralPath $report }
            & $Action $framework
            $succeeded = if (-not $report) { $true } elseif ($ResultExtension -eq 'xml') { Test-NUnitSucceeded $report } else { Test-TrxSucceeded $report }
            if (-not $succeeded) {
                throw "Missing, incomplete or unsuccessful test results: $report"
            }
        } catch {
            $failures += $framework
            Write-Warning "$Operation failed for ${framework}: $_"
        }
    }
    if ($failures.Count -gt 0) { throw "$Operation failed for: $($failures -join ', ')" }
}
