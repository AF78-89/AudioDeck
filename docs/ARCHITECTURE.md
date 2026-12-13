# Arquitetura

## Camadas

```
┌─────────────────────────────── AudioDeck.App (WPF, net10.0-windows) ───────────────────────────────┐
│  Views (XAML) ── bindings ──► ViewModels (MVVM)  ──►  ChannelRegistry (Core)                      │
│  Themes / Controls / Localization                          ▲   events (UI thread)                  │
└────────────────────────────────────────────────────────────┼───────────────────────────────────────┘
                                                             │ IAudioEngine (Core interface)
┌──────────────────────── AudioDeck.Audio.Windows (net10.0, windows-only) ───────────────────────────┐
│  WindowsAudioEngine ──► AudioThread (MTA) ──► COM: MMDevice / SessionManager2 / EndpointVolume      │
│        ▲                                         ▲                                                 │
│        └──── Notification sinks (Windows worker threads) ─┘                                        │
└────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

- **Core** não conhece o Windows nem a interface. Contém tudo o que é testável: identidade das apps, agrupamento, matemática, definições e validação da posição da janela.
- **Audio.Windows** é a única camada que fala COM. Funciona como `net10.0` com `[SupportedOSPlatform("windows")]`, por isso também compila fora do Windows, o que é útil em CI.
- **App** compõe tudo em `App.OnStartup` e não tem lógica de áudio.

## Threading

| Thread | Faz |
|---|---|
| UI (Dispatcher) | Bindings, `ChannelRegistry`, ViewModels, timer dos medidores |
| `AudioDeck.Audio` (MTA) | Todas as chamadas COM, estado das sessões, polling de picos, limpeza periódica |
| Workers COM do Windows | Recebem callbacks. Só copiam os argumentos e fazem `Post` para a thread de áudio. |

Regras:
1. Nenhum callback chama Core Audio (há risco de deadlock documentado).
2. O UI nunca bloqueia em COM. Os comandos são `Post` e o volume é coalescido: só o último valor de um arrasto é aplicado.
3. A thread de áudio publica *snapshots* imutáveis (`AudioSessionInfo`, `MasterInfo`) para o UI através do `SynchronizationContext`.
4. Os picos são `float` escritos com `Volatile.Write` e lidos lock-free pelo timer do UI.

## Eco e sincronização

Cada alteração feita pelo AudioDeck leva o GUID `EventContext`. Os callbacks `OnSimpleVolumeChanged` e `OnNotify` que tragam esse GUID são ignorados. Assim:
- arrastar um fader não provoca saltos causados pelo próprio eco;
- as alterações externas (misturador do Windows, teclas multimédia, a própria app) chegam ao UI.

## Identidade das aplicações

`AppKey` é o nome do executável normalizado (`discord.exe`). É estável entre reinícios e atualizações (o Discord muda de pasta a cada versão) e é o que perfis, macros e canais fixados vão persistir. Os processos auxiliares são mapeados para a app principal (`steamwebhelper.exe` → `steam.exe`). O PID serve apenas para descobrir o executável e para saber se o processo ainda existe.

## Recuperação

| Evento | Reação |
|---|---|
| Dispositivo predefinido muda | Re-attach com debounce de 300 ms |
| Dispositivo atual desligado ou desativado | Re-attach. Se não houver nenhum, estado `NoOutputDevice` até aparecer um. |
| `AUDCLNT_E_DEVICE_INVALIDATED`, `AUDCLNT_E_SERVICE_NOT_RUNNING`, `RPC_*` numa chamada | Re-attach |
| Falha na inicialização | Estado `Faulted` e nova tentativa com backoff (2, 4, 8, 16, 30 s). Há também o botão "Tentar agora". |
| Sessão `Expired` ou desligada | Removida |
| Processo termina, mas a sessão fica "Inactive" | Removida pela limpeza periódica (a cada 2 s) |
| Retomar da suspensão | `Restart()` completo |

## Desempenho

- Notificações em vez de polling para tudo, exceto os picos (o Windows não tem eventos de nível).
- Os picos só são lidos quando a janela está visível (`MetersEnabled`). Com a janela minimizada, a thread de áudio acorda a cada 2 s para a limpeza.
- O `LevelMeter` desenha os segmentos num único `OnRender`, sem elementos visuais por segmento.
- Os ícones são extraídos uma vez, em segundo plano, e ficam em cache.
- As animações por storyboard só correm enquanto o estado correspondente está visível.
- O publish usa ReadyToRun para um arranque a frio mais rápido.

## Riscos de compatibilidade

| Ponto | Estado | Mitigação |
|---|---|---|
| QI de `ISimpleAudioVolume` e `IAudioMeterInformation` sobre `IAudioSessionControl` | Usado em produção por EarTrumpet e NAudio, mas não documentado explicitamente | Casts defensivos. A sessão é ignorada se o QI falhar. Validar no Windows 10 e 11. |
| Formato de `GetSessionIdentifier` | Não contratual | Só é usado como fallback quando o processo não pode ser aberto. Devolve `null` com segurança. |
| `IPolicyConfig` (mudar o dispositivo predefinido, Fase 4) | **Não documentado** | Será opcional, isolado e com fallback. Nunca será apresentado como garantido. |
| Overlay sobre jogos em fullscreen exclusivo (Fase 4) | Limitação do Windows | Só aparece em fullscreen sem bordas ou em janela. Sem injeção. |
| `RegisterHotKey` (Fase 3) | Documentado | Não funciona se outra app registou a mesma combinação, nem em alguns jogos com input elevado. Os conflitos são mostrados ao utilizador. |
