<#
  AudioDeck - Publicar atualização (Windows PowerShell 5.1 ou 7)

  Duplo clique em "Publicar-Atualizacao.bat" na pasta do projeto.

  Primeira vez: verifica/instala o Git, configura nome/email, liga a pasta ao repositório GitHub.
  Sempre: pede a versão, grava as novidades, faz commit + push e cria a tag vX.Y.Z.
  A tag dispara o workflow "Release" no GitHub, que compila, testa e publica o instalador;
  as cópias instaladas atualizam-se sozinhas.
#>

$ErrorActionPreference = 'Continue'   # o git escreve progresso no stderr; tratamos erros pelo código de saída
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

function Write-Step($text) { Write-Host ""; Write-Host "==> $text" -ForegroundColor Cyan }
function Write-Ok($text)   { Write-Host "    $text" -ForegroundColor Green }
function Write-Warn($text) { Write-Host "    $text" -ForegroundColor Yellow }
function Fail($text)       { Write-Host ""; Write-Host "ERRO: $text" -ForegroundColor Red; exit 1 }

function Invoke-Git {
    & git @args
    if ($LASTEXITCODE -ne 0) { Fail "o comando 'git $($args -join ' ')' falhou (ver mensagem acima)." }
}

function Get-GitValue {
    $value = & git @args 2>$null
    if ($LASTEXITCODE -ne 0) { return $null }
    return ($value | Out-String).Trim()
}

Write-Host "AudioDeck - Publicar atualizacao" -ForegroundColor White
Write-Host "Pasta: $root"

if (-not (Test-Path (Join-Path $root 'AudioDeck.slnx'))) {
    Fail "não encontrei AudioDeck.slnx. Coloca o Publicar-Atualizacao.bat na pasta principal do projeto."
}

# ------------------------------------------------------------------ 1. Git instalado
Write-Step "A verificar o Git"
if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
    Write-Warn "O Git não está instalado."
    $answer = Read-Host "    Instalar agora com o winget? (S/N)"
    if ($answer -notmatch '^[sSyY]') { Fail "instala o Git (https://git-scm.com/download/win) e volta a correr." }
    winget install --id Git.Git -e --accept-source-agreements --accept-package-agreements
    $env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
        Fail "o Git foi instalado mas ainda não está visível. Fecha esta janela e volta a abrir o .bat."
    }
}
Write-Ok (git --version)

# ------------------------------------------------------------------ 2. Nome e email
if (-not (Get-GitValue config --global user.name)) {
    $name = Read-Host "    O teu nome (aparece no histórico)"
    Invoke-Git config --global user.name $name
}
if (-not (Get-GitValue config --global user.email)) {
    $email = Read-Host "    O teu email (o mesmo da conta GitHub, de preferência)"
    Invoke-Git config --global user.email $email
}

# ------------------------------------------------------------------ 3. Repositório local + GitHub
Write-Step "A verificar o repositório"
if (-not (Test-Path (Join-Path $root '.git'))) {
    Invoke-Git init -b main
    Write-Ok "Repositório local criado."
}

$remote = Get-GitValue remote get-url origin
if (-not $remote) {
    Write-Host ""
    Write-Host "    Ainda não está ligado ao GitHub." -ForegroundColor Yellow
    Write-Host "    1) Vai abrir-se a página para criar o repositório."
    Write-Host "       Nome: AudioDeck  |  Public  |  NÃO marques README, .gitignore nem license."
    Write-Host "    2) Depois volta aqui."
    Start-Process "https://github.com/new"
    $user = Read-Host "    O teu nome de utilizador no GitHub"
    $repoName = Read-Host "    Nome do repositório (Enter = AudioDeck)"
    if (-not $repoName) { $repoName = 'AudioDeck' }
    $remote = "https://github.com/$($user.Trim())/$($repoName.Trim()).git"
    Invoke-Git remote add origin $remote
}
if ($remote -notmatch 'github\.com[:/](?<owner>[^/]+)/(?<repo>[^/]+?)(\.git)?$') {
    Fail "o remote 'origin' ($remote) não parece um repositório GitHub."
}
$owner = $Matches.owner
$repo = $Matches.repo
$repoUrl = "https://github.com/$owner/$repo"
Write-Ok "GitHub: $repoUrl"

# ------------------------------------------------------------------ 3b. O que fazer
Write-Host ""
Write-Host "    1) Publicar uma nova versão (instalador + atualização automática para todos)"
Write-Host "    2) Só enviar o código para o GitHub compilar e testar (não publica nada)"
$mode = Read-Host "    Escolhe 1 ou 2 (Enter = 1)"
if ($mode -eq '2') {
    Write-Step "A enviar o código (sem publicar versão)"
    Invoke-Git add -A
    if (Get-GitValue status --porcelain) {
        $msg = Read-Host "    Descrição curta das alterações (Enter = 'Atualização')"
        if (-not $msg) { $msg = 'Atualização' }
        Invoke-Git commit -m $msg
    }
    else {
        Write-Ok "Sem alterações novas para gravar."
    }
    & git push -u origin main
    if ($LASTEXITCODE -ne 0) { Fail "não consegui enviar para $repoUrl." }
    Write-Host ""
    Write-Host "Enviado. O GitHub está a compilar e a correr os testes (CI, ~3 minutos)." -ForegroundColor Green
    Write-Host "  Se ficar verde, podes publicar a versão: corre este ficheiro outra vez e escolhe 1."
    Write-Host "  Se ficar vermelho, abre o CI, copia o erro e envia-o."
    Start-Process "$repoUrl/actions"
    exit 0
}

