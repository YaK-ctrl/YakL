# Makes src\pads.txt, the button layouts of known controllers, from the open SDL_GameControllerDB (zlib license).
#   tools\make-pads.ps1                      downloads the newest list
#   tools\make-pads.ps1 -source list.txt     takes a file
param([string]$source = '')
$ErrorActionPreference = 'Stop'
$out = Join-Path (Split-Path $PSScriptRoot) 'src\pads.txt'
$web = 'https://raw.githubusercontent.com/mdqinc/SDL_GameControllerDB/master/gamecontrollerdb.txt'
if ($source -eq '') {
  [Net.ServicePointManager]::SecurityProtocol = 'Tls12'
  $client = New-Object Net.WebClient
  $client.Encoding = [Text.Encoding]::UTF8
  $text = $client.DownloadString($web)
} else { $text = [IO.File]::ReadAllText((Resolve-Path $source)) }

# the order of Pads.Order in src\Pads.cs
$order = 'a', 'b', 'x', 'y', 'leftshoulder', 'rightshoulder', 'lefttrigger', 'righttrigger', 'back', 'start', 'leftstick',
  'rightstick', 'guide', 'dpup', 'dpdown', 'dpleft', 'dpright'
$digits = '0123456789abcdefghijklmnopqrstuv'
$lines = New-Object Collections.Generic.SortedDictionary[string`,string]
foreach ($line in $text -split "`r?`n") {
  # by place, not by letter: layouts "by letters" are skipped, the same controller has another line
  if ($line -notmatch '^03[0-9a-f]{30},' -or $line -notmatch 'platform:Windows') { continue }
  if ($line -match 'hint:SDL_GAMECONTROLLER_USE_BUTTON_LABELS') { continue }
  $id = $line.Substring(10, 2) + $line.Substring(8, 2) + $line.Substring(18, 2) + $line.Substring(16, 2)
  if ($id.StartsWith('0000') -or $lines.ContainsKey($id)) { continue }
  $map = @{}
  foreach ($m in [regex]::Matches($line, ',(\w+):b(\d+)(?=,)')) { $map[$m.Groups[1].Value] = [int]$m.Groups[2].Value }
  $row = -join ($order | ForEach-Object { if ($map.ContainsKey($_) -and $map[$_] -lt 32) { $digits[$map[$_]] } else { '-' } })
  if ($row.Substring(0, 2) -match '-') { continue }
  $name = ($line -split ',')[1].Trim()
  if ($name.Length -gt 40) { $name = $name.Substring(0, 40).Trim() }
  $lines[$id] = "$id $row $name"
}
$head = @(
  '# Buttons of controllers: maker and model, then the number of every button (0-9, a-v, "-" is not a button), then the name.',
  '# Made by tools\make-pads.ps1 from SDL_GameControllerDB: https://github.com/mdqinc/SDL_GameControllerDB',
  '# This is an altered, shortened version. The original: Copyright (C) 1997-2025 Sam Lantinga <slouken@libsdl.org>',
  '# This software is provided ''as-is'', without any express or implied warranty. In no event will the authors be held',
  '# liable for any damages arising from the use of this software. Permission is granted to anyone to use this software',
  '# for any purpose, including commercial applications, and to alter it and redistribute it freely, subject to the',
  '# following restrictions: 1. The origin of this software must not be misrepresented; you must not claim that you wrote',
  '# the original software. If you use this software in a product, an acknowledgment in the product documentation would be',
  '# appreciated but is not required. 2. Altered source versions must be plainly marked as such, and must not be',
  '# misrepresented as being the original software. 3. This notice may not be removed or altered from any source distribution.')
[IO.File]::WriteAllText($out, (($head + $lines.Values) -join "`n") + "`n", (New-Object Text.UTF8Encoding $false))
"controllers: $($lines.Count), $([int]((Get-Item $out).Length / 1kb)) KB"