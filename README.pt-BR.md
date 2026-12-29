[English](README.md) | **Português (Brasil)**

# LunaticMovset-tools

Ferramentas de apoio ao desenvolvimento do mod **LunaticMovset** para Terraria (tModLoader). O repositório reúne o compilador de shaders, o código-fonte dos shaders HLSL, utilitários para catalogar assets do jogo, scripts de recoloração de sprites e um backup de uma versão anterior de conteúdo do mod.

O código do mod em si não está neste repositório: os scripts esperam encontrá-lo em pastas irmãs (veja [Configuração](#configuração)).

## Funcionalidades

- **ShaderCompiler**: compila um efeito HLSL (`.fx`) para o bytecode `fx_2_0` (`.fxc`) que o tModLoader carrega, usando o `d3dcompiler_47.dll` que já acompanha o Windows (não exige DirectX SDK).
- **compile-shaders.ps1**: compila todos os `.fx` de `Shaders/` para `Assets/Effects/` do mod. Cada subpasta de `Shaders/` é tratada como outro mod e compilada para o `Assets/Effects/` correspondente.
- **Shaders** (HLSL): `CosmicRobe.fx` (manto do Lunatic Cultist como janela para um céu noturno, com brilho dourado nos detalhes), `GravitationalLens.fx` (filtro de tela que renderiza um buraco negro com sombra, disco de acreção e lente gravitacional), `SpellDistortion.fx`, e, em `Shaders/AstralFx/`, `CosmicSky.fx`, `Distortion.fx` e `Lens.fx`.
- **AssetCatalog/IdNames**: lê as constantes de IDs do `tModLoader.dll` (projéteis, NPCs, itens, tiles, paredes, armaduras, acessórios etc.) e imprime linhas `Tipo<TAB>Id<TAB>Nome`.
- **AssetCatalog/Catalog**: catalogador de PNGs com três comandos:
  - `scan`: identifica cada PNG, mede tamanho, quadros de animação e cor principal, gera `catalog.tsv` e folhas de contato (`sheet_<Pasta>.png`).
  - `apply`: renomeia os arquivos conforme `catalog.tsv`, registra os movimentos em `renames.tsv` e gera `CATALOG.md` com as descrições.
  - `vanilla`: indexa um dump da pasta `Images` do jogo sem renomear nada, gerando `CATALOG.md`, `catalog.tsv` e folhas de contato paginadas.
- **recolor-robe.ps1**: recolore o manto do cultista deslocando o matiz (apenas pixels na faixa azul do manto; máscara branca e detalhes dourados são preservados).
- **recolor-robe-gradient.ps1**: recolore o manto com mapa de gradiente de três cores (sombra, principal, destaque), com pontilhado opcional de uma quarta cor.
- **Backups**: cópia de uma versão anterior de conteúdo do mod (`Supernova_v1`, com código C# e um shader).
- **AssetCatalog/*.tsv**: dados gerados pelo catalogador (`catalog.tsv`, `descriptions.tsv`, `id-names.tsv`, `renames.tsv`).

## Stack

- C# / .NET 8 (`net8.0-windows`; `Catalog` usa System.Drawing e Windows Forms, `IdNames` usa `net8.0`)
- Mono.Cecil (referenciado a partir da instalação local do tModLoader)
- HLSL (efeitos `fx_2_0`)
- PowerShell

## Estrutura de pastas

```
.
├── AssetCatalog/
│   ├── Catalog/          # scan / apply / vanilla (Catalog.csproj)
│   ├── IdNames/          # extrai IDs do tModLoader.dll (IdNames.csproj)
│   └── *.tsv             # catálogo, descrições, IDs e renomeações
├── Backups/
│   └── Supernova_v1/     # código C# e shader da versão 1 do Supernova
├── ShaderCompiler/       # compilador .fx -> .fxc
├── Shaders/              # fontes HLSL (subpastas = outros mods)
│   └── AstralFx/
├── compile-shaders.ps1
├── recolor-robe.ps1
└── recolor-robe-gradient.ps1
```

## Pré-requisitos

- Windows (o compilador de shaders e o catalogador dependem de componentes do Windows)
- .NET SDK 8.0
- PowerShell
- tModLoader instalado (necessário para o `IdNames`, que lê o `tModLoader.dll` e o Mono.Cecil); defina a variável de ambiente `TMODLOADER_DIR` com a pasta dele antes de compilar o `IdNames`

## Instalação e build

```powershell
git clone https://github.com/DiasDoVini/LunaticMovset-tools.git
cd LunaticMovset-tools

dotnet build ShaderCompiler
dotnet build AssetCatalog/Catalog
dotnet build AssetCatalog/IdNames
```

## Uso

Compilar um shader isolado:

```powershell
dotnet run --project ShaderCompiler -- Shaders/CosmicRobe.fx saida/CosmicRobe.fxc
```

Se o segundo argumento for omitido, o `.fxc` é gravado ao lado do `.fx`.

Compilar todos os shaders do repositório:

```powershell
./compile-shaders.ps1
```

Gerar a lista de IDs vanilla (passe o caminho do `tModLoader.dll` ou defina `TMODLOADER_DIR`):

```powershell
dotnet run --project AssetCatalog/IdNames -- "<caminho>\tModLoader.dll" > AssetCatalog/id-names.tsv
```

Catalogar assets:

```powershell
dotnet run --project AssetCatalog/Catalog -- scan  <assetsRoot> AssetCatalog/id-names.tsv <outDir>
dotnet run --project AssetCatalog/Catalog -- apply <assetsRoot> <catalog.tsv> [descriptions.tsv] [--dry]
dotnet run --project AssetCatalog/Catalog -- vanilla <imagesRoot> AssetCatalog/id-names.tsv [Tipo,Tipo...]
```

Recolorir o manto (você deve fornecer a sua própria imagem de entrada, por exemplo o sprite do manto extraído da sua cópia do jogo; nenhuma arte do jogo acompanha este repositório):

```powershell
./recolor-robe.ps1 <source.png> <output.png> <hue> <saturationScale> <valueScale> [valueFloor]
./recolor-robe-gradient.ps1 -Source in.png -Output out.png -Shadow "r,g,b" -Main "r,g,b" -Highlight "r,g,b" [-Speckle "r,g,b" -SpeckleRate 37] [-Frames 16] [-Gamma "1.3"]
```

## Configuração

- `compile-shaders.ps1` assume que este repositório fica ao lado das pastas dos mods: os shaders de `Shaders/` vão para `..\LunaticMovset\Assets\Effects` e os de cada subpasta (por exemplo `AstralFx`) vão para `..\<Subpasta>\Assets\Effects`.
- `AssetCatalog/IdNames/IdNames.csproj` procura o `Mono.Cecil.dll` na instalação do tModLoader indicada pela variável de ambiente `TMODLOADER_DIR` (ou `-p:TModLoaderDir=<pasta>`); a compilação falha com mensagem clara se ela não estiver definida. O caminho do `tModLoader.dll` também pode ser passado como argumento.
- As ferramentas e scripts exibem mensagens em inglês; não há configuração de idioma (são ferramentas de linha de comando).
