# Cai / cap nhat LaptopCare tu ban build Release. Khong can admin. Author: Nguyen Trung Hieu
# Dung: powershell -ExecutionPolicy Bypass -File app\install.ps1            (cai / cap nhat)
#       powershell -ExecutionPolicy Bypass -File app\install.ps1 -Uninstall (go; so lieu va cai dat duoc giu lai)
param([switch]$Uninstall)
$ErrorActionPreference = 'Stop'

$strDest = Join-Path $env:LOCALAPPDATA 'Programs\LaptopCare'
$strLink = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\LaptopCare.lnk'
$strLinkLite = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\LaptopCare (ban nhe).lnk'
$strTask = 'LaptopCare'
$strHost = Join-Path $PSScriptRoot 'host\bin\Release\net9.0-windows'
$strLite = Join-Path $PSScriptRoot 'lite\bin\Release\net9.0-windows'
$strAgent = Join-Path $PSScriptRoot 'agent\bin\Release\net9.0-windows'

function Stop-LaptopCare {
    # Dong nhe nhang de phan chay nen ghi not so lieu va go icon khay
    $ErrorActionPreference = 'Continue'
    foreach ($strName in 'LaptopCare', 'LaptopCare.Lite', 'LaptopCare.Agent') {
        foreach ($objProc in @(Get-Process -Name $strName -ErrorAction SilentlyContinue)) {
            $null = taskkill.exe /PID $objProc.Id
            if (-not $objProc.WaitForExit(8000)) { throw "$strName chua dong duoc, dong tay roi chay lai" }
        }
    }
}

function Copy-Build([string]$strFrom, [string]$strTo, [string]$strMode) {
    $null = robocopy.exe $strFrom $strTo $strMode /R:2 /W:1 /NFL /NDL /NJH /NJS /NP /XF *.pdb
    if ($LASTEXITCODE -ge 8) { throw "Copy loi ($LASTEXITCODE): $strFrom" }
}

if ($Uninstall) {
    $strIni = Join-Path $env:LOCALAPPDATA 'LaptopCare\control.ini'
    if ((Test-Path $strIni) -and (Select-String -Path $strIni -Pattern '^enabled=1$' -Quiet)) {
        throw 'LaptopCare dang dieu khien may. Mo app > Dieu khien may > "Tra lai G-Helper" roi go'
    }
    Stop-LaptopCare
    if (Get-ScheduledTask -TaskName $strTask -ErrorAction SilentlyContinue) { Unregister-ScheduledTask -TaskName $strTask -Confirm:$false }
    foreach ($strFile in $strLink, $strLinkLite) { if (Test-Path $strFile) { Remove-Item $strFile } }
    if (Test-Path $strDest) { Remove-Item $strDest -Recurse }
    "Da go. So lieu con o $env:LOCALAPPDATA\LaptopCare"
    exit 0
}

foreach ($strFile in "$strHost\LaptopCare.exe", "$strHost\wwwroot\index.html", "$strLite\LaptopCare.Lite.exe", "$strAgent\LaptopCare.Agent.exe") {
    if (-not (Test-Path $strFile)) { throw "Chua build: thieu $strFile" }
}

$arrOpen = @('LaptopCare', 'LaptopCare.Lite' | Where-Object { Get-Process -Name $_ -ErrorAction SilentlyContinue })
# Tam ngung lich de Windows khong bat lai giua luc dang chep file; loi giua chung thi mo lich lai
$objOld = Get-ScheduledTask -TaskName $strTask -ErrorAction SilentlyContinue
if ($objOld) { $null = $objOld | Disable-ScheduledTask }
trap { if ($objOld) { $null = $objOld | Enable-ScheduledTask }; break }
Stop-LaptopCare
Copy-Build $strHost $strDest '/E'
Copy-Build $strLite $strDest '/E'
Copy-Build $strAgent $strDest '/E'
Copy-Build "$strHost\wwwroot" "$strDest\wwwroot" '/MIR' # bo file giao dien cu

$objShell = New-Object -ComObject WScript.Shell
foreach ($arr in @($strLink, 'LaptopCare.exe'), @($strLinkLite, 'LaptopCare.Lite.exe')) {
    $objLink = $objShell.CreateShortcut($arr[0])
    $objLink.TargetPath = "$strDest\$($arr[1])"
    $objLink.WorkingDirectory = $strDest
    $objLink.Save()
}

# Chay nen luc dang nhap, quyen thuong, chay ca khi dung pin, khong gioi han thoi gian
$strUser = "$env:USERDOMAIN\$env:USERNAME"
$objTrigger = New-ScheduledTaskTrigger -AtLogOn -User $strUser
$objTrigger.Delay = 'PT10S'
# Moi 5 phut Windows kiem tra: dang chay thi bo qua, bi vang thi bat lai
$objWatch = New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(1) -RepetitionInterval (New-TimeSpan -Minutes 5)
$objParam = @{
    TaskName  = $strTask
    Action    = New-ScheduledTaskAction -Execute "$strDest\LaptopCare.Agent.exe" -WorkingDirectory $strDest
    Trigger   = @($objTrigger, $objWatch)
    Principal = New-ScheduledTaskPrincipal -UserId $strUser -LogonType Interactive -RunLevel Limited
    # Priority 4 = muc thuong; mac dinh 7 la muc thap, app mo tu khay bi cham theo
    Settings  = New-ScheduledTaskSettingsSet -Priority 4 -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew
}
$null = Register-ScheduledTask @objParam -Force
$strOff = 'HKCU:\Software\LaptopCare.AgentOff' # dau "da tu thoat", cai lai la chay lai
if (Test-Path $strOff) { Remove-Item $strOff }
Start-ScheduledTask -TaskName $strTask
foreach ($strName in $arrOpen) { Start-Process "$strDest\$strName.exe" -WorkingDirectory $strDest } # dang mo thi mo lai
"Da cai vao $strDest"
exit 0
