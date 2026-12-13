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
- 🧪 Atalhos globais com `RegisterHotKey` (janela de mensagens, sem hooks nem injeção), suspensos durante a captura
- 🧪 Editor de macros: captura de teclas (incl. multimédia), várias ações por atalho, ativar/desativar, duplicar, eliminar, "Executar agora"
- 🧪 Deteção de conflitos (mesmas teclas em duas macros/perfis) e de combinações ocupadas por outras apps
- 🧪 Ações: +/- volume, volume fixo, silenciar/ativar/alternar, volume geral, silenciar tudo, tudo exceto o jogo, ativar tudo, microfone, próximo dispositivo / dispositivo específico, ativar perfil
- 🧪 Alvos especiais: "Jogo detetado" (pastas Steam/Epic/GOG/Xbox/Riot…, lista de jogos conhecidos, marcar/desmarcar manualmente) e "Browsers"
- 🧪 Perfis Gaming / Streaming / Music / Focus (iguais à especificação) + personalizados; editar, duplicar, eliminar, exportar/importar, atalho por perfil
- 🧪 Perfis aplicados também a apps abertas depois; ativação automática por programa e reposição do perfil/volumes anteriores
- 🧪 Atalhos associados mostrados em cada canal
- ✅ Lógica coberta por testes (61/61)

## Fase 4 — Funcionalidades adicionais · `0.3.0`
- 🧪 Overlay de volume: clique-através, nunca ativa, posição/monitor/duração/tamanho/opacidade, teste; não aparece em ecrã inteiro exclusivo (limitação do Windows, documentada)
- 🧪 Dispositivos: saídas e microfones, predefinido/comunicações, volume geral, volume/mute/nível do microfone, deteção de ligar/desligar
- 🧪 Mudar o dispositivo predefinido via `IPolicyConfig` (**não documentado**: opcional, com aviso e alternativa)
- 🧪 Área de notificação (abrir, Mini Mixer, silenciar microfone, perfis, sair), fechar/minimizar para a área de notificação, iniciar com o Windows (escondido), instância única
- 🧪 Página de Definições completa (geral, idioma, cor de destaque, escala, animações, medidores, overlay, incremento, atualizações, exportar/importar/repor, logs)
- 🧪 Instalador com ecrã de instalação animado
- ⏳ Sessões em dispositivos que não são o predefinido
- ⏳ Tema claro (a app é escura por design; a cor de destaque é personalizável)

## Fase 5 — Preparação comercial · `1.0.0`
- ⏳ Testes de stress (50+ sessões, troca rápida de dispositivos, suspender e retomar em ciclo)
- ⏳ Perfil de CPU e RAM e otimização (meta: < 1% CPU com o mixer visível e ~0% minimizado; < 120 MB de working set)
- ⏳ Acessibilidade: Narrator, alto contraste e navegação completa por teclado
- ⏳ Script de depot Steam (`app_build.vdf` / `depot_build.vdf` com placeholders explícitos, sem App IDs inventados)
- ⏳ Integração opcional com Steamworks (atrás de uma flag de compilação, sem tornar a Steam obrigatória)
- ⏳ Documentação de utilizador e página da loja
