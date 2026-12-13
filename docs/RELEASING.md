# Publicar o AudioDeck no GitHub (guia passo a passo)

Depois de configurado uma vez, publicar uma versão nova é um clique no site do GitHub — o GitHub
compila, testa, cria o instalador e publica. Não precisas do .NET instalado no PC para publicar. As cópias instaladas atualizam-se sozinhas.

## Atalho: `Publicar-Atualizacao.bat`

Duplo clique em **`Publicar-Atualizacao.bat`** (pasta principal do projeto) faz tudo o que está abaixo:
- na primeira vez: instala o Git (se faltar), pede nome/email, abre github.com/new e liga a pasta ao repositório;
- sempre: sugere a próxima versão, pede as novidades, faz commit + push, cria a tag `vX.Y.Z` e abre a
  página Actions, onde o GitHub compila e publica o instalador (~5 min).

Os passos manuais abaixo ficam como referência.

## Parte 1 — Configuração (uma única vez)

### 1. Instalar o Git
No PowerShell:
```
winget install --id Git.Git -e
```
Fecha e volta a abrir o PowerShell. Configura o teu nome (aparece nos commits):
```
git config --global user.name "O Teu Nome"
git config --global user.email "o-teu-email@exemplo.com"
```

### 2. Criar o repositório no GitHub
1. Entra em https://github.com/new
2. **Repository name:** `AudioDeck`
3. **Public** ou **Private** — ver a nota abaixo.
4. **Não** marques "Add a README", ".gitignore" nem "license" (o projeto já os tem).
5. Clica **Create repository**.

> **Público ou privado?** As atualizações automáticas leem os *Releases* do GitHub sem palavra-passe,
> por isso os Releases têm de estar num repositório **público**.
> - **Mais simples:** repositório público. O código fica visível (a licença em `LICENSE.md` proíbe cópia e redistribuição).
> - **Código privado:** cria dois repositórios — `AudioDeck` (privado, código) e `AudioDeck-releases`
>   (público, vazio). Depois faz o passo 5.

### 3. Enviar o projeto
Na pasta do projeto (onde está `AudioDeck.slnx`), substitui `O-TEU-UTILIZADOR`:
```
git init -b main
git add .
git commit -m "AudioDeck 0.2.0"
git remote add origin https://github.com/O-TEU-UTILIZADOR/AudioDeck.git
git push -u origin main
```
Na primeira vez abre-se uma janela para iniciares sessão no GitHub.

Em **GitHub → separador Actions** aparece o workflow **CI** a correr. Deve ficar verde ✅ (compila e
corre os testes num Windows do GitHub).

### 4. Permissões do workflow (só se a publicação falhar com "403")
GitHub → **Settings → Actions → General → Workflow permissions** → **Read and write permissions** → Save.

### 5. (Só para código privado) Repositório público de releases
1. Cria um token: https://github.com/settings/personal-access-tokens/new
   - **Repository access:** Only select repositories → `AudioDeck-releases`
   - **Permissions → Contents:** Read and write
2. No repositório **privado** `AudioDeck`: **Settings → Secrets and variables → Actions**
   - Separador **Secrets** → New: `RELEASES_TOKEN` = o token
   - Separador **Variables** → New: `RELEASES_REPO` = `O-TEU-UTILIZADOR/AudioDeck-releases`

## Parte 2 — Publicar uma versão (pelo site, sem comandos)

1. GitHub → separador **Actions** → à esquerda **Release** → botão **Run workflow**.
2. Em *Version to publish* escreve `0.2.0` → **Run workflow**.
3. Espera ~5 min até ficar verde ✅. Em **Releases** aparece "AudioDeck 0.2.0" com:

| Ficheiro | Para quê |
|---|---|
| `AudioDeckApp-win-Setup.exe` | **O que partilhas com as pessoas.** Instala sem pedir administrador e cria atalhos. |
| `AudioDeckApp-win-Portable.zip` | Versão portátil (sem atualizações automáticas). |
| `*.nupkg`, `releases.win.json` | Usados pelas atualizações automáticas. Não apagar. |

Link para partilhar (aponta sempre para a última versão):
`https://github.com/O-TEU-UTILIZADOR/AudioDeck/releases/latest`

(Alternativa por comandos: `git tag v0.2.0` e `git push origin v0.2.0`.)

## Parte 3 — Versões seguintes

1. Faz as alterações e envia-as:
   ```
   git add .
   git commit -m "Descrição da alteração"
   git push
   ```
   Espera que o **CI** fique verde em **Actions**.
2. (Opcional) Escreve as novidades em `docs/release-notes/v0.2.1.md` antes do passo 1.
3. **Actions → Release → Run workflow** → `0.2.1`.

Quem tem o AudioDeck instalado recebe a atualização em até ~6 h (ou ao clicar em
**Vista → Procurar agora**), descarregada em segundo plano; aplica-se ao reiniciar ou ao fechar a app.

**Regras das versões:** `MAIOR.MENOR.CORREÇÃO` (ex.: `0.2.1`), sempre maior que a anterior.
Uma versão com hífen (ex.: `0.3.0-beta.1`) é publicada como *pre-release* e **não** é enviada às
cópias instaladas estáveis.

**Se uma versão sair com um problema:** publica logo uma correção com número maior (`0.2.2`).
Não reutilizes nem apagues versões já publicadas.

## Avisos para quem instala

- **SmartScreen:** sem assinatura digital, o Windows mostra "O Windows protegeu o computador".
  O utilizador clica **Mais informações → Executar assim mesmo**. Para remover o aviso é preciso
  assinar o executável (certificado de assinatura de código ou Azure Trusted Signing) — recomendado
  antes de uma divulgação maior; a assinatura pode ser adicionada a este workflow mais tarde.
- **Antivírus:** instaladores novos e não assinados podem gerar falsos positivos raramente.

## Steam (mais tarde)
O build Steam não inclui o atualizador (a Steam trata das atualizações):
```
dotnet publish src/AudioDeck.App -c Release -r win-x64 --self-contained true -p:DistributionChannel=Steam -o artifacts/steam
```
