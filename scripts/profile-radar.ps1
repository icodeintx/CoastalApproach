param(
    [string]$Player = 'Unity/Builds/Windows/CoastalApproach.exe',
    [string]$Output = 'Artifacts/RadarProfile',
    [ValidateRange(1, 10)][int]$Runs = 3
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    $executable = (Resolve-Path -LiteralPath $Player).Path
    $outputFolder = [IO.Path]::GetFullPath($(if ([IO.Path]::IsPathRooted($Output)) { $Output } else { Join-Path $root $Output }))
    [IO.Directory]::CreateDirectory($outputFolder) | Out-Null
    $results = for ($run = 1; $run -le $Runs; $run++) {
        $csv = Join-Path $outputFolder "run-$run.csv"
        $log = Join-Path $outputFolder "run-$run.log"
        if (Test-Path -LiteralPath $csv) { throw "Choose a new output folder. $csv already exists." }
        $arguments = '-profileRadar "{0}" -logFile "{1}" -force-d3d11 -screen-fullscreen 0 -screen-width 1440 -screen-height 900' -f $csv,$log
        $process = Start-Process -FilePath $executable -ArgumentList $arguments -WindowStyle Normal -PassThru
        if (!$process.WaitForExit(60000)) { throw "Run $run exceeded one minute. See $log." }
        if ($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath $csv)) { throw "Run $run did not write results. See $log." }
        $metadata = Select-String -LiteralPath $log -SimpleMatch 'Radar benchmark complete. 40/40 active, 680 ticks,'
        if (!$metadata) { throw "Run $run did not finish the expected workload. See $log." }
        $samples = @(Import-Csv -LiteralPath $csv)
        if ($samples.Count -ne 1800) { throw "Run $run has $($samples.Count) samples." }
        $frames = @($samples | ForEach-Object { [double]$_.frame_ms } | Sort-Object)
        $allocations = @($samples | Where-Object { [long]$_.gc_frame_bytes -ge 0 })
        [pscustomobject]@{
            Run = $run
            MeanFrameMs = ($frames | Measure-Object -Average).Average
            P95FrameMs = $frames[[int][Math]::Ceiling(0.95 * $frames.Count) - 1]
            MeanCoreMs = ($samples | Measure-Object core_ms -Average).Average
            MeanRefreshMs = ($samples | Measure-Object refresh_ms -Average).Average
            MeanScopeMs = ($samples | Measure-Object scope_ms -Average).Average
            MeanGcBytes = if ($allocations.Count) { ($allocations | Measure-Object gc_frame_bytes -Average).Average }
        }
    }
    $results | Export-Csv -LiteralPath (Join-Path $outputFolder 'summary.csv') -NoTypeInformation
    $results
}
finally { Pop-Location }