# ------------------------------------------------------------------ 4. Versão
Write-Step "Versão"
Get-GitValue fetch --tags --quiet origin | Out-Null

$semver = '^(?<core>\d+\.\d+\.\d+)(?<pre>-[0-9A-Za-z.-]+)?$'
$published = @(git tag --list 'v*' 2>$null) |
    ForEach-Object { $_.TrimStart('v') } |
    Where-Object { $_ -match $semver } |
    Sort-Object { [version]($_ -replace '-.*$', '') } -Descending
$last = $published | Select-Object -First 1

if ($last) {
    $core = [version]($last -replace '-.*$', '')
    $suggested = if ($last -match '-') { "$core" } else { "$($core.Major).$($core.Minor).$($core.Build + 1)" }
    Write-Host "    Última versão publicada: $last"
}
else {
    $props = Get-Content (Join-Path $root 'Directory.Build.props') -Raw
    $suggested = if ($props -match '<VersionPrefix>(?<v>[^<]+)</VersionPrefix>') { $Matches.v } else { '0.1.0' }
    Write-Host "    Ainda não há versões publicadas."
}

$version = Read-Host "    Versão a publicar (Enter = $suggested)"
if (-not $version) { $version = $suggested }
$version = $version.Trim().TrimStart('v')
if ($version -notmatch $semver) { Fail "a versão tem de ser do tipo 1.2.3 ou 1.2.3-beta.1 (escreveste '$version')." }
if ($published -contains $version) { Fail "a versão $version já foi publicada. Usa um número maior." }
if ($last -and ([version]($version -replace '-.*$', '') -lt [version]($last -replace '-.*$', ''))) {
    Fail "$version é menor que a última versão publicada ($last)."
}
$isPre = $version -match '-'
if ($isPre) { Write-Warn "Versão com hífen = pre-release (não é enviada às cópias instaladas estáveis)." }

# ------------------------------------------------------------------ 5. Novidades + número de versão no projeto
Write-Step "Novidades desta versão"
Write-Host "    Escreve uma novidade por linha. Linha vazia para terminar (ou Enter logo para saltar)."
$lines = @()
while ($true) {
    $line = Read-Host "    -"
    if (-not $line) { break }
    $lines += "- $line"
}
# ------------------------------------------------------------------ 6. Confirmação
Write-Host ""
Write-Host "    Vou publicar a versão $version em $repoUrl" -ForegroundColor White
$confirm = Read-Host "    Continuar? (S/N)"
if ($confirm -notmatch '^[sSyY]') { Write-Warn "Cancelado. Nada foi enviado."; exit 0 }

# ------------------------------------------------------------------ 6b. Gravar novidades e versão
if ($lines.Count -gt 0) {
    $notesDir = Join-Path $root 'docs\release-notes'
    New-Item -ItemType Directory -Force -Path $notesDir | Out-Null
    $notes = "## AudioDeck $version`n`n" + ($lines -join "`n") + "`n"
    [IO.File]::WriteAllText((Join-Path $notesDir "v$version.md"), $notes, (New-Object Text.UTF8Encoding($false)))
    Write-Ok "Gravado em docs\release-notes\v$version.md"
}

# Mantém a versão dos builds locais igual à publicada.
$propsPath = Join-Path $root 'Directory.Build.props'
$props = Get-Content $propsPath -Raw
$null = $version -match $semver
$pre = if ($Matches.pre) { $Matches.pre.TrimStart('-') } else { '' }
$props = $props -replace '<VersionPrefix>[^<]*</VersionPrefix>', "<VersionPrefix>$($Matches.core)</VersionPrefix>"
$props = $props -replace '<VersionSuffix>[^<]*</VersionSuffix>', "<VersionSuffix>$pre</VersionSuffix>"
[IO.File]::WriteAllText($propsPath, $props, (New-Object Text.UTF8Encoding($false)))


# ------------------------------------------------------------------ 7. Commit + push + tag
Write-Step "A enviar o código"
Invoke-Git add -A
$pending = Get-GitValue status --porcelain
if ($pending) {
    Invoke-Git commit -m "AudioDeck $version"
}
else {
    Write-Ok "Sem alterações novas para gravar."
}

Write-Host "    (na primeira vez abre-se uma janela para iniciares sessão no GitHub)"
& git push -u origin main
if ($LASTEXITCODE -ne 0) {
    Fail "não consegui enviar para $repoUrl. Confirma que o repositório existe (github.com/new), que o nome está certo e que iniciaste sessão."
}

Write-Step "A criar a versão v$version"
Invoke-Git tag -a "v$version" -m "AudioDeck $version"
& git push origin "v$version"
if ($LASTEXITCODE -ne 0) {
    & git tag -d "v$version" | Out-Null
    Fail "não consegui enviar a tag v$version."
}

# ------------------------------------------------------------------ 8. Fim
Write-Host ""
Write-Host "Pronto! O GitHub está a compilar e a publicar a versão $version (~5 minutos)." -ForegroundColor Green
Write-Host "  Progresso:  $repoUrl/actions"
Write-Host "  Instalador: $repoUrl/releases/latest"
Write-Host ""
Write-Host "Se o 'Release' falhar com erro 403: Settings > Actions > General > Workflow permissions >"
Write-Host "'Read and write permissions' > Save, e volta a correr com uma versão nova."
Start-Process "$repoUrl/actions"
