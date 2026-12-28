# Builds the old and the new code of the primitives and measures both in turns. No GPU, no window.
#   primitives.ps1 -Old <checkout> -New <checkout> -Out <folder> -Step Build|Measure [-Times 4] [-Rounds 25] [-Cases 'Values,Contains']
param([Parameter(Mandatory)] $Old, [Parameter(Mandatory)] $New, [Parameter(Mandatory)] $Out, [Parameter(Mandatory)] [ValidateSet('Build', 'Measure')] $Step,
    [int] $Times = 4, [int] $Rounds = 25, [string] $Cases = '')
$ErrorActionPreference = 'Stop'
$culture = [Globalization.CultureInfo]::InvariantCulture
$name = 'XenoAtom.Drawing.Benchmarks.Native'
$builds = [ordered]@{ old = (Resolve-Path $Old).Path; new = (Resolve-Path $New).Path }
New-Item -ItemType Directory -Force $Out | Out-Null

if ($Step -eq 'Build') {
    # Both versions run the same cases.
    Copy-Item (Join-Path $builds.new "src/$name/*.cs") (Join-Path $builds.old "src/$name/")
    foreach ($b in $builds.GetEnumerator()) {
        $project = Join-Path $b.Value "src/$name"
        dotnet build $project -c Release --nologo -v q -o (Join-Path $Out "$($b.Key)-jit")
        if ($LASTEXITCODE) { throw "The build of $($b.Key) failed." }
        dotnet publish $project -c Release -r win-x64 -p:PublishAot=true --nologo -v q -o (Join-Path $Out "$($b.Key)-aot")
        if ($LASTEXITCODE) { Write-Warning "NativeAOT of $($b.Key) failed. Without the C++ tools of Visual Studio, only the JIT is measured." }
    }
    return
}

$arguments = @("$Rounds") + @($Cases -split ',' | Where-Object { $_ })
foreach ($mode in 'pgo', 'nopgo', 'aot') {
    $folder = if ($mode -eq 'aot') { 'aot' } else { 'jit' }
    if (@('old', 'new' | Where-Object { -not (Test-Path (Join-Path $Out "$_-$folder/$name.exe")) })) { Write-Warning "No build for $mode."; continue }
    $best = [ordered]@{}
    $env:DOTNET_TC_CallCountingDelayMs = '0'
    if ($mode -eq 'nopgo') { $env:DOTNET_TieredPGO = '0' }
    try {
        for ($t = 0; $t -lt $Times; $t++) {
            foreach ($key in $(if ($t % 2) { 'new', 'old' } else { 'old', 'new' })) {
                foreach ($line in & (Join-Path $Out "$key-$folder/$name.exe") @arguments) {
                    if ($line -match '^(\S.*?)\s{2,}([\d.]+)\s+([\d.]+)$') {
                        $case = $Matches[1]; $value = [double]::Parse($Matches[2], $culture)
                        if (-not $best.Contains($case)) { $best[$case] = @{} }
                        if (-not $best[$case].ContainsKey($key) -or $value -lt $best[$case][$key]) { $best[$case][$key] = $value }
                    }
                }
            }
        }
    }
    finally { Remove-Item Env:DOTNET_TC_CallCountingDelayMs, Env:DOTNET_TieredPGO -ErrorAction Ignore }
    $sum = 0.0; $count = 0
    $lines = @('| Case | Old | New | Change |', '| :--- | ---: | ---: | ---: |')
    foreach ($case in $best.Keys) {
        $o = $best[$case].old; $n = $best[$case].new
        if (-not $o -or -not $n) { continue }
        $sum += [Math]::Log($n / $o); $count++
        $lines += [string]::Format($culture, '| {0} | {1:0.0} | {2:0.0} | {3:+0.0;-0.0} % |', $case, $o, $n, ($n / $o - 1) * 100)
    }
    if ($count) { $lines += [string]::Format($culture, '| geometric mean | | | {0:+0.0;-0.0} % |', ([Math]::Exp($sum / $count) - 1) * 100) }
    $lines | Set-Content (Join-Path $Out "$mode.md")
    "== $mode"; $lines
}
