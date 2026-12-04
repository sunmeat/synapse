param([string]$Artifacts = (Join-Path $PSScriptRoot '../artifacts'))
python (Join-Path $PSScriptRoot 'check-package.py') $Artifacts
exit $LASTEXITCODE
