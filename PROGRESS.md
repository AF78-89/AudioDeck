# Progresso

## Fase 1 — Fundação · 2026-12-12

### Ambiente desta sessão
O código foi escrito e verificado num ambiente Linux com o .NET SDK 10.0.116, sem acesso ao NuGet. Consequências:

| Verificação | Resultado |
|---|---|
| `AudioDeck.Core`: compila (Release) | ✅ 0 avisos, 0 erros |
| `AudioDeck.Audio.Windows`: compila (Release) | ✅ 0 avisos, 0 erros |
| `AudioDeck.Probe`: compila (Release) | ✅ |
| `AudioDeck.Core.Tests`: 32 testes | ✅ 32/32 |
| XAML bem formado, todas as chaves de recursos definidas, paridade EN/PT-PT | ✅ (`tools/check_xaml.py`) |
| `AudioDeck.App` (WPF): compila | ❌ **Não verificado.** O pacote de referência do Windows Desktop só existe no Windows ou no NuGet. |
| Execução real contra o áudio do Windows | ❌ **Não verificado.** Requer Windows. |

**Nenhuma funcionalidade da Fase 1 deve ser considerada concluída antes de passar a checklist [docs/WINDOWS-VALIDATION.md](docs/WINDOWS-VALIDATION.md) num PC Windows.**

### Implementado
- Solução `.slnx`, propriedades partilhadas, `global.json` e versão centralizada (`0.1.0-phase1`).
- **Core:** `AppKey` (identidade persistente por executável, independente do PID), `AppIdentity` (aliases de processos auxiliares, nomes curados, extração do caminho a partir do identificador de sessão, resolução de nome), `ChannelRegistry` / `AppChannel` (agrupamento de sessões, fan-out de comandos, agregação de mute e atividade), `VolumeMath`, `MeterSmoother`, `AppSettings` + `SettingsStore` (escrita atómica, recuperação de ficheiro corrompido, normalização), `PlacementValidator`, `Log`, `AppPaths`.
- **Audio.Windows:** interop COM escrito à mão para 13 interfaces Core Audio, thread MTA dedicada, notificações de dispositivo, sessão, endpoint e volume por sessão, *event context* para não ecoar as nossas próprias alterações, coalescência de volume durante o arrasto, polling de picos apenas quando visível, remoção de sessões de processos terminados, re-attach com debounce e backoff exponencial.
- **App:** design system completo, janela sem moldura com `WindowChrome` e atributos DWM (cantos arredondados e modo escuro), barra lateral com estado do serviço e versão, Audio Mixer com canal Geral fixo, canais por aplicação, VU meter segmentado desenhado em `OnRender`, glow ligado ao sinal real, ícones reais extraídos em segundo plano, estados de carregamento, vazio, sem dispositivo e erro, localização EN/PT-PT, memória de posição e tamanho da janela, reinício do motor ao retomar da suspensão, handlers globais de exceções.

### Decisões
- **Sem NAudio.** O interop próprio dá controlo sobre o threading MTA e sobre o *event context*, e evita uma dependência a licenciar. São cerca de 500 linhas, todas sobre APIs documentadas.
- **Sem pacote MVVM.** São precisas duas classes (`ObservableObject`, `RelayCommand`), o que não justifica uma dependência.
- **Test runner próprio.** Corre offline e em qualquer agente de CI. Se preferires, pode ser trocado por xUnit sem alterar os testes, porque usam apenas `Assert.*`.
- **`ISimpleAudioVolume` e `IAudioMeterInformation` são obtidas por QueryInterface sobre o controlo de sessão.** É a técnica usada pelo EarTrumpet e pelo NAudio, mas a documentação da Microsoft descreve outras vias. Por isso está marcado como ponto de validação.
- Navegação: as secções das fases seguintes aparecem desativadas, com o selo "EM BREVE", em vez de páginas vazias.

### Limitações conhecidas (Fase 1)
- Só são mostradas as sessões do dispositivo de saída **predefinido**. Apps encaminhadas manualmente para outra saída nas definições do Windows não aparecem (Fase 4).
- A memória de posição da janela usa a área de trabalho principal e o ecrã virtual. A memória por monitor com DPI misto fica para a Fase 2.
- Sem instância única nem system tray (Fase 4).
- Apps UWP ou da Microsoft Store podem não ter ícone extraível (protegidas em `WindowsApps`). Nesses casos aparece o monograma.

