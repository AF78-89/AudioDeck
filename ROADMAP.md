# Roadmap

Legenda: ✅ implementado · 🧪 implementado, à espera de validação em Windows real · ⏳ por fazer

## Fase 1 — Fundação · `0.1.0`
- ✅ Arquitetura: Core / Audio.Windows / App / Tests, sem dependências externas
- ✅ Sistema de design "Graphite & Volt": tokens, tipografia, ícones, controlos (fader, toggle, navegação, scrollbars, tooltips)
- ✅ Integração real com o Windows Core Audio (`IMMDeviceEnumerator`, `IAudioSessionManager2`, `IAudioSessionControl2`, `ISimpleAudioVolume`, `IAudioMeterInformation`, `IAudioEndpointVolume`)
- ✅ Deteção de aplicações, agrupamento por executável, nomes e ícones reais
- ✅ Volume e mute por aplicação e no canal Geral, com sincronização bidirecional
- ✅ Lógica de domínio coberta por testes (32/32)

## Fase 2 — Interface · `0.2.0`
- 🧪 Fixar canais nos favoritos (persistente por `AppKey`, visíveis mesmo com a app fechada)
- 🧪 Menu de opções do canal (⋯ ou clique direito): fixar, mover, repor 100%, ocultar
- 🧪 Ocultar canais + "N ocultos" para voltar a mostrar
- 🧪 Reordenar por drag and drop (ordem persistente, lembra a posição de apps fechadas)
- 🧪 Layout: Auto / Faders / Compacto (sliders horizontais); Auto muda para compacto em monitores verticais e janelas baixas
- 🧪 Modo segundo monitor: posição/tamanho/monitor por `SetWindowPlacement` (DPI misto), ecrã inteiro (F11), ocultar barra de título, sempre visível, ocultar barra lateral, escala da interface 80–200%
- 🧪 Mini Mixer (só favoritos, sempre visível opcional, posição memorizada)
- ✅ Lógica de ordenação e definições coberta por testes (41/41)
- ⏳ Indicação dos atalhos associados em cada canal (chega com as macros, Fase 3)

## Distribuição GitHub · `0.2.x`
- 🧪 Instalador por utilizador (sem administrador) e atualizações automáticas com Velopack + GitHub Releases (deltas, aplicar ao reiniciar ou ao fechar)
- 🧪 CI (build + testes + XAML em Windows) e Release automático por tag `v*`
- 🧪 Canal Steam sem atualizador (`-p:DistributionChannel=Steam`)
- ⏳ Assinatura de código (remove o aviso SmartScreen)

## Fase 3 — Automação · `0.3.0`
- ⏳ Atalhos globais com `RegisterHotKey`, numa janela de mensagens dedicada
- ⏳ Editor de macros: captura de teclas, deteção de conflitos (internos e `RegisterHotKey` falhado = tecla ocupada por outra app), incremento configurável, duplicar, ativar e desativar
- ⏳ Ações: +/- volume, volume fixo, mute, toggle, volume geral, silenciar tudo, silenciar tudo exceto o jogo, mute do microfone, trocar a saída, ativar perfil, ações múltiplas
- ⏳ Perfis (Gaming, Streaming, Music, Focus + personalizados), aplicados também a apps que abram mais tarde
- ⏳ Ativação automática por processo e reposição do perfil anterior quando o processo termina
- ⏳ Exportar e importar perfis (JSON)

## Fase 4 — Funcionalidades adicionais · `0.4.0`
- ⏳ Overlay de volume: janela `WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW`, topmost e sem foco. Não aparece em jogos em fullscreen exclusivo, o que fica documentado na interface.
- ⏳ Dispositivos: listar saídas e microfones, volume e mute do microfone, eventos de ligar e desligar
- ⏳ Mudança do dispositivo predefinido: **requer `IPolicyConfig`, que não está documentada**. Fica como opcional, com aviso de compatibilidade e fallback para abrir as definições de Som.
- ⏳ Sessões em dispositivos não predefinidos (apps encaminhadas para outra saída)
- ⏳ System tray, iniciar com o Windows (`HKCU\...\Run`), iniciar minimizado, instância única
- ⏳ Página de Definições (idioma, tema, cor de destaque, escala, animações, overlay, taxa dos medidores, exportar, importar e repor)

## Fase 5 — Preparação comercial · `1.0.0`
- ⏳ Testes de stress (50+ sessões, troca rápida de dispositivos, suspender e retomar em ciclo)
- ⏳ Perfil de CPU e RAM e otimização (meta: < 1% CPU com o mixer visível e ~0% minimizado; < 120 MB de working set)
- ⏳ Acessibilidade: Narrator, alto contraste e navegação completa por teclado
- ⏳ Script de depot Steam (`app_build.vdf` / `depot_build.vdf` com placeholders explícitos, sem App IDs inventados)
- ⏳ Integração opcional com Steamworks (atrás de uma flag de compilação, sem tornar a Steam obrigatória)
- ⏳ Documentação de utilizador e página da loja
