Add-Type -Path "c:\Dev\repository\soundboard\bin\Debug\net10.0\NAudio.Core.dll"
Add-Type -Path "c:\Dev\repository\soundboard\bin\Debug\net10.0\NAudio.Wasapi.dll"

$enumerator = New-Object NAudio.CoreAudioApi.MMDeviceEnumerator
Write-Host "--- RENDER DEVICES ---"
$enumerator.EnumerateAudioEndPoints([NAudio.CoreAudioApi.DataFlow]::Render, [NAudio.CoreAudioApi.DeviceState]::Active) | ForEach-Object { $_.ID + ' - ' + $_.FriendlyName }
Write-Host "--- CAPTURE DEVICES ---"
$enumerator.EnumerateAudioEndPoints([NAudio.CoreAudioApi.DataFlow]::Capture, [NAudio.CoreAudioApi.DeviceState]::Active) | ForEach-Object { $_.ID + ' - ' + $_.FriendlyName }