### Primeira validação em Windows (2026-12-12, `AudioDeck.Probe`)
Headset Razer BlackShark V2 HS, Windows em francês.
- ✅ Motor arranca em MTA, estado Starting → Running
- ✅ Dispositivo predefinido e volume geral corretos (100%)
- ✅ Deteção: Opera, Discord, Steam, Sons do sistema
- ✅ Agrupamento: Discord com 2 sessões = 1 canal
- ✅ Volumes existentes lidos corretamente (Opera 71%)
- ✅ Nome localizado do sistema resolvido via `SHLoadIndirectString` ("Sons système")
- ✅ Notificações de estado em tempo real (Active ↔ Inactive)
- ❓ Níveis sempre 0, incluindo MASTER. A amostragem era instantânea a cada 2 s, o que é inconclusivo para sons curtos. Probe atualizado para registar o máximo por janela; teste a repetir com áudio contínuo.

### Primeiro build e execução da app WPF (2026-12-12)
- ✅ Solução completa compila no Windows (SDK 10.0.405), 32/32 testes
- ✅ App arranca; janela sem moldura, sidebar, estado "Audio service connected"
- ✅ Canais reais com ícones reais (Opera, Discord, Steam, Sons do sistema) e volumes corretos
- 🐞 Corrigido: faders invertidos (`IsDirectionReversed` no Track vertical)
- 🐞 Corrigido: ícone do canal Geral pequeno/descentrado; segmentos apagados do medidor pouco visíveis
- Corrigido em `build.ps1`: deteção do Python no Windows PowerShell 5.1; removido `SupportedOSPlatformVersion` (NETSDK1135)

### Validação funcional confirmada pelo utilizador (2026-12-12)
- ✅ Faders na direção correta
- ✅ VU meters reais com áudio contínuo; ponto de atividade e brilho do ícone
- ✅ Volume do AudioDeck aplicado ao Windows e alterações do Windows refletidas no AudioDeck
- ✅ Mute por canal

**Fase 1: concluída e validada em Windows 11.** Por validar mais tarde (checklist, secções 3–5): troca de dispositivo, suspensão, `audiosrv`, anti-cheat, medições de CPU/RAM e DPI misto.

## Fase 2 — Interface · 2026-12-12

### Verificado neste ambiente
| Verificação | Resultado |
|---|---|
| Core / Audio.Windows / Probe compilam | ✅ 0 avisos |
| Testes | ✅ 41/41 (9 novos: ordenação, pins, ocultos, definições) |
| XAML: 13 ficheiros bem formados, 199 chaves, paridade EN/PT-PT | ✅ |
| App WPF compila / funciona | ❌ por validar no Windows |

### Implementado
- **Core:** `MixerLayoutSettings` (modo, ordem, fixados, ocultos), `MainWindowSettings`, `MiniMixerSettings`, `NativePlacement`; `ChannelOrdering` (Arrange/Move/Step/Commit, fixados primeiro, posições de apps fechadas preservadas).
- **Canais:** fixar/desafixar, canais fixados offline ("Não está aberta"), menu de opções, ocultar + mostrar ocultos, mover para trás/frente (alternativa acessível ao arrastar), drag and drop ao vivo pelo ícone/nome.
- **Layouts:** linha compacta (`ChannelRow`) com slider horizontal e medidor horizontal; Auto/Faders/Compacto; ícone de canal partilhado (`ChannelIcon`).
- **Segundo monitor:** flyout "Vista", atalhos (F11, Esc, Ctrl+B, Ctrl+Shift+B, Ctrl+T, Ctrl+M, Ctrl+L, Ctrl +/−/0), escala 80–200%, ecrã inteiro real (cobre a barra de tarefas), barra de título ocultável com controlos que aparecem ao passar no canto, memória de posição por monitor via Win32.
- **Mini Mixer:** janela própria sem entrada na barra de tarefas, favoritos em linhas compactas, sempre visível, abrir janela principal, reabre no arranque se estava aberto.
- Definições gravadas com debounce (600 ms) e no fecho.
- Medidores ativos enquanto houver pelo menos uma janela visível (principal ou Mini Mixer).

