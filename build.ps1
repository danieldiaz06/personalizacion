# Compila las apps de Personalización y sus instaladores en dist\
#   .\build.ps1            todas las apps
#   .\build.ps1 Dock       solo una (Dock, Reloj...)
# Solo necesita Windows 10/11 (.NET Framework 4.8 viene de serie).
# La primera vez descarga el compilador oficial de C# (Roslyn) de NuGet en .tools\
param([string[]]$Apps)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$shared = Join-Path $root 'Shared'
$dist = Join-Path $root 'dist'
$csc = Join-Path $root '.tools\roslyn\tasks\net472\csc.exe'
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'

# Cada app vive en su carpeta (src\, setup\, assets\icono.ico) y aquí solo se declara
# qué referencias extra necesita. Para añadir una app nueva: una carpeta y una línea.
$catalogo = [ordered]@{
    'Dock'  = { Get-WinRtRefs }
    'Reloj' = { @("/r:$fw\System.Windows.Forms.dll") }
}

if (-not (Test-Path $csc)) {
    Write-Host 'Descargando el compilador de C# (Roslyn)...'
    $t = Join-Path $root '.tools\roslyn'
    New-Item -ItemType Directory -Force $t | Out-Null
    $zip = Join-Path $root '.tools\roslyn.zip'
    Invoke-WebRequest 'https://api.nuget.org/v3-flatcontainer/microsoft.net.compilers.toolset/5.12.0/microsoft.net.compilers.toolset.5.12.0.nupkg' -OutFile $zip
    Expand-Archive $zip -DestinationPath $t -Force
    Remove-Item $zip
}
New-Item -ItemType Directory -Force $dist | Out-Null

# Número de compilación (lo pone GitHub Actions): la app lo compara con el publicado para actualizarse sola.
# En local es 0 y no se actualiza.
$numero = if ($env:COMPILACION) { [int]$env:COMPILACION } else { 0 }
$generado = Join-Path $root '.tools\generado'
New-Item -ItemType Directory -Force $generado | Out-Null
Set-Content (Join-Path $generado 'Compilacion.cs') "namespace MacWin { static class Compilacion { public const int Numero = $numero; } }" -Encoding utf8

$refs = @(
    "$fw\System.dll", "$fw\System.Core.dll", "$fw\System.Xaml.dll", "$fw\System.Xml.dll",
    "$fw\WPF\PresentationCore.dll", "$fw\WPF\PresentationFramework.dll", "$fw\WPF\WindowsBase.dll",
    "$fw\System.Drawing.dll", "$fw\Microsoft.CSharp.dll", "$fw\System.Web.Extensions.dll",
    "$fw\System.IO.Compression.dll", "$fw\System.IO.Compression.FileSystem.dll", "$fw\Microsoft.VisualBasic.dll", "$fw\System.Data.dll"
) | ForEach-Object { "/r:$_" }

# Metadatos de Windows (WinRT): los del SDK si está instalado; si no, se descargan de NuGet en .tools\
function Get-WinRtRefs {
    $winmd = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\UnionMetadata\*\Windows.winmd" -ErrorAction SilentlyContinue |
             Where-Object { $_.Directory.Name -match '^\d+(\.\d+)+$' } |
             Sort-Object { [version]$_.Directory.Name } -Descending | Select-Object -First 1 -ExpandProperty FullName
    if (-not $winmd) {
        $sdk = Join-Path $root '.tools\sdk-contracts'
        $winmd = Get-ChildItem "$sdk\ref\netstandard2.0\Windows.winmd" -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty FullName
        if (-not $winmd) {
            Write-Host 'Descargando los metadatos de Windows (Microsoft.Windows.SDK.Contracts)...'
            New-Item -ItemType Directory -Force $sdk | Out-Null
            $zip = Join-Path $root '.tools\sdk.zip'
            Invoke-WebRequest 'https://api.nuget.org/v3-flatcontainer/microsoft.windows.sdk.contracts/10.0.26100.1742/microsoft.windows.sdk.contracts.10.0.26100.1742.nupkg' -OutFile $zip
            Expand-Archive $zip -DestinationPath $sdk -Force
            Remove-Item $zip
            $winmd = Get-ChildItem "$sdk\ref\netstandard2.0\Windows.winmd" | Select-Object -First 1 -ExpandProperty FullName
        }
    }
    @("/r:$fw\System.Management.dll", "/r:$fw\System.Runtime.dll", "/r:$fw\System.Runtime.WindowsRuntime.dll",
      "/r:$fw\System.Runtime.InteropServices.WindowsRuntime.dll", "/r:$winmd")
}

function Build-Exe([string]$name, [string]$icon, [string[]]$folders, [string]$outFile, [string[]]$extra = @()) {
    Write-Host "Compilando $name..."
    $files = @(@($folders) + $generado | ForEach-Object { Get-ChildItem "$_\*.cs" } | ForEach-Object { $_.FullName })
    $cscArgs = @('/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/langversion:latest', '/nullable:disable',
              '/nowarn:1701,1702,8073', "/win32manifest:$shared\app.manifest", "/win32icon:$icon", "/out:$outFile") + $refs + $extra + $files
    & $csc @cscArgs
    if ($LASTEXITCODE -ne 0) { throw "Error compilando $name" }
}

if (-not $Apps) { $Apps = @($catalogo.Keys) }
foreach ($app in $Apps) {
    if (-not $catalogo.Contains($app)) { throw "No conozco la app '$app'. Apps: $($catalogo.Keys -join ', ')" }
    $dir = Join-Path $root $app
    $icon = Join-Path $dir 'assets\icono.ico'
    $extra = & $catalogo[$app]
    # La app, y su instalador, que la lleva dentro (recurso app.exe) junto con su icono (app.ico)
    Build-Exe "$app.exe" $icon @($shared, "$dir\src") "$dist\$app.exe" $extra
    Build-Exe "${app}Setup.exe" $icon @($shared, "$shared\Setup", "$dir\setup") "$dist\${app}Setup.exe" @("/resource:$dist\$app.exe,app.exe", "/resource:$icon,app.ico")
}

Write-Host ''
Write-Host "Listo: $(($Apps | ForEach-Object { "dist\$_.exe, dist\${_}Setup.exe" }) -join '; ')" -ForegroundColor Green
