# PowerShell 7. Run from the Drawing checkout. Put bitmap.patch beside this script.
param(
    [Parameter(Mandatory)] [string] $Graphics,
    [Parameter(Mandatory)] [string] $Out,
    [string[]] $Adapters = @('7600 XT', '4070'),
    [ValidateSet('Both', 'Build', 'Measure')] [string] $Step = 'Both'
)
$ErrorActionPreference = 'Stop'
$Drawing = (Get-Location).Path
$Graphics = (Resolve-Path $Graphics).Path
$Out = [IO.Path]::GetFullPath($Out, $Drawing)
$name = 'XenoAtom.Drawing.Benchmarks'
$feed = Join-Path $Out 'feed'
$props = Join-Path $Out 'versions.props'
$targets = Join-Path $Out 'patch.targets'
$source = 'src/XenoAtom.Drawing.Vulkan/ImageTexture.cs'
$patch = Join-Path $PSScriptRoot 'bitmap.patch'
function Invoke-CheckedDotnet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $args failed ($LASTEXITCODE)" }
}
if ($Step -ne 'Measure') {
    # Give each package a fresh version so a previous run cannot win in NuGet's cache.
    $version = '1.3.1-textures.' + [guid]::NewGuid().ToString('N')
    New-Item -ItemType Directory -Force $feed | Out-Null
    Push-Location (Join-Path $Graphics 'src')
    try {
        Invoke-CheckedDotnet pack XenoAtom.Graphics -c Release -o $feed "-p:MinVerVersionOverride=$version"
    } finally { Pop-Location }

    # Only the copy under Out changes. MSBuild selects it in the patched build.
    $copy = Join-Path $Out $source
    New-Item -ItemType Directory -Force (Split-Path $copy) | Out-Null
    Copy-Item $source $copy -Force
    Push-Location $Out
    try {
        git apply --no-index --ignore-space-change $patch
        if ($LASTEXITCODE -ne 0) { throw 'bitmap.patch did not apply' }
    } finally { Pop-Location }

    $base = [Security.SecurityElement]::Escape((Join-Path $Drawing 'src/Directory.Packages.props'))
    @"
<Project>
  <Import Project="$base" />
  <ItemGroup>
    <PackageVersion Update="XenoAtom.Graphics" Version="$version" />
  </ItemGroup>
</Project>
"@ | Set-Content -Encoding utf8 $props
    @'
<Project>
  <ItemGroup Condition="'$(MSBuildProjectName)' == 'XenoAtom.Drawing.Vulkan'">
    <Compile Remove="ImageTexture.cs" />
    <Compile Include="$(MSBuildThisFileDirectory)src/XenoAtom.Drawing.Vulkan/ImageTexture.cs" Link="ImageTexture.cs" />
  </ItemGroup>
</Project>
'@ | Set-Content -Encoding utf8 $targets

    Push-Location (Join-Path $Drawing 'src')
    try {
        foreach ($variant in 'before','after') {
            $artifacts = Join-Path $Out $variant
            $options = @("-p:DirectoryPackagesPropsPath=$props", "-p:RestoreAdditionalProjectSources=$feed", "-p:ArtifactsPath=$artifacts")
            if ($variant -eq 'after') { $options += "-p:CustomAfterMicrosoftCommonTargets=$targets" }
            Invoke-CheckedDotnet build $name -c Release '-m:4' @options
        }
    } finally { Pop-Location }
}
# Also check when measuring separately, in case only one build has been replaced.
$version = ([xml](Get-Content -Raw -LiteralPath $props)).Project.ItemGroup.PackageVersion.Version
if (!$version) { throw "Missing trial version in $props" }
foreach ($variant in 'before','after') {
    $deps = Join-Path $Out "$variant/bin/$name/release/$name.deps.json"
    if (!(Select-String -Quiet -SimpleMatch -Pattern "XenoAtom.Graphics/$version" -LiteralPath $deps)) { throw "Missing $version in $deps" }
}
if ($Step -ne 'Build') {
    foreach ($adapter in $Adapters) {
        foreach ($variant in 'before','after') {
            $dll = Join-Path $Out "$variant/bin/$name/release/$name.dll"
            $file = Join-Path $Out "textures-$adapter-$variant.md"
            Invoke-CheckedDotnet $dll textures --adapter $adapter | Tee-Object -FilePath $file
            if (Select-String -Quiet -SimpleMatch 'Missing MutableSrgb' $file) { throw 'Wrong Graphics package loaded' }
            $flag = if ($variant -eq 'before') { 'MutableFormat' } else { 'MutableSrgb' }
            if (!(Select-String -Quiet -Pattern "Bitmap \([^)]*$flag" $file)) { throw "Expected $flag in $file" }
        }
    }
}
