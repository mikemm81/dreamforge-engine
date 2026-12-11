# Starts one lab run of the original game in DOSBox-X, on a FRESH COPY of a lab master folder, and records it.
#
#   pwsh lab-run.ps1 -Lab <lab folder> -DosboxX <dosbox-x.exe> [-CdImage <game.gog>] [-Name <label>] [-Mode play|drive]
#                    [-NoRecord] [-NoVideo] [-KeepMemoryFile]
# play mode records video (DX-CAPTURE /V); Ctrl+F10 frees the mouse.
#
# <lab folder>\master\ is a copy of the sandbox game folder with a LAB_MASTER.txt marker in it. The script refuses any
# master without the marker, so it can't be pointed at the real game folder. Each run gets <lab folder>\runs\<time>-<name>\:
#   game\       fresh copy of master (the game saves here, nowhere else)
#   run.conf    the DOSBox-X config written for this run
#   guest.mem   the emulated PC's memory, kept in a file by DOSBox-X ("memory file"); deleted after the run
#   capture\    video of the run (DX-CAPTURE /V), and any screenshots
#   rec\        the recorder's output (see recorder.ps1)
# Nothing here is in the repo, and no path is written into the repo: pass them as arguments (or use a local wrapper).
param(
  [Parameter(Mandatory)] [string]$Lab,
  [Parameter(Mandatory)] [string]$DosboxX,
  [string]$CdImage = '',
  [string]$Name = 'run',
  [ValidateSet('play', 'drive')] [string]$Mode = 'play',
  [switch]$NoRecord,
  [switch]$NoVideo,
  [switch]$KeepMemoryFile
)
$ErrorActionPreference = 'Stop'
$master = Join-Path $Lab 'master'
if (-not (Test-Path (Join-Path $master 'LAB_MASTER.txt'))) { throw "No LAB_MASTER.txt in $master; refusing to copy from it." }
if (-not (Test-Path $DosboxX)) { throw "DOSBox-X not found: $DosboxX" }

$run = Join-Path $Lab ("runs\{0}-{1}" -f (Get-Date -Format 'yyyyMMdd-HHmmss'), ($Name -replace '[^\w-]', '_'))
$game = Join-Path $run 'game'
New-Item -ItemType Directory -Force $game, (Join-Path $run 'capture'), (Join-Path $run 'rec') | Out-Null
robocopy $master $game /E /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "copy failed ($LASTEXITCODE)" }
Remove-Item -LiteralPath (Join-Path $game 'LAB_MASTER.txt')

# play: a person plays; mouse captured by a click, sound on. drive: mouse not captured, no sound (scripted tests).
$lock = if ($Mode -eq 'play') { 'true' } else { 'false' }
$mouseEmu = if ($Mode -eq 'play') { 'locked' } else { 'always' }   # 'always': posted mouse messages reach the game
$sound = if ($Mode -eq 'play') { 'false' } else { 'true' }
$mem = Join-Path $run 'guest.mem'
$cd = if ($CdImage) { "imgmount d `"$CdImage`" -t iso" } else { 'rem no CD image' }
# play: DOSBox-X records video (and sound) for as long as the game runs, into capture\
$runGame = if ($Mode -eq 'play' -and -not $NoVideo) { 'dx-capture /V m.exe' } else { 'm.exe' }
@"
[sdl]
fullscreen=false
windowresolution=original
output=surface
autolock=$lock
mouse_emulation=$mouseEmu
sensitivity=100
showmenu=true
[dosbox]
machine=svga_s3
memsize=16
memory file=$mem
captures=$(Join-Path $run 'capture')
quit warning=false
[render]
aspect=false
scaler=normal2x
frameskip=0
[cpu]
core=auto
cputype=auto
cycles=auto
[mixer]
nosound=$sound
rate=44100
[sblaster]
sbtype=sb16
sbbase=220
irq=7
dma=1
hdma=5
[dos]
xms=true
ems=true
umb=true
[autoexec]
@echo off
mount c "$game"
$cd
c:
$runGame
exit
"@ | Set-Content -Encoding ascii (Join-Path $run 'run.conf')

# drive: window messages instead of DirectInput, so keys and mouse posted to the window reach the game
if ($Mode -eq 'drive' -and $DosboxX -notmatch 'SDL2') { $env:SDL_VIDEODRIVER = 'windib' }
$dbArgs = @('-conf', "`"$(Join-Path $run 'run.conf')`"", '-fastlaunch')
$p = Start-Process -FilePath $DosboxX -WorkingDirectory (Split-Path $DosboxX) -PassThru -ArgumentList $dbArgs
"run folder: $run"
"DOSBox-X pid $($p.Id)"
if (-not $NoRecord) {
  $rec = Start-Process -FilePath (Get-Process -Id $PID).Path -PassThru -WindowStyle Hidden -ArgumentList @(
    '-NoProfile', '-File', "`"$(Join-Path $PSScriptRoot 'recorder.ps1')`"",
    '-ProcessId', $p.Id, '-MemoryFile', "`"$mem`"", '-Out', "`"$(Join-Path $run 'rec')`"", '-Capture', "`"$(Join-Path $run 'capture')`"")
  "recorder pid $($rec.Id) (stops by itself when DOSBox-X closes)"
}
Set-Content (Join-Path $run 'pids.txt') "$($p.Id)"
if ($Mode -eq 'play') {
  $p.WaitForExit()
  if ($rec) { $rec.WaitForExit(15000) | Out-Null }
  if (-not $KeepMemoryFile -and (Test-Path $mem)) { Remove-Item -LiteralPath $mem }
  "DOSBox-X closed. Recording in $(Join-Path $run 'rec'), video in $(Join-Path $run 'capture')."
}
