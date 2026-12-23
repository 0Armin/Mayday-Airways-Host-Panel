param([Parameter(Mandatory)][string]$GameDir)
$ErrorActionPreference = 'Stop'
$managed = (Resolve-Path -LiteralPath (Join-Path $GameDir 'MaydayAirways_Data\Managed')).Path
$sdk = dotnet --version
$csc = Join-Path (Split-Path (Get-Command dotnet).Source) "sdk\$sdk\Roslyn\bincore\csc.dll"
$refs = 'mscorlib','System','System.Core','UnityEngine','UnityEngine.CoreModule','UnityEngine.IMGUIModule','UnityEngine.PhysicsModule','UnityEngine.UIModule','UnityEngine.UI','Unity.TextMeshPro','UnityEngine.TextRenderingModule','Unity.InputSystem','Mirror','Assembly-CSharp' | ForEach-Object { "/reference:$managed\$_.dll" }
Push-Location $PSScriptRoot
try {
    New-Item -ItemType Directory -Force out\HostPanel | Out-Null
    dotnet $csc /nologo /nostdlib /target:library /deterministic+ /optimize+ /out:out\HostPanel\MaydayPanel.dll $refs HostPanel.cs Dashboard.cs Maintenance.cs Powers.cs Failures.cs
    if ($LASTEXITCODE) {throw 'Build failed'}
    Copy-Item shield.ps1 out\HostPanel -Force
    Copy-Item doorstop_config.ini out -Force
} finally {
    Pop-Location
}
