# PowerShell 7. Run from a clean checkout of XenoAtom.Drawing. Put image-texels.patch beside this script.
# Compares three versions: before the repairs, after them, and after them with image-texels.patch.
param(
    [Parameter(Mandatory)] [string] $Out,
    [ValidateSet('Build', 'Probe', 'Measure', 'Test')] [string] $Step,
    [string] $Before = 'dbe3c32f',
    [int[]] $Gpus = @(0, 2),
    [int] $Rounds = 2
)
$ErrorActionPreference = 'Stop'
$Out = [IO.Path]::GetFullPath($Out, (Get-Location).Path)
$patch = Join-Path $PSScriptRoot 'image-texels.patch'
$versions = 'before', 'after', 'texels'

function Invoke-Checked([string] $Program) {
    & $Program @args
    if ($LASTEXITCODE -ne 0) { throw "$Program $args failed ($LASTEXITCODE)" }
}

# Runs the benchmarks of a version and keeps what they print.
function Invoke-Benchmark([string] $Version, [int] $Gpu, [string] $File, [string[]] $Arguments) {
    $dll = Get-ChildItem (Join-Path $Out "$Version/src/XenoAtom.Drawing.Benchmarks/bin/Release") -Recurse -Filter XenoAtom.Drawing.Benchmarks.dll | Select-Object -First 1
    if (!$dll) { throw "Run -Step Build first: $Version has no benchmarks" }
    $env:XENOATOM_DRAWING_GPU = "$Gpu"
    Write-Host "$(Get-Date -Format HH:mm:ss) GPU $Gpu, ${Version}: $Arguments"
    Invoke-Checked dotnet $dll.FullName @Arguments | Out-File -Encoding utf8 (Join-Path $Out $File)
}

try {
    switch ($Step) {
        'Build' {
            if (git status --porcelain) { throw 'The checkout has changes. Keep them in a commit or a stash first.' }
            New-Item -ItemType Directory -Force $Out | Out-Null
            foreach ($version in $versions) {
                $commit = $version -eq 'before' ? $Before : 'HEAD'
                Invoke-Checked git worktree add --detach (Join-Path $Out $version) $commit
            }
            Invoke-Checked git -C (Join-Path $Out texels) apply --ignore-space-change $patch
            foreach ($version in $versions) {
                Push-Location (Join-Path $Out "$version/src")
                try {
                    Invoke-Checked dotnet build XenoAtom.Drawing.Benchmarks -c Release
                    if ($version -ne 'before') { Invoke-Checked dotnet build XenoAtom.Drawing.Vulkan.Tests -c Release }
                } finally { Pop-Location }
            }
        }
        'Probe' {
            # Both have shaders of their own, so the version does not matter.
            foreach ($gpu in $Gpus) {
                Invoke-Benchmark after $gpu "sampler-$gpu.txt" sampler
                Invoke-Benchmark after $gpu "blend-$gpu.txt" blend
            }
        }
        'Measure' {
            for ($round = 1; $round -le $Rounds; $round++) {
                # The second round goes backwards, so a GPU that gets warm favors no version.
                $order = $round % 2 ? $versions : $versions[2..0]
                foreach ($gpu in $Gpus) {
                    foreach ($version in $order) {
                        Invoke-Benchmark $version $gpu "paints-$version-$gpu-$round.txt" paints, --time
                        Invoke-Benchmark $version $gpu "scenes-$version-$gpu-$round.txt" scenes, --gpu
                    }
                }
            }
        }
        'Test' {
            # The seven tests of filtered images that are still open. A failure is a result here, so go on.
            $filter = 'RandomImages_LookTheSame', 'NineParts_HaveTheirColors', 'OpenLayersInAnyClip', 'Image_IsTheSameWithoutAGpu', 'AtExactHalves', 'LinearFilter_KeepsSmallShares'
            $filter = ($filter | ForEach-Object { "FullyQualifiedName~$_" }) -join '|'
            foreach ($gpu in $Gpus) {
                $env:XENOATOM_DRAWING_GPU = "$gpu"
                foreach ($version in 'after', 'texels') {
                    $file = Join-Path $Out "images-$version-$gpu.txt"
                    & dotnet test (Join-Path $Out "$version/src/XenoAtom.Drawing.Vulkan.Tests") -c Release --no-build --filter $filter --logger 'console;verbosity=detailed' | Out-File -Encoding utf8 $file
                    Write-Host "GPU $gpu, ${version}: $(Select-String -Path $file -Pattern '^\s*(Passed!|Failed!|Total tests|Passed:|Failed:)' | ForEach-Object { $_.Line.Trim() })"
                }
            }
        }
        default { throw 'Choose -Step Build, Probe, Measure or Test.' }
    }
} finally {
    Remove-Item Env:XENOATOM_DRAWING_GPU -ErrorAction Ignore
}
