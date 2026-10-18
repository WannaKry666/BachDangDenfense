# Sinh lại texture lửa cho Hỏa công vào Assets/_Project/Resources/VFX.
# Chạy: powershell -ExecutionPolicy Bypass -File Tools/VfxTextures/build.ps1
Add-Type -Path "$PSScriptRoot\FireTex.cs" -ReferencedAssemblies System.Drawing
$out = Join-Path $PSScriptRoot "..\..\Assets\_Project\Resources\VFX"
New-Item -ItemType Directory -Force $out | Out-Null
[FireTex2]::Flames("$out\Fire_Flipbook.png", 8, 128)
[FireTex2]::Smoke("$out\Fire_Smoke.png", 256)
[FireTex2]::Glow("$out\Fire_WaterGlow.png", 512)
