$ErrorActionPreference = 'Stop'
[Console]::InputEncoding = [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$payload = [Console]::ReadLine() | ConvertFrom-Json
$value = [string]$payload.text
[Console]::WriteLine(([ordered]@{ characters=$value.Length; lines=($value.Split([char]10)).Count } | ConvertTo-Json -Compress))
