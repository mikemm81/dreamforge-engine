# Saves video frames of a lab run at moments of its recording, as PNG (for reading on-screen messages).
#   pwsh -File frames.ps1 -Run <run folder> -At 60.1,92.2   (seconds on the recorder clock: the "t" of events.jsonl / 1000)
# The video file that was being written at that moment is picked by its creation time against the recorder's start.
# Frames go to <run folder>\frames\frame_<recorder seconds>s.png (outside the repo). What is on screen lags the
# recording by about 1.3 s (session 0: a cast seen in memory at 60.1 s shows at 58.8 s on this clock); -Shift adds seconds.
param([Parameter(Mandatory)] [string]$Run, [Parameter(Mandatory)] [string]$At, [double]$Shift = 0)
$times = [double[]]($At -split '[ ,]+' | Where-Object { $_ })
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition (Get-Content -Raw (Join-Path $PSScriptRoot 'VideoFrames.cs'))
$start = [DateTime]((Get-Content (Join-Path $Run 'rec\events.jsonl') -TotalCount 1 | ConvertFrom-Json).wall)
$out = New-Item -ItemType Directory -Force (Join-Path $Run 'frames')
$videos = Get-ChildItem (Join-Path $Run 'capture') -Filter *.avi | Sort-Object CreationTime
foreach ($v in $videos) {
  $v0 = ($v.CreationTime - $start).TotalSeconds
  $mine = $times | Where-Object { $_ -ge $v0 -and ($v -eq $videos[-1] -or $_ -lt (($videos[[array]::IndexOf($videos, $v) + 1].CreationTime - $start).TotalSeconds)) }
  if (-not $mine) { continue }
  "{0}: starts at {1:N2} s" -f $v.Name, $v0
  [VideoFrames]::Dump($v.FullName, $out.FullName, [double[]]($mine | ForEach-Object { $_ - $v0 + $Shift }), $v0)
}
