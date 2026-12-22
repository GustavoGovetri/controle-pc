# Gera de novo os programas em entrega\. Precisa do SDK do .NET 10 e do Android Studio, ou de um Java 21 em JAVA_HOME e do SDK do Android.
$ErrorActionPreference = 'Stop'
$entrega = Join-Path $PSScriptRoot 'entrega'
$projeto = Join-Path $PSScriptRoot 'servidor\Windows\ControlePC.csproj'
$linux = Join-Path $PSScriptRoot 'servidor\Linux'
if (-not $env:JAVA_HOME) { $env:JAVA_HOME = 'C:\Program Files\Android\Android Studio\jbr' }

function Exigir($oque) { if ($LASTEXITCODE) { throw "$oque falhou" } }

foreach ($alvo in @{ 'win-x64' = 'ControlePC.exe'; 'win-arm64' = 'ControlePC-ARM64.exe' }.GetEnumerator()) {
    $saida = Join-Path ([IO.Path]::GetTempPath()) "controlepc-$($alvo.Key)"
    dotnet publish $projeto -c Release -r $alvo.Key --self-contained true -o $saida
    Exigir "Servidor $($alvo.Key)"
    New-Item -ItemType Directory -Force $entrega | Out-Null
    Copy-Item "$saida\ControlePC.exe" (Join-Path $entrega $alvo.Value) -Force
}

foreach ($alvo in 'linux-x64', 'linux-arm64') {
    $saida = Join-Path ([IO.Path]::GetTempPath()) "controlepc-$alvo"
    dotnet publish (Join-Path $linux 'controle-pc.csproj') -c Release -r $alvo --self-contained true -o $saida
    Exigir "Servidor $alvo"
    $nome = if ($alvo -eq 'linux-x64') { 'ControlePC-Linux.tar.gz' } else { 'ControlePC-Linux-ARM64.tar.gz' }
    dotnet run (Join-Path $PSScriptRoot 'servidor\empacotar.cs') -- $saida $linux (Join-Path $entrega $nome)
    Exigir "Pacote $alvo"
}

Push-Location (Join-Path $PSScriptRoot 'android')
try {
    .\gradlew.bat assembleRelease
    Exigir 'App Android'
    # local.properties pode levar a pasta de build para outro lugar
    $build = 'app\build'
    if ((Test-Path local.properties) -and ((Get-Content local.properties -Raw) -match '(?m)^build\.dir=(.+?)\s*$')) {
        $build = Join-Path ($Matches[1] -replace '\\(.)', '$1') 'app'
    }
    $apk = Get-Item (Join-Path $build 'outputs\apk\release\app-release.apk')
    Copy-Item $apk.FullName (Join-Path $entrega 'ControlePC.apk') -Force
}
finally { Pop-Location }

Get-ChildItem $entrega | Select-Object Name, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } }, LastWriteTime
