param(
    [Parameter(Mandatory = $true)]
    [string]$OutputPath,

    [string]$TitlePattern = "Instance expérimentale"
)

Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;

public static class CppPilotWindowCapture
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr handle, out Rect rect);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr handle);

    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr handle, int command);

    public delegate bool EnumWindowsCallback(IntPtr handle, IntPtr parameter);

    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr parameter);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr handle);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetWindowText(IntPtr handle, StringBuilder text, int maximumCount);
}
"@

$matchedWindow = [IntPtr]::Zero
$callback = [CppPilotWindowCapture+EnumWindowsCallback] {
    param($handle, $parameter)

    if ([CppPilotWindowCapture]::IsWindowVisible($handle)) {
        $title = New-Object System.Text.StringBuilder 512
        [void][CppPilotWindowCapture]::GetWindowText($handle, $title, $title.Capacity)
        if ($title.ToString() -like "*$TitlePattern*") {
            $script:matchedWindow = $handle
            return $false
        }
    }

    return $true
}

[void][CppPilotWindowCapture]::EnumWindows($callback, [IntPtr]::Zero)

if ($matchedWindow -eq [IntPtr]::Zero) {
    throw "No Visual Studio window matched '$TitlePattern'."
}

[CppPilotWindowCapture]::ShowWindow($matchedWindow, 3) | Out-Null
[CppPilotWindowCapture]::SetForegroundWindow($matchedWindow) | Out-Null
Start-Sleep -Milliseconds 750

$rect = New-Object CppPilotWindowCapture+Rect
if (-not [CppPilotWindowCapture]::GetWindowRect($matchedWindow, [ref]$rect)) {
    throw "Could not read the Visual Studio window bounds."
}

$width = $rect.Right - $rect.Left
$height = $rect.Bottom - $rect.Top
$bitmap = New-Object System.Drawing.Bitmap $width, $height
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)

try {
    $graphics.CopyFromScreen($rect.Left, $rect.Top, 0, 0, $bitmap.Size)
    $directory = Split-Path -Parent $OutputPath
    New-Item -ItemType Directory -Force -Path $directory | Out-Null
    $bitmap.Save($OutputPath, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $graphics.Dispose()
    $bitmap.Dispose()
}

Write-Output $OutputPath
