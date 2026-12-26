# XenoAtom.Drawing: does the frame of the scene "Icons" cost more than before the clips came in, on x64 too?
#
# Run it in a clone of the repository:   powershell -ExecutionPolicy Bypass -File <path>\icons-x64.ps1
# It needs git and the .NET SDK of src/global.json, no GPU. It takes about five minutes and stops by itself before ten.
# Please let nothing else use the processor meanwhile.
# It works in git worktrees in the folder for temporary files, removes them at the end, and changes nothing in the clone.
# The result is the file icons-x64.txt beside this script.
param(
    [string] $Repository = (Get-Location).Path,
    [string] $Out = (Join-Path $PSScriptRoot 'icons-x64.txt'),
    [int] $Processes = 12,      # of the two commits to compare, for each of the two modes
    [int] $BetweenProcesses = 6 # of the commits between them, which show where the time came in
)

$Out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)
$ErrorActionPreference = 'Continue' # git writes its progress as errors
$invariant = [Globalization.CultureInfo]::InvariantCulture
$clock = [Diagnostics.Stopwatch]::StartNew()
$before = '36687b0'
$after = '13dba7c'
$fix = '13dba7c-fix' # The same commit with one change: a stroke has 40 bytes, as before bab95c0, and not 48
$between = @('1a962e2', '44981a9', '5ed9725', 'bab95c0')
$commits = @($before) + $between + @($after, $fix)
$maxSeconds = 510 # The rest is for the machine code and to clean up

$Repository = "$(git -C $Repository rev-parse --show-toplevel 2>$null)"
if (-not $Repository) { Write-Host 'This is not in a clone of the repository. Go there first, or name it with -Repository.'; exit 1 }
foreach ($commit in @($commits | Where-Object { $_ -ne $fix })) {
    git -C $Repository cat-file -e $commit 2>$null
    if ($LASTEXITCODE -ne 0) { git -C $Repository fetch --quiet origin 2>$null; git -C $Repository cat-file -e $commit 2>$null }
    if ($LASTEXITCODE -ne 0) { Write-Host "The commit $commit is not in this clone, also after git fetch origin."; exit 1 }
}

$folder = Join-Path ([IO.Path]::GetTempPath()) ('xd-' + [Guid]::NewGuid().ToString('N').Substring(0, 6))
New-Item -ItemType Directory -Path $folder | Out-Null
$lines = New-Object Collections.Generic.List[string]
function Write-Result([string] $text) { $lines.Add($text); Write-Host $text }
function Format-Number([double] $value, [string] $format) { $value.ToString($format, $invariant) }
function Format-Change([double] $value, [double] $first) { Format-Number ([Math]::Round(100 * ($value / $first - 1), 1) + 0.0) '+0.0;-0.0;0.0' }

$program = @'
using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using XenoAtom.Drawing.Benchmarks;

// Prints: nanoseconds of a frame (least, median) | cycles of a frame (median) | GHz | instances
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (OperatingSystem.IsWindows())
{
    // One core of the first half of the processor for the thread that measures. The JIT works on the others.
    Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.High;
    if (Environment.ProcessorCount >= 8)
    {
        Native.SetThreadAffinityMask(Native.GetCurrentThread(), 1 << 4);
    }
}
const int rounds = 12, frames = 200;
var benchmark = new FrameBenchmarks { Scene = "Icons" };
benchmark.Setup();
var instances = 0;
for (var i = 0; i < 6; i++)
{
    instances = Run(benchmark, frames);
    Thread.Sleep(100); // The JIT compiles in the background
}
GetClock(100_000);
Thread.Sleep(100);
var results = new (double Time, double Cycles, double Clock)[rounds];
for (var i = 0; i < rounds; i++)
{
    var clock = GetClock(400_000);
    var start = Stopwatch.GetTimestamp();
    Run(benchmark, frames);
    var time = Stopwatch.GetElapsedTime(start).TotalNanoseconds / frames;
    clock = (clock + GetClock(400_000)) / 2;
    results[i] = (time, time * clock, clock);
}
double Get(Func<(double Time, double Cycles, double Clock), double> get, double part) => results.Select(get).Order().ElementAt((int)((rounds - 1) * part));
Console.WriteLine($"{Get(r => r.Time, 0):F0} {Get(r => r.Time, 0.5):F0} {Get(r => r.Cycles, 0.5):F0} {Get(r => r.Clock, 0.5):F3} {instances}");

[MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
static int Run(FrameBenchmarks benchmark, int count)
{
    var instances = 0;
    for (var i = 0; i < count; i++)
    {
        instances = benchmark.Build();
    }
    return instances;
}

// How many cycles the core makes in a nanosecond now: multiplications that wait for each other take 3 cycles each.
[MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
static double GetClock(int count)
{
    ulong value = 3, factor = (ulong)count | 1;
    var start = Stopwatch.GetTimestamp();
    for (var i = 0; i < count; i++)
    {
        value *= factor; value *= factor; value *= factor; value *= factor; value *= factor; value *= factor; value *= factor; value *= factor;
    }
    var time = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
    return value == 0 ? 0 : count * 24.0 / time;
}

static class Native
{
    [DllImport("kernel32")] public static extern nint GetCurrentThread();
    [DllImport("kernel32")] public static extern nint SetThreadAffinityMask(nint thread, nint mask);
}
'@
$project = @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net11.0</TargetFramework><OutputType>Exe</OutputType><Nullable>enable</Nullable><AssemblyName>icons</AssemblyName></PropertyGroup>
  <ItemGroup><ProjectReference Include="../COMMIT/src/XenoAtom.Drawing.Benchmarks/XenoAtom.Drawing.Benchmarks.csproj" /></ItemGroup>
</Project>
'@

function Get-Dll([string] $commit) { Join-Path $folder "run-$commit/bin/Release/net11.0/icons.dll" }

# Runs a commit once. Returns its numbers, or nothing if it failed.
function Invoke-Icons([string] $commit, [string] $profile) {
    $env:DOTNET_TieredPGO = $profile
    $env:DOTNET_TC_CallCountingDelayMs = '0'
    $text = "$(dotnet exec (Get-Dll $commit) 2>&1 | Select-Object -First 1)"
    $env:DOTNET_TieredPGO = $null
    $env:DOTNET_TC_CallCountingDelayMs = $null
    $numbers = @($text.Trim() -split ' ')
    $value = 0.0
    if ($numbers.Count -ne 5 -or -not [double]::TryParse($numbers[0], 'Float', $invariant, [ref] $value)) { Write-Result "failed: $commit, profile $profile`: $text"; return }
    , @($numbers | ForEach-Object { [double]::Parse($_, $invariant) })
}

function Get-Part($values, [double] $part) { $sorted = @($values | Sort-Object); $sorted[[int][Math]::Round(($sorted.Count - 1) * $part)] }

$results = @{}
function Measure-Commits($names, [string] $profile, [int] $count) {
    for ($i = 0; $i -lt $count; $i++) {
        $order = @($names)
        if ($i % 2 -eq 1) { [Array]::Reverse($order) }
        foreach ($commit in $order) {
            if ($clock.Elapsed.TotalSeconds -gt $maxSeconds) { return }
            $numbers = Invoke-Icons $commit $profile
            if ($numbers) {
                $key = "$profile $commit"
                if (-not $results.ContainsKey($key)) { $results[$key] = New-Object Collections.Generic.List[object] }
                $results[$key].Add($numbers)
            }
        }
    }
}

function Write-Table($names, [string] $profile) {
    Write-Result ''
    Write-Result "| $(if ($profile -eq '1') { 'With' } else { 'Without' }) a JIT profile | Processes | us of a frame: least | median | most | against $before | Cycles, median | against $before | GHz | Instances |"
    Write-Result '|---|---|---|---|---|---|---|---|---|---|'
    $first = $null
    foreach ($commit in $names) {
        $runs = $results["$profile $commit"]
        if (-not $runs) { Write-Result "| $commit | 0 | | | | | | | | |"; continue }
        $times = @($runs | ForEach-Object { $_[1] / 1000 }); $cycles = @($runs | ForEach-Object { $_[2] }); $clocks = @($runs | ForEach-Object { $_[3] })
        $time = Get-Part $times 0.5; $cycle = Get-Part $cycles 0.5
        if (-not $first) { $first = @($time, $cycle) }
        Write-Result ("| $commit | $($runs.Count) | $(Format-Number (Get-Part $times 0) 'F1') | $(Format-Number $time 'F1') | $(Format-Number (Get-Part $times 1) 'F1') | " +
            "$(Format-Change $time $first[0]) % | $(Format-Number $cycle 'N0') | $(Format-Change $cycle $first[1]) % | " +
            "$(Format-Number (Get-Part $clocks 0.5) 'F2') | $($runs[0][4]) |")
    }
}

$added = @()
try {
    # 1. The worktrees. All commits measure the same: the older benchmark did not limit the colors as for a window.
    foreach ($commit in $commits) {
        $tree = Join-Path $folder $commit
        git -C $Repository -c core.longpaths=true worktree add --quiet --detach $tree $commit.Replace('-fix', '') 2>$null
        if ($LASTEXITCODE -ne 0) { throw "git could not create a worktree for $commit in $folder" }
        $added += $tree
        $file = Join-Path $tree 'src/XenoAtom.Drawing.Benchmarks/FrameBenchmarks.cs'
        $code = [IO.File]::ReadAllText($file)
        if (-not $code.Contains('isClipped: true')) {
            $code = $code.Replace('hasDepth: true)', 'hasDepth: true, isClipped: true)')
            [IO.File]::WriteAllText($file, $code)
        }
        if (-not $code.Contains('isClipped: true')) { throw "The benchmark of $commit is not as expected" }
        if ($commit -eq $fix) {
            $file = Join-Path $tree 'src/XenoAtom.Drawing.Primitives/Stroke.cs'
            $code = [IO.File]::ReadAllText($file)
            $code = $code.Replace('double? _miterLimit;', 'long _miterLimit;')
            $code = $code.Replace('get => _miterLimit ?? 4;', 'get => BitConverter.Int64BitsToDouble(_miterLimit ^ 0x4010000000000000);')
            $code = $code.Replace('init => _miterLimit = value;', 'init => _miterLimit = BitConverter.DoubleToInt64Bits(value) ^ 0x4010000000000000;')
            if (-not ($code.Contains('long _miterLimit;') -and $code.Contains('(_miterLimit ^') -and $code.Contains('(value) ^'))) { throw 'The stroke is not as expected' }
            [IO.File]::WriteAllText($file, $code)
        }
        $run = New-Item -ItemType Directory -Path (Join-Path $folder "run-$commit")
        [IO.File]::WriteAllText((Join-Path $run.FullName 'icons.csproj'), $project.Replace('COMMIT', $commit))
        [IO.File]::WriteAllText((Join-Path $run.FullName 'Program.cs'), $program)
    }

    # 2. The builds
    foreach ($commit in $commits) {
        Write-Host "Building $commit ($([int]$clock.Elapsed.TotalSeconds) s)"
        Push-Location (Join-Path $folder "$commit/src") # Its global.json names the SDK
        $log = dotnet build -c Release '-nodeReuse:false' (Join-Path $folder "run-$commit/icons.csproj") 2>&1
        Pop-Location
        if (-not (Test-Path (Get-Dll $commit))) {
            Write-Result "The build of $commit failed:"
            $log | ForEach-Object { "$_" } | Where-Object { $_ -match 'error' } | Select-Object -Unique -First 5 | ForEach-Object { Write-Result "  $_" }
            if ($commit -eq $before -or $commit -eq $after) { throw 'Without this commit there is nothing to compare' }
            $commits = @($commits | Where-Object { $_ -ne $commit })
        }
    }

    # 3. The processes, in turns
    $cpu = if ($env:OS -eq 'Windows_NT') { (Get-CimInstance Win32_Processor | Select-Object -First 1).Name } else { "$(uname -m)" }
    Write-Result "Icons, one frame that did not change: $before (before the clips) against $after, and the same with a smaller stroke ($fix)"
    Write-Result "$cpu, $([Environment]::ProcessorCount) threads, $([Environment]::OSVersion.VersionString), runtime $((dotnet --list-runtimes | Select-String 'NETCore.App 11' | Select-Object -Last 1).ToString().Split(' ')[1]), $((Get-Date).ToString('yyyy-MM-dd HH:mm', $invariant))"
    Write-Host "Measuring ($([int]$clock.Elapsed.TotalSeconds) s)"
    $null = Invoke-Icons $before '0' # The first process reads all files from the disk
    Measure-Commits @($before, $after, $fix) '0' $Processes
    Measure-Commits @($before, $after, $fix) '1' $Processes
    Measure-Commits (@($before) + $between) '0' $BetweenProcesses
    Write-Table $commits '0'
    Write-Table @($before, $after, $fix) '1'
    Write-Result ''
    Write-Result 'Each process: least and median ns of a frame, cycles, GHz, instances'
    foreach ($key in ($results.Keys | Sort-Object)) {
        $parts = $key.Split(' ')
        foreach ($numbers in $results[$key]) { $lines.Add("profile $($parts[0]) $($parts[1]): " + (($numbers | ForEach-Object { $_.ToString($invariant) }) -join ' ')) }
    }

    # 4. The machine code of the two methods that use the stroke, without a profile
    foreach ($commit in @($before, $after)) {
        $file = Join-Path $folder "code-$commit.txt"
        $env:DOTNET_JitStdOutFile = $file
        $env:DOTNET_JitDisasm = 'AddPath GetTiles'
        $null = Invoke-Icons $commit '0'
        $env:DOTNET_JitStdOutFile = $null
        $env:DOTNET_JitDisasm = $null
        $lines.Add('')
        $lines.Add("==== Machine code of $commit ====")
        if (Test-Path $file) {
            # Only what the JIT optimized, and only the methods of the renderer
            $keep = $false
            foreach ($line in [IO.File]::ReadAllLines($file)) {
                if ($line.StartsWith('; Assembly listing for method')) { $keep = $line.Contains('XenoAtom.Drawing.Vulkan') -and $line.Contains('(Tier1') }
                if ($keep -and $line.Trim()) { $lines.Add($line) }
            }
        }
    }
}
catch {
    Write-Result "Stopped: $_"
}
finally {
    # 5. Clean up what this script created
    foreach ($tree in $added) {
        git -C $tree checkout --quiet -- . 2>$null
        git -C $Repository -c core.longpaths=true worktree remove $tree 2>$null
        if ($LASTEXITCODE -ne 0) { Write-Host "Not removed: $tree. Remove it with: git worktree remove $tree" }
    }
    if (@($added | Where-Object { Test-Path $_ }).Count -eq 0) { Remove-Item -Recurse -Force $folder }
    $lines.Add('')
    $lines.Add("Took $([int]$clock.Elapsed.TotalSeconds) s")
    [IO.File]::WriteAllLines($Out, $lines)
    Write-Host "Done after $([int]$clock.Elapsed.TotalSeconds) s. The result is in $Out"
}
