# Portable, user-local setup. No PATH, driver, registry or machine-wide changes.
[CmdletBinding()]
param(
    [ValidateSet("NPU","GPU","CPU")][string]$Device = "NPU",
    [ValidateSet("0.8B","2B","4B","9B")][string]$Model = "4B",
    [switch]$CheckOnly,
    [switch]$SpeechInputOnly
)
$ErrorActionPreference = "Stop"
$base = $PSScriptRoot
$cache = Join-Path $base ".downloads"
$manifest = Get-Content -LiteralPath (Join-Path $base "assets.lock.json") -Raw -Encoding UTF8 | ConvertFrom-Json
if (-not [Environment]::Is64BitOperatingSystem -or $env:OS -ne "Windows_NT") { throw "Windows x64 is required." }
if (-not (Test-Path -LiteralPath (Join-Path $base "StellarChat.exe")) -and -not (Test-Path -LiteralPath (Join-Path $base "Aemeath.exe"))) {
    throw "First extract the entire Windows release ZIP or publish the client into this directory."
}
function Test-StellarFile([string]$Path, [string]$Hash, [long]$Bytes) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) {return $false}
    if ((Get-Item -LiteralPath $Path).Length -ne $Bytes) {return $false}
    return ((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -eq $Hash)
}
function Get-StellarFile([string]$Url, [string]$Path, [string]$Hash, [long]$Bytes) {
    if (Test-StellarFile $Path $Hash $Bytes) {return}
    if ($CheckOnly) {throw "Missing or damaged file: $Path"}
    if ($Url -notmatch '^https://(huggingface\.co/(FastFlowLM|Xenova|unsloth|ggerganov)/|github\.com/(ROCm/FastFlowLM|ggml-org/llama\.cpp|ggml-org/whisper\.cpp)/releases/download/)') {throw "Unexpected asset location."}
    $folder = Split-Path -Parent $Path
    [void][IO.Directory]::CreateDirectory($folder)
    $part = $Path+".part"
    $piece = $part+".block"
    if ((Test-Path -LiteralPath $part) -and (Get-Item -LiteralPath $part).Length -ge $Bytes) {Remove-Item -LiteralPath $part}
    [long]$offset = 0
    if (Test-Path -LiteralPath $part) {$offset=(Get-Item -LiteralPath $part).Length}
    while ($offset -lt $Bytes) {
        $options = @("--proto","=https","--proto-redir","=https","-fsSL","--retry","3","--connect-timeout","25","--max-time","300")
        [long]$end = $Bytes - 1
        if ($Bytes -gt 100MB) {
            $end = [Math]::Min([long]($offset+32MB-1),[long]($Bytes-1))
            $options += @("--range","$offset-$end")
        } elseif ($offset -gt 0) {Remove-Item -LiteralPath $part; $offset=0}
        Write-Host ("{0}   {1:N0} / {2:N0} MiB" -f (Split-Path -Leaf $Path),($offset/1MB),($Bytes/1MB))
        & curl.exe @options -o $piece $Url
        if ($LASTEXITCODE -ne 0) {throw "Transfer failed. Run setup again to retry."}
        $length=(Get-Item -LiteralPath $piece).Length
        if ($length -eq $Bytes) {
            Move-Item -LiteralPath $piece -Destination $part -Force
            break
        }
        if ($length -ne ($end-$offset+1)) {throw "Unexpected range length for $Path"}
        $out=[IO.File]::Open($part,[IO.FileMode]::Append)
        try {
            $inputFile=[IO.File]::OpenRead($piece)
            try {$inputFile.CopyTo($out)} finally {$inputFile.Dispose()}
        } finally {$out.Dispose()}
        Remove-Item -LiteralPath $piece
        $offset += $length
    }
    if (!(Test-StellarFile $part $Hash $Bytes)) {throw "SHA256 mismatch: $Path. The file has not been activated."}
    if (Test-Path -LiteralPath $Path) {
        $backup=$Path+"."+[Guid]::NewGuid().ToString('N')+".bak"
        [IO.File]::Replace($part,$Path,$backup)
    } else {[IO.File]::Move($part,$Path)}
}
if ($SpeechInputOnly) {
    $folder=Join-Path $base "speech-input"
    $engine=Join-Path $folder "engine"
    $cli="Release\whisper-cli.exe"
    if (!(Test-Path -LiteralPath (Join-Path $engine $cli))) {
        if ($CheckOnly) {throw "Missing whisper.cpp runtime"}
        if (Test-Path -LiteralPath $engine) {throw "Existing incomplete speech-input/engine. Rename the folder before retrying."}
        $archive=Join-Path $cache "whisper-b5907.zip"
        Get-StellarFile "https://github.com/ggml-org/whisper.cpp/releases/download/b5907/whisper-bin-x64.zip" $archive "ecca07b277d943e9b9f4712856a144b857271a6b333104e511e1988e80db582b" 9168428
        $temp=Join-Path $cache ("asr-"+[Guid]::NewGuid().ToString("N"))
        Expand-Archive -LiteralPath $archive -DestinationPath $temp
        if (!(Test-Path -LiteralPath (Join-Path $temp $cli))) {throw "Unexpected whisper.cpp layout"}
        [void][IO.Directory]::CreateDirectory($folder)
        [IO.Directory]::Move($temp,$engine)
    }
    $asrModelFile=Join-Path $folder "ggml-small-q5_1.bin"
    Get-StellarFile "https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-small-q5_1.bin" $asrModelFile "ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb" 190085487
    Write-Host "Ready: local microphone transcription with whisper.cpp. No microphone was opened."
    return
}
$Device=$Device.ToUpperInvariant()
$Model=$Model.ToUpperInvariant()
if ($Device -eq "NPU") {
    $runtime = Join-Path $base "runtime"
    $server = "flm.exe"
    $key = $Model
    $archiveInfo = [pscustomobject]@{
        url = "https://github.com/ROCm/FastFlowLM/releases/download/v1.0.17/fastflowlm_1.0.17_windows_amd64.zip"
        file = "flm-1.0.17.zip"
        sha256 = "1cfa27b8663189ec5f3e51fef097b007dc8401fed9a3e6db4c1a86eb9b6f7ec5"
        bytes = 67482834
    }
} else {
    $runtime = Join-Path $base "runtime-$Device"
    $server = "llama-server.exe"
    $key = "GGUF-$Model"
    $archiveInfo=$manifest.$Device
}
if (!$manifest.$key -or !$manifest.BGE) {throw "Missing model in assets.lock.json"}
if (!(Test-Path -LiteralPath (Join-Path $runtime $server))) {
    if ($CheckOnly) {throw "Missing runtime for $Device"}
    if ($archiveInfo.file -notmatch '^[A-Za-z0-9_.-]+\.zip$') {throw "Unexpected archive name"}
    $archive = Join-Path $cache $archiveInfo.file
    Get-StellarFile $archiveInfo.url $archive $archiveInfo.sha256 $archiveInfo.bytes
    if (Test-Path -LiteralPath $runtime) {throw "Existing incomplete runtime folder. Rename it before retrying."}
    $temp = Join-Path $cache ($Device+"-"+[Guid]::NewGuid().ToString("N"))
    Expand-Archive -LiteralPath $archive -DestinationPath $temp
    if (!(Test-Path -LiteralPath (Join-Path $temp $server))) {throw "Unexpected runtime layout"}
    [IO.Directory]::Move($temp,$runtime)
}
if ($Device -eq "NPU" -and !(Test-Path -LiteralPath (Join-Path $runtime "model_list.json"))) {throw "Missing FLM catalog"}
foreach ($entry in @($manifest.BGE)+@($manifest.$key)) {
    if ($entry.file -notmatch '^models/[A-Za-z0-9.-]+/[A-Za-z0-9_.-]+$' -or $entry.file.Contains("..")) {throw "Unexpected asset path"}
    $target = Join-Path $base $entry.file
    Get-StellarFile $entry.url $target $entry.sha256 $entry.bytes
}
Write-Host "Ready: $Device + Qwen3.5-$Model + BGE. Start the EXE next to this script."
