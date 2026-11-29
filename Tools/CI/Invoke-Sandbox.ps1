param(
    [Parameter(Mandatory = $true)][string] $Output,
    [string] $UnityEditor = $env:LTA_UNITY_EDITOR
)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($UnityEditor) -or -not (Test-Path -LiteralPath $UnityEditor -PathType Leaf)) {
    Write-Output 'BLOCKED. Configure LTA_UNITY_EDITOR with an installed Unity Editor executable.'
    exit 2
}
if (-not (Get-Command py -ErrorAction SilentlyContinue)) {
    Write-Output 'BLOCKED. The Python 3.11 launcher is unavailable.'
    exit 2
}
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$report = if ([IO.Path]::IsPathRooted($Output)) { $Output } else { Join-Path $repo $Output }
Push-Location (Join-Path $repo 'Tools/Python')
try {
    py -3.11 -B -m qa sandbox-check --repo $repo --editor $UnityEditor --out $report
    $code = $LASTEXITCODE
    if (Test-Path -LiteralPath (Join-Path $report 'report.json') -PathType Leaf) {
        py -3.11 -B -m qa export-junit --sandbox-run $report --out (Join-Path $report 'junit.xml')
        if ($LASTEXITCODE -ne 0 -and $code -eq 0) { $code = 2 }
    }
}
finally {
    Pop-Location
}
exit $code
