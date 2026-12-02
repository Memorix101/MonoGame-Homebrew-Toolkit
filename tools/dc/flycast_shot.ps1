# Screenshot of the Windows Flycast window (or its serial window with -serial), for checking
# Dreamcast builds from WSL: powershell.exe -ExecutionPolicy Bypass -File <windows path of this
# file> -out C:\...\shot.png [-count n -interval ms]. PrintWindow with PW_RENDERFULLCONTENT:
# the window's own content, also when it is covered; it is not brought to the front.
param([string]$out, [string]$proc = "flycast-dev", [switch]$serial, [int]$count = 1, [int]$interval = 300)
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System; using System.Text; using System.Collections.Generic; using System.Runtime.InteropServices;
public class W {
 public delegate bool EnumProc(IntPtr h, IntPtr l);
 [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc f, IntPtr l);
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
 [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
 [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
 public struct RECT { public int L, T, R, B; }
 public static List<IntPtr> Of(uint pid) { var l = new List<IntPtr>(); EnumWindows((h, x) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h)) l.Add(h); return true; }, IntPtr.Zero); return l; }
 public static string Title(IntPtr h) { var s = new StringBuilder(256); GetWindowText(h, s, 256); return s.ToString(); }
}
"@
for ($i = 0; $i -lt $count; $i++) {
  $p = $null
  $tries = 0
  while ($p -eq $null -and $tries -lt 50) { $p = Get-Process $proc -ErrorAction SilentlyContinue | Select-Object -First 1; if ($p -eq $null) { Start-Sleep -Milliseconds 100; $tries++ } }
  if ($p -eq $null) { "no $proc process"; exit 1 }
  $h = [W]::Of([uint32]$p.Id) | Where-Object { (([W]::Title($_)).Contains("Serial") -eq [bool]$serial) } | Select-Object -First 1
  if ($h -eq $null) { Start-Sleep -Milliseconds $interval; continue }
  $r = New-Object W+RECT
  [W]::GetWindowRect($h, [ref]$r) | Out-Null
  $w = $r.R - $r.L; $hh = $r.B - $r.T
  $bmp = New-Object System.Drawing.Bitmap $w, $hh
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $hdc = $g.GetHdc(); [W]::PrintWindow($h, $hdc, 2) | Out-Null; $g.ReleaseHdc($hdc)
  $name = if ($count -gt 1) { $out.Replace(".png", "-$i.png") } else { $out }
  $bmp.Save($name)
  Start-Sleep -Milliseconds $interval
}
"done"
