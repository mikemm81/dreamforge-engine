# Records the original game's state from DOSBox-X's memory file while someone plays, plus their inputs.
# Black-box: it only reads the emulated PC's RAM (the "memory file" DOSBox-X keeps it in) and the host's input
# state while the DOSBox-X window is in front. Started by lab-run.ps1; stops when DOSBox-X exits.
# See docs/lab.md for what is found, how, and the output format.
param(
  [Parameter(Mandatory)] [int]$ProcessId,
  [Parameter(Mandatory)] [string]$MemoryFile,
  [Parameter(Mandatory)] [string]$Out,
  [string]$Capture = '',
  [int]$MemoryHz = 10,
  [int]$SearchSeconds = 3,
  [int]$SnapshotSeconds = 30
)
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition (Get-Content -Raw (Join-Path $PSScriptRoot 'LabRecorder.cs'))

New-Item -ItemType Directory -Force $Out | Out-Null
while (-not (Test-Path $MemoryFile)) {
  Start-Sleep -Milliseconds 200
  if (-not (Get-Process -Id $ProcessId -ErrorAction SilentlyContinue)) { exit }
}
$rec = [LabRecorder]::new($ProcessId, $MemoryFile, (Join-Path $Out 'events.jsonl'), $Capture, $MemoryHz, $SearchSeconds, $SnapshotSeconds)
$rec.Run()
