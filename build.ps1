#!/usr/bin/env pwsh
# Build the tool. The output is a small, self-contained-free .exe that runs
# directly on Windows AND, unmodified, on the handheld via `mono xwbshrink.exe`
# — no separate arm64 publish step needed.
dotnet build -c Release
Write-Host ""
Write-Host "Built: bin\Release\net48\xwbshrink.exe"
Write-Host "Windows : .\bin\Release\net48\xwbshrink.exe optimize <file.xwb>"
Write-Host "Device  : mono xwbshrink.exe optimize <file.xwb>   (copy the same .exe over)"
