# Compiles every .fx in Shaders/ into the mod's Assets/Effects/ as .fxc. A subfolder of
# Shaders/ is another mod's shaders, compiled into that mod's Assets/Effects instead
# (Shaders/AstralFx/Lens.fx -> ../AstralFx/Assets/Effects/Lens.fxc).
$tools = $PSScriptRoot

function Compile-Folder([string]$source, [string]$effects) {
    New-Item -ItemType Directory -Force -Path $effects | Out-Null

    Get-ChildItem $source -Filter *.fx | ForEach-Object {
        $out = Join-Path $effects ($_.BaseName + ".fxc")
        dotnet run --project (Join-Path $tools "ShaderCompiler") -- $_.FullName $out
        if ($LASTEXITCODE -ne 0) { throw "Falha ao compilar $($_.Name)" }
    }
}

Compile-Folder (Join-Path $tools "Shaders") (Join-Path $tools "..\LunaticMovset\Assets\Effects")

Get-ChildItem (Join-Path $tools "Shaders") -Directory | ForEach-Object {
    Compile-Folder $_.FullName (Join-Path $tools "..\$($_.Name)\Assets\Effects")
}