### Notas
- A antiga chave `mainWindow` do settings.json da Fase 1 é ignorada; a janela abre centrada uma vez e depois memoriza a posição com o novo sistema.

### Primeira execução da Fase 2 no Windows (2026-12-12)
- ✅ Compila e arranca; Vista, Mini Mixer, favoritos (pino), menus ⋯, faders e linhas compactas visíveis
- ✅ Favoritos no Mini Mixer (Discord, Medal) com slider horizontal e medidor
- 🐞 Corrigido: Mini Mixer com espaço vazio — a altura passa a acompanhar o número de favoritos (`SizeToContent`, máx. 80% do ecrã)

### Próximo passo
Validar a secção "Fase 2" de `docs/WINDOWS-VALIDATION.md`; depois Fase 3 (atalhos globais, macros, perfis).

## Distribuição pelo GitHub · 2026-12-13
- Velopack 1.2.161 (MIT): `Program.cs` com `VelopackApp.Build().Run()`, `UpdateService` (verifica 20 s após arrancar e de 6 em 6 h, transfere em segundo plano, "Reiniciar e atualizar" na barra lateral, aplica ao fechar), opção em Vista → Atualizações.
- Atualizador desligado em builds locais e no canal Steam; URL do repositório injetado pelo workflow (`UpdateRepoUrl`).
- `.github/workflows/ci.yml` e `release.yml`, guia `docs/RELEASING.md`, instruções para utilizadores `docs/INSTALL.md`, `LICENSE.md` (proprietária, todos os direitos reservados — confirmada pelo autor).
- 🧪 Por validar: build com o pacote Velopack no Windows, primeiro Release no GitHub, atualização de uma versão para a seguinte.
- Release também pode ser lançado no site: Actions → Release → Run workflow (versão como input; a tag é criada automaticamente).
- `Publicar-Atualizacao.bat` + `tools/publish.ps1`: configuração Git/GitHub na primeira vez, versão sugerida, novidades, commit/push/tag e abertura da página Actions.

## Fases 3 e 4 — Automação e funcionalidades adicionais · 2026-12-13

### Verificado neste ambiente
| Verificação | Resultado |
|---|---|
| Core / Audio.Windows compilam | ✅ 0 avisos |
| Testes | ✅ 61/61 (20 novos: executor de macros, conflitos, perfis, ativação automática, deteção de jogos, exportação, dispositivos) |
| XAML: 18 ficheiros, 380 chaves, paridade EN/PT-PT | ✅ |
| C# da app: sem erros de sintaxe nem erros fora dos tipos WPF (verificação parcial com o compilador) | ✅ |
| App WPF compila / funciona | ❌ por validar — usar `Publicar-Atualizacao.bat` opção 2 (só CI) antes de publicar |

### Implementado
- **Core:** `MacroDefinition/MacroAction/HotkeyBinding`, `MacroExecutor` + `IMixerControl`, `HotkeyConflicts`, `AudioProfile/ProfileRule`, `BuiltInProfiles`, `ProfileResolver`, `AutoProfileController`, `ProfileTransfer`, `GameDetector`, `DeviceModels` + `DeviceCycle`, `DefaultContent` (perfis + macros de exemplo desativadas), definições gerais/overlay/jogos.
- **Windows:** `WindowsDeviceService` (lista, notificações, microfone, nível), `IPolicyConfig` isolado.
- **App:** `HotkeyService`, `HotkeyBox`, `MacroService`, `ProfileService` (inclui polling de processos de 3 s só quando há perfis automáticos), `OverlayService` + `OverlayWindow`, `TrayService` (menu escuro), `StartupRegistration`, `SingleInstance`, `GameService`, `MixerControl`, `TargetCatalog`; páginas Macros, Perfis, Dispositivos e Definições; navegação Ctrl+1…5; selo "JOGO" e atalhos nos canais.
- **Instalador:** ecrã animado (`--splashImage`, GIF 600×340) com barra de progresso na cor de destaque.

### Notas de compatibilidade
- WinForms ativado só para o ícone da área de notificação e informação de monitores (parte do runtime .NET, sem pacotes extra).
- `IPolicyConfig` (mudar dispositivo predefinido) é não documentado; se falhar, a página mostra um aviso e o atalho para as definições de Som.
