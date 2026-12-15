param([string]$Artifacts = (Join-Path $PSScriptRoot '../artifacts'))
python (Join-Path $PSScriptRoot 'pack-all.py') $Artifacts
exit $LASTEXITCODE
