[CmdletBinding()]
param(
  [string]$Version = '1.6.0-preview.17',
  [string]$FileVersion = '1.6.0.0',
  [Parameter(Mandatory = $true)][string]$DotnetPath,
  [Parameter(Mandatory = $true)][string]$InnoCompilerPath
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$release = Join-Path $repo ('artifacts/public-release/' + $Version)
$stage = Join-Path $release ('payload-' + [guid]::NewGuid().ToString('N'))
$base = 'GlassDesk-' + $Version + '-win-x64'
New-Item -ItemType Directory -Path $stage -Force | Out-Null

& $DotnetPath publish (Join-Path $repo 'src/GlassDesk.App/GlassDesk.App.csproj') `
  -c Release -r win-x64 --self-contained true --no-restore -m:1 `
  -p:UseSharedCompilation=false -p:IncludeSourceRevisionInInformationalVersion=false `
  "-p:Version=$Version" "-p:FileVersion=$FileVersion" `
  "-p:InformationalVersion=$Version" -o $stage
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }

$documents = @{
  'LICENSE' = 'LICENSE.txt'
  'NOTICE' = 'NOTICE.txt'
  'packaging/USER-GUIDE.md' = 'README.md'
  'LOCAL-MODIFICATIONS.md' = 'LOCAL-MODIFICATIONS.md'
  'SOURCE-PROVENANCE.json' = 'SOURCE-PROVENANCE.json'
  'docs/LICENSING.md' = 'LICENSING.md'
  'docs/INSTALLATION.md' = 'INSTALLATION.md'
  'packaging/INSTALLER-NOTICE.txt' = 'INSTALLER-NOTICE.txt'
  "packaging/RELEASE-NOTES-$Version.md" = 'RELEASE-NOTES.md'
}
foreach ($entry in $documents.GetEnumerator()) {
  Copy-Item -LiteralPath (Join-Path $repo $entry.Key) `
    -Destination (Join-Path $stage $entry.Value)
}
Copy-Item -LiteralPath (Join-Path $repo 'docs/third-party') `
  -Destination (Join-Path $stage 'third-party') -Recurse
Copy-Item -LiteralPath (Join-Path $repo 'docs/licensing') `
  -Destination (Join-Path $stage 'licensing') -Recurse

# ---- 通知组件 MSIX：有 Windows SDK 工具时生成并随包分发 ----
# makeappx/signtool 优先取环境变量指定的路径（便于非管理员环境复用
# Microsoft.Windows.SDK.BuildTools 中的工具），否则在 Windows Kits 中查找。
$notificationComponentIncluded = $false
$makeappx = if ($env:GLASSDESK_MAKEAPPX) {
  Get-Item -LiteralPath $env:GLASSDESK_MAKEAPPX -ErrorAction SilentlyContinue
} else {
  Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\bin' `
    -Recurse -Filter makeappx.exe -ErrorAction SilentlyContinue |
    Sort-Object FullName -Descending | Select-Object -First 1
}
$signtool = if ($env:GLASSDESK_SIGNTOOL) {
  Get-Item -LiteralPath $env:GLASSDESK_SIGNTOOL -ErrorAction SilentlyContinue
} else {
  Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\bin' `
    -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue |
    Sort-Object FullName -Descending | Select-Object -First 1
}
$certPath = Join-Path $repo 'packaging\GlassDesk.Notification.Test.pfx'
$cerPath = Join-Path $stage 'GlassDesk.Notification.Test.cer'
if ($makeappx) {
  $identityDir = Join-Path $repo 'packaging\notification_identity'
  $msixPath = Join-Path $stage 'GlassDesk.Identity.msix'
  # /nv：身份包使用外部内容（Executable 由安装目录提供），
  # 跳过“manifest 引用的文件须在包内”的校验。
  & $makeappx.FullName pack /d $identityDir /p $msixPath /o /nv 2>&1 | Out-Null
  if ($LASTEXITCODE -eq 0 -and (Test-Path $msixPath)) {
    # 签名：有 pfx 用 pfx，没有则生成自签名证书
    $signed = $false
    if (Test-Path $certPath) {
      $certPwd = $env:GLASSDESK_CERT_PASSWORD
      $pwdArgs = if ($certPwd) { @('/p', $certPwd) } else { @() }
      if ($signtool) {
        # 用 try/catch 包裹：signtool 把错误写到 stderr，在
        # ErrorActionPreference=Stop 下会抛 NativeCommandError；
        # 失败时应回退到自签名证书，而不是中止整个打包。
        try {
          & $signtool.FullName sign /fd SHA256 /f $certPath @pwdArgs $msixPath 2>&1 | Out-Null
          $signed = ($LASTEXITCODE -eq 0)
        } catch { $signed = $false }
      }
    }
    if (-not $signed) {
      # 在内存中生成自签名代码签名证书并导出 PFX 与 cer，
      # 不写入用户证书存储（受限环境无法写入证书存储）。
      try {
        $rsa = [System.Security.Cryptography.RSA]::Create(2048)
        $request = New-Object System.Security.Cryptography.X509Certificates.CertificateRequest(
          'CN=GlassDesk Preview', $rsa,
          [System.Security.Cryptography.HashAlgorithmName]::SHA256,
          [System.Security.Cryptography.RSASignaturePadding]::Pkcs1)
        $eku = New-Object System.Security.Cryptography.OidCollection
        [void]$eku.Add((New-Object System.Security.Cryptography.Oid('1.3.6.1.5.5.7.3.3')))
        $request.CertificateExtensions.Add(
          (New-Object System.Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension($eku, $false)))
        $request.CertificateExtensions.Add(
          (New-Object System.Security.Cryptography.X509Certificates.X509BasicConstraintsExtension($false, $false, 0, $false)))
        $cert = $request.CreateSelfSigned(
          [DateTimeOffset]::UtcNow.AddDays(-1), [DateTimeOffset]::UtcNow.AddYears(5))
        [System.IO.File]::WriteAllBytes($certPath, $cert.Export(
          [System.Security.Cryptography.X509Certificates.X509ContentType]::Pfx, 'glassdesk'))
        [System.IO.File]::WriteAllBytes($cerPath, $cert.Export(
          [System.Security.Cryptography.X509Certificates.X509ContentType]::Cert))
        if ($signtool) {
          & $signtool.FullName sign /fd SHA256 /f $certPath /p glassdesk $msixPath 2>&1 | Out-Null
          $signed = ($LASTEXITCODE -eq 0)
        }
      } catch { }
    }
    $notificationComponentIncluded = $true
    Copy-Item -LiteralPath (Join-Path $repo 'packaging\INSTALL-NOTIFICATIONS.md') `
      -Destination (Join-Path $stage 'INSTALL-NOTIFICATIONS.md') -Force
    Write-Host "通知组件 MSIX 已生成：$msixPath（签名：$signed）"
  } else {
    Write-Warning 'makeappx 执行失败，通知组件未包含在发布产物中。'
  }
} else {
  Write-Warning '未找到 makeappx.exe（Windows SDK），通知组件 MSIX 未生成。安装包将不包含通知组件。'
}

# Only a fresh publish is packaged; private preview components are never copied.
$forbidden = Get-ChildItem -LiteralPath $stage -Recurse -Force | Where-Object {
  $_.Name -eq 'Data' -or $_.Name -match '\.(pfx|p12|lease)$'
}
if ($forbidden) { throw 'Private data or preview components in payload.' }
$info = [Diagnostics.FileVersionInfo]::GetVersionInfo(
  (Join-Path $stage 'GlassDesk.exe'))
if ($info.FileVersion -ne $FileVersion -or $info.ProductVersion -ne $Version) {
  throw 'Executable version mismatch.'
}

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = Join-Path $release ($base + '-portable.zip')
$stream = [IO.File]::Open($zip, [IO.FileMode]::CreateNew)
$archive = [IO.Compression.ZipArchive]::new(
  $stream, [IO.Compression.ZipArchiveMode]::Create)
try {
  foreach ($file in Get-ChildItem -LiteralPath $stage -Recurse -File) {
    $name = $file.FullName.Substring($stage.Length + 1).Replace('\', '/')
    [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
      $archive, $file.FullName, $name,
      [IO.Compression.CompressionLevel]::Optimal) | Out-Null
  }
}
finally { $archive.Dispose(); $stream.Dispose() }

$previousStage = $env:GLASSDESK_PACKAGE_STAGE
try {
  $env:GLASSDESK_PACKAGE_STAGE = $stage
  & $InnoCompilerPath /Q '/DAppIdValue=GlassDesk.Independent' `
    "/DProductVersion=$Version" "/DFileVersion=$FileVersion" `
    "/DPackageBaseName=$base" ("/O" + $release) `
    (Join-Path $repo 'packaging/GlassDesk.iss')
  if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
}
finally { $env:GLASSDESK_PACKAGE_STAGE = $previousStage }

$setup = Join-Path $release ($base + '-Setup.exe')
$hashes = foreach ($file in @($zip, $setup)) {
  $hash = Get-FileHash -LiteralPath $file -Algorithm SHA256
  $hash.Hash.ToLowerInvariant() + '  ' + [IO.Path]::GetFileName($file)
}
$hashes | Set-Content -LiteralPath (Join-Path $release 'SHA256SUMS.txt') `
  -Encoding ascii
@{
  version = $Version
  fileVersion = $FileVersion
  appId = 'GlassDesk.Independent'
  payload = $stage
  notificationComponentIncluded = $notificationComponentIncluded
  personalDataIncluded = $false
} | ConvertTo-Json | Set-Content (Join-Path $release 'local-build.json')
Write-Output $release
