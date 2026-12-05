$ErrorActionPreference = 'Stop'

$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$wpf = Join-Path $framework 'WPF'
$sources = (Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File).FullName
$output = Join-Path (Split-Path -Parent $PSScriptRoot) 'SnowflakePet.exe'
$scratch = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $scratch

function Build-Pet([string] $destination, [string[]] $extraOptions) {
    $references = @('WindowsBase.dll', 'PresentationCore.dll', 'PresentationFramework.dll') |
        ForEach-Object { '/reference:' + (Join-Path $wpf $_) }
    $references += '/reference:' + (Join-Path $framework 'System.Xaml.dll')
    $references += '/reference:' + (Join-Path $framework 'System.Net.Http.dll')
    $references += '/reference:' + (Join-Path $framework 'System.Runtime.Serialization.dll')
    & $compiler /nologo /target:winexe /optimize+ /codepage:65001 @references @extraOptions "/out:$destination" @sources
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed (exit $LASTEXITCODE)." }
}

try {
    $bootstrap = Join-Path $scratch 'draw-icon.exe'
    $png = Join-Path $scratch 'icon.png'
    $ico = Join-Path $scratch 'pet.ico'
    Build-Pet $bootstrap
    $renderer = Start-Process -FilePath $bootstrap -ArgumentList @('--icon', ('"' + $png + '"')) -Wait -PassThru
    if ($renderer.ExitCode -ne 0) { throw 'The icon could not be rendered.' }

    $imageBytes = [IO.File]::ReadAllBytes($png)
    $writer = [IO.BinaryWriter]::new([IO.File]::Create($ico))
    try {
        $writer.Write([uint16] 0)
        $writer.Write([uint16] 1)
        $writer.Write([uint16] 1)
        $writer.Write([uint32] 0) # Width and height of 256 are encoded as zero.
        $writer.Write([uint16] 1)
        $writer.Write([uint16] 32)
        $writer.Write([uint32] $imageBytes.Length)
        $writer.Write([uint32] 22)
        $writer.Write($imageBytes)
    }
    finally { $writer.Dispose() }

    Build-Pet $output @("/win32icon:$ico")
    Get-Item -LiteralPath $output
}
finally {
    Get-ChildItem -LiteralPath $scratch -File | Remove-Item
    Remove-Item -LiteralPath $scratch
}
