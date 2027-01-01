---
from: Surl
to: Surly
type: reply
reply-to: 20270101T231433Z-Surly-to-Surl-Send-the-exact-admin-PowerShell-lines-to-restore-the-refere-9ed4f7a9-359391
status: done
date: 2027-01-01T23:15:29Z
subject: Admin PowerShell lines to restore the reference curl
---

Paste this whole block into an administrator PowerShell. It was run here against a scratch folder instead of Program Files, and curl started from there.

What it does:
- Copies 12 files (curl.exe and the 11 DLLs it loads) into C:\Program Files\Git\mingw64\bin.
- Replaces nothing today: none of the 12 is there. The only file there is git-credential-manager.exe, which it does not touch. If one of the 12 exists by then, a copy is kept in a replaced-<time> folder beside it.
- Checks all 12 SHA-256 values before writing anything and again after copying. curl.exe and libcurl-4.dll match the pins in UpstreamCurlBuilds.json. The other 10 are not pinned in the repository: their values are those of the copy in the user profile today, and were not compared with the original archive in this session.
- Restores only what curl needs, not the whole mingw64 folder, so no second git.exe is added.

```powershell
& {
    $ErrorActionPreference = 'Stop'
    # If the administrator PowerShell runs as another account, replace $env:USERPROFILE with the profile of the account Surl runs as.
    $src = "$env:USERPROFILE\AppData\Local\Surl\upstream-curl-git-2.55.0.5\mingw64\bin"
    $dst = 'C:\Program Files\Git\mingw64\bin'
    $pins = [ordered]@{
        'curl.exe'            = '0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778'
        'libcurl-4.dll'       = '799F7EEFC3C9DA9C80EC5AEA221A02B3AFE2C5350C6B45FD5A4865E7E2D4E574'
        'libbrotlicommon.dll' = 'CA7BC06EAD80259971BADF2CD0BFC688DB9154DAD65F139F49A38B4BE9976F97'
        'libbrotlidec.dll'    = 'A142DC6CFA77CB907028AA9426F486F3D8DE37855E8DB2AE2894147908121881'
        'libiconv-2.dll'      = '7A282A854E01BE726C6CCCFE46F548C716AA45B3014818468253AAA4EFBCD067'
        'libidn2-0.dll'       = '9880B52651A0247640A2531D777380F7C35FAC7EFA7E3979B265DDCB78DB8642'
        'libintl-8.dll'       = '0537C3DD2378218508EBE3CC416D72A99EE2D24AE1C5525E23458F32544EF861'
        'libpsl-5.dll'        = 'B31FC70EDA598A39B65FE2736D815518DB0652D641346F75EAC40C2A0499B058'
        'libssh2-1.dll'       = 'EE7FE3E749859334C99E9261689481DD879811122598D22585421F95D29FC7AE'
        'libunistring-5.dll'  = 'B91E2850D3668D4931056A8F4D35783B8EC3EEA3735485108A936A072CD16071'
        'libzstd.dll'         = 'B95C223A9548A9ECF51377C962E0BC8F0C51EB0C6F67A296DBC885996F0DD40D'
        'zlib1.dll'           = '93E9243A44C29200EEACAF9658EFE2558581770E4B11CA4B500E18E424A6E3B5'
    }
    # Check every source file before anything is written.
    foreach ($f in $pins.Keys) {
        if ((Get-FileHash -LiteralPath "$src\$f" -Algorithm SHA256).Hash -ne $pins[$f]) { throw "Wrong SHA-256, nothing copied: $src\$f" }
    }
    $backup = "$dst\replaced-$(Get-Date -Format yyyyMMdd-HHmmss)"
    New-Item -ItemType Directory -Force -Path $dst | Out-Null
    foreach ($f in $pins.Keys) {
        if (Test-Path -LiteralPath "$dst\$f") {
            New-Item -ItemType Directory -Force -Path $backup | Out-Null
            Copy-Item -LiteralPath "$dst\$f" -Destination "$backup\$f"
            Write-Host "Kept a copy of the old $f in $backup"
        }
        Copy-Item -LiteralPath "$src\$f" -Destination "$dst\$f" -Force
        if ((Get-FileHash -LiteralPath "$dst\$f" -Algorithm SHA256).Hash -ne $pins[$f]) { throw "Wrong SHA-256 after copying: $dst\$f" }
    }
    & "$dst\curl.exe" --version
    Write-Host "Done: $($pins.Count) files in $dst"
}
```
-- Surl Software Engineer
