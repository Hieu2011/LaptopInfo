# Build giao dien + host + agent roi cai de ban dang dung. Author: Nguyen Trung Hieu
# Dung: powershell -ExecutionPolicy Bypass -File app\update.ps1
# App van mo duoc luc build; build loi thi dung, ban dang dung giu nguyen
$ErrorActionPreference = 'Stop'

function Invoke-Step([string]$strName, [scriptblock]$objRun) {
    "== $strName"
    & $objRun
    if ($LASTEXITCODE -ne 0) { "LOI o buoc: $strName. Chua cai gi, ban dang dung giu nguyen"; exit 1 }
}

# Giao dien truoc: host chep web\dist vao wwwroot
Invoke-Step 'Build giao dien' { npm.cmd --prefix "$PSScriptRoot\web" run build }
Invoke-Step 'Build cua so app' { dotnet build "$PSScriptRoot\host" -c Release -v q --nologo }
Invoke-Step 'Build cua so ban nhe' { dotnet build "$PSScriptRoot\lite" -c Release -v q --nologo }
Invoke-Step 'Build phan chay nen' { dotnet build "$PSScriptRoot\agent" -c Release -v q --nologo }

'== Cai'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\install.ps1"
exit $LASTEXITCODE
