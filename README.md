# AudioDeck

Uma mesa de mistura de áudio por aplicação para Windows 10 e 11, feita para gamers e streamers. Controla o volume do jogo, do Discord, do Spotify, do browser e de outras aplicações, cada um no seu canal. Foi pensada para ficar aberta num segundo monitor.

> **Estado:** versão `0.3.0` — Fases 1–4 implementadas (Fases 1–2 validadas em Windows 11; 3–4 por validar). Vê [PROGRESS.md](PROGRESS.md) para saber o que está validado e o que ainda precisa de ser testado num PC Windows.

## Descarregar

Instalador: página **Releases** do repositório → `AudioDeckApp-win-Setup.exe` (instruções em [docs/INSTALL.md](docs/INSTALL.md)).
Atualiza-se sozinho a partir dos Releases do GitHub. Para publicar versões: duplo clique em `Publicar-Atualizacao.bat` (detalhes em [docs/RELEASING.md](docs/RELEASING.md)).

## O que funciona nesta versão

- Deteção automática das aplicações com sessões de áudio no dispositivo de saída predefinido.
- Um canal por aplicação. Várias sessões e processos da mesma aplicação (por exemplo, Chrome ou Steam com o `steamwebhelper`) ficam agrupados e são controlados em conjunto.
- Volume de 0 a 100% e mute por aplicação, aplicados de imediato ao áudio real do Windows.
- Canal **Geral** com o volume e o mute do dispositivo de saída.
- Sincronização bidirecional: as alterações feitas no misturador do Windows, nas teclas multimédia ou noutras apps aparecem de imediato.
- VU meters reais, a partir de `IAudioMeterInformation`, com escala logarítmica e marcador de pico.
- Ícones reais das aplicações. Quando não há ícone, aparece um monograma.
- Recuperação automática quando se troca de dispositivo, se desliga um headset, o serviço de áudio reinicia ou o PC sai da suspensão.
- Estados de carregamento, sem aplicações, sem dispositivo e erro (com botão para tentar de novo).
- Interface em inglês e português de Portugal, trocável em tempo real (o seletor de idioma chega na Fase 4).
- Logs locais e definições persistentes em `%APPDATA%\AudioDeck`, que sobrevivem às atualizações da Steam.

## Novidades da 0.3.0

- **Macros e atalhos globais** (página Macros): várias ações por atalho, teclas multimédia, deteção de conflitos.
- **Perfis** (Gaming, Streaming, Music, Focus e personalizados) com ativação automática quando um jogo abre.
- **Overlay de volume**, **dispositivos e microfone**, **área de notificação**, **iniciar com o Windows**, **definições completas**.

## Requisitos

| | |
|---|---|
| Sistema | Windows 10 1809+ ou Windows 11, x64 |
| Para compilar | .NET SDK 10.0.100+ (Visual Studio 2026 ou `dotnet` CLI) |
| Permissões | Utilizador normal. Nunca pede privilégios de administrador. |
| Rede | Opcional: só para atualizações automáticas. Tudo o resto funciona offline. |

## Compilar e executar (Windows)

```powershell
git clone <repo> AudioDeck
cd AudioDeck
dotnet build AudioDeck.slnx -c Release
dotnet run --project src/AudioDeck.App -c Release
```

Testes:

```powershell
dotnet run --project tests/AudioDeck.Core.Tests -c Release
```

O código de saída é o número de testes que falharam.

Build completo para distribuição (build, testes, verificação de XAML e publish self-contained em `artifacts/win-x64`):

```powershell
powershell -ExecutionPolicy Bypass -File tools\build.ps1
```

Validar só o motor de áudio, sem interface:

```powershell
dotnet run --project tools/AudioDeck.Probe -c Release              # observa sessões, eventos e níveis durante 30 s
dotnet run --project tools/AudioDeck.Probe -c Release -- set discord.exe 40
dotnet run --project tools/AudioDeck.Probe -c Release -- mute spotify.exe
```

## Utilização

- **Arrastar um fader**, clicar na pista ou usar as **setas** (1%) e **Page Up/Down** (10%) com o fader focado.
- **Roda do rato sobre um canal:** ±2%. Com **Ctrl**, ±1%.
- **Shift + roda:** desloca a fila de canais na horizontal.
- **Botão de altifalante:** mute/unmute. O canal fica atenuado e o estado aparece a vermelho.
- **Arrastar o ícone ou o nome** de um canal reordena-o. **⋯ ou clique direito**: fixar nos favoritos, mover, repor 100%, ocultar.
- Canais **fixados** ficam sempre primeiro e continuam visíveis com a app fechada.
- Botão **Vista** (barra de título): disposição Auto/Faders/Compacto, escala da interface, sempre visível, barra lateral, ocultar barra de título, ecrã inteiro, Mini Mixer.
- Atalhos: `F11` ecrã inteiro · `Esc` sair do modo imersivo · `Ctrl+B` barra lateral · `Ctrl+Shift+B` barra de título · `Ctrl+T` sempre visível · `Ctrl+M` Mini Mixer · `Ctrl+L` disposição · `Ctrl +/−/0` escala.
- O ponto azul no ícone indica que a aplicação está a reproduzir som nesse momento. O brilho à volta do ícone acompanha o nível de sinal real.

## Estrutura

```
AudioDeck.slnx
src/
  AudioDeck.Core/            Lógica de domínio sem dependências (net10.0): identidade das apps,
                             agrupamento em canais, matemática de volume/medidores, definições, logging
  AudioDeck.Audio.Windows/   Motor Core Audio (COM interop próprio, thread MTA dedicada, notificações)
  AudioDeck.App/             Shell WPF (MVVM): tema, controlos, janelas, vistas, localização
tests/
  AudioDeck.Core.Tests/      Test runner sem dependências (32 testes)
tools/
  AudioDeck.Probe/           Ferramenta de consola para validar o motor de áudio num PC Windows
  check_xaml.py              Verificação estática de XAML (chaves de recursos, paridade de traduções)
  build.ps1                  Build + testes + publish para a Steam
docs/
  ARCHITECTURE.md            Decisões técnicas e riscos
  WINDOWS-VALIDATION.md      Checklist de validação manual
```

## Dados e privacidade

| O quê | Onde |
|---|---|
| Definições | `%APPDATA%\AudioDeck\settings.json`. A escrita é atómica. Um ficheiro corrompido é guardado como `.corrupt-*` e a app usa os valores predefinidos. |
| Logs | `%LOCALAPPDATA%\AudioDeck\logs`. Ficam os últimos 7 dias. Contêm apenas nomes de executáveis com áudio e erros técnicos. |
| Modo portátil / testes | A variável de ambiente `AUDIODECK_DATA_DIR` redireciona tudo. |

Não há telemetria, contas nem cloud. O único acesso à rede é a verificação de atualizações nos Releases do GitHub (só na versão instalada; desligável em **Vista → Atualizações**). Com ela desligada, a app é totalmente offline.

## Segurança face a anti-cheat

O AudioDeck usa apenas as APIs públicas de áudio do Windows e `OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION)`, que serve só para saber o nome do executável. Não injeta código, não lê memória de outros processos, não instala hooks e não instala drivers.

## Licenças

Vê [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
