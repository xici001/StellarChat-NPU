# Optional local GSV adapter. No character files are supplied or downloaded by this script.
[CmdletBinding()]
param(
    [string]$Pack,
    [switch]$DirectML,
    [switch]$CheckOnly
)
$ErrorActionPreference = "Stop"
$voices = Join-Path $PSScriptRoot "voices"
$target = Join-Path $voices "ONNX_aimisiV2"
$cache = Join-Path $PSScriptRoot ".downloads"
$python = Join-Path $voices "python"
$py = Join-Path $python "python.exe"
$dml = Join-Path $voices "directml"
if (!(Test-Path -LiteralPath (Join-Path $voices "worker.py"))) {throw "Missing voices/worker.py"}
if (!$Pack) {$Pack=$target}
if (!(Test-Path -LiteralPath $Pack -PathType Container)) {throw "Specify -Pack with the extracted ONNX_aimisiV2 folder. See voices/README.md."}
$Pack=(Get-Item -LiteralPath $Pack).FullName
$list = Join-Path $Pack "SHA256SUMS.txt"
if ((Get-FileHash -LiteralPath $list -Algorithm SHA256).Hash -ne "dfb3a6c453011bd8b8c8644fd7c9b7708d524538a209e2db4d74ff99d3fe6101") {
    throw "Unsupported pack or changed checksum list. See voices/README.md."
}
$files=@("SHA256SUMS.txt")
foreach ($line in Get-Content -LiteralPath $list) {
    if ($line -notmatch '^([0-9a-f]{64})  ([a-z0-9_][a-z0-9_./-]*)$' -or $line.Contains("..")) {throw "Unexpected path in manifest."}
    $hash=$Matches[1]
    $name=$Matches[2]
    if ((Get-FileHash -LiteralPath (Join-Path $Pack $name) -Algorithm SHA256).Hash -ne $hash) {throw "Bad checksum: $name"}
    $files+=$name
}
Write-Host "Verified GSV files."
if ($CheckOnly) {return}
if ($Pack -ne $target -and (Test-Path -LiteralPath $target)) {throw "A pack is already installed. Omit -Pack to use it."}
[void][IO.Directory]::CreateDirectory($cache)
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Get-VoiceArchive([string]$Name,[string]$Url,[string]$Digest) {
    $file=Join-Path $cache $Name
    if (!(Test-Path -LiteralPath $file) -or (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $Digest) {
        & curl.exe --proto '=https' --proto-redir '=https' -fsSL --retry 3 --max-time 300 -o $file $Url
        if ($LASTEXITCODE -ne 0 -or (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $Digest) {throw "Failed verification for $Name"}
    }
    return $file
}
function Install-VoicePackages {
    & $py -I -X utf8 -m pip --isolated --disable-pip-version-check --no-cache-dir install --no-warn-script-location --no-deps --no-index @args
    if ($LASTEXITCODE -ne 0) {throw "Dependency installation failed."}
}
if (!(Test-Path -LiteralPath $py)) {
    if(Test-Path -LiteralPath $python){throw "Existing incomplete Python directory. Rename it before retrying."}
    $zip=Get-VoiceArchive "python311.zip" "https://www.python.org/ftp/python/3.11.9/python-3.11.9-embed-amd64.zip" "009d6bf7e3b2ddca3d784fa09f90fe54336d5b60f0e0f305c37f400bf83cfd3b"
    $pip=Get-VoiceArchive "pip.zip" "https://files.pythonhosted.org/packages/44/3c/d717024885424591d5376220b5e836c2d5293ce2011523c9de23ff7bf068/pip-25.3-py3-none-any.whl" "9655943313a94722b7774661c21049070f6bbb0a1516bf02f7c8d5d9201514cd"
    $tmp=Join-Path $cache ([Guid]::NewGuid().ToString("N"))
    [IO.Compression.ZipFile]::ExtractToDirectory($zip,$tmp)
    [IO.Compression.ZipFile]::ExtractToDirectory($pip,(Join-Path $tmp "Lib\site-packages"))
    Set-Content -LiteralPath (Join-Path $tmp "python311._pth") -Encoding ASCII -Value @("python311.zip",".","Lib\site-packages","import site")
    [IO.Directory]::Move($tmp,$python)
}
$packages=Get-Content -LiteralPath (Join-Path $PSScriptRoot "voices.lock.json") -Raw -Encoding UTF8 | ConvertFrom-Json
$wheels=@()
foreach($item in $packages) {
    if ($item.url -notmatch '^https://files\.pythonhosted\.org/packages/[a-f0-9/]+/([a-zA-Z0-9_+.-]+\.(whl|tar\.gz))$') {throw "Invalid dependency URL"}
    $filename=$Matches[1]
    $gpu=$item.name -like 'onnxruntime_directml-*'
    if ($gpu -and !$DirectML) {continue}
    Write-Host $item.name
    $archive=Get-VoiceArchive $filename $item.url $item.hash
    if ($gpu) {$gpuWheel=$archive}
    elseif ($item.name -like 'jieba-*') {$jieba=$archive}
    else {$wheels+=$archive}
}
Install-VoicePackages @wheels
Install-VoicePackages --no-build-isolation $jieba
if ($DirectML) {Install-VoicePackages --target $dml --upgrade $gpuWheel}
if ($Pack -ne $target) {
    $tmp=Join-Path $cache ([Guid]::NewGuid().ToString("N"))
    foreach ($name in $files) {
        $dest=Join-Path $tmp $name
        [void][IO.Directory]::CreateDirectory((Split-Path -Parent $dest))
        Copy-Item -LiteralPath (Join-Path $Pack $name) -Destination $dest
    }
    [IO.Directory]::Move($tmp,$target)
}
Write-Host "Voice ready. Open Settings and select a voice and a device."
