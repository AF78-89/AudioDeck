# Checklist de validação — Fase 1

Corre esta checklist num PC com **Windows 11** e, se possível, também em **Windows 10 22H2**. Para cada linha, regista ✅, ❌ ou observações no PROGRESS.md.

## 0. Build
- [ ] `powershell -ExecutionPolicy Bypass -File tools\build.ps1` completa sem erros (compilação WPF, 32 testes, XAML, publish)
- [ ] `artifacts\win-x64\AudioDeck.exe` arranca num PC **sem** o .NET instalado

## 1. Motor (sem UI) — `tools/AudioDeck.Probe`
- [ ] Mostra o dispositivo de saída correto e o volume geral
- [ ] Lista Discord, Spotify, Chrome, jogo e outras apps a tocar
- [ ] Chrome com vários separadores a tocar aparece como **um** canal com `sessions>1`
- [ ] `set discord.exe 40`: o misturador do Windows mostra 40% no Discord
- [ ] `mute spotify.exe`: o Spotify fica silenciado no misturador do Windows
- [ ] Durante a observação, mudar volumes no misturador do Windows produz `[changed]`
- [ ] Abrir e fechar uma app produz `[added]` e `[removed]` (a remoção pode levar até 2 s)
- [ ] `[levels]` mexe com música a tocar e fica a 0 em silêncio

## 2. Interface
- [ ] A janela abre com cantos arredondados (Win11), modo escuro e sem flash branco
- [ ] Arrastar, minimizar, maximizar, restaurar e fechar funcionam. O snap layout (Win11) aparece ao passar o rato pelo botão maximizar *(nota: com botões próprios pode não aparecer; registar)*
- [ ] Maximizada, nada fica cortado nas margens
- [ ] Faders: o arrasto é fluido, sem "saltos"; o clique na pista salta para a posição; as setas e o Page Up/Down funcionam com foco
- [ ] Roda do rato: ±2%, com Ctrl ±1%, e Shift desloca na horizontal
- [ ] Mute: o ícone e a cor mudam, o canal fica atenuado e o medidor cai a zero
- [ ] VU meter acompanha a música, entra em amarelo e vermelho perto de 0 dBFS e o marcador de pico desce depois de ~1,2 s
- [ ] O glow à volta do ícone acompanha o nível
- [ ] Os ícones reais aparecem para Discord, Spotify, Chrome, Steam, OBS e jogos
- [ ] "Sons do sistema" aparece em último lugar
- [ ] O tooltip "N fluxos de áudio controlados em conjunto" aparece em apps com várias sessões

## 3. Sincronização e robustez
- [ ] Alterar um volume no misturador do Windows atualiza o fader no AudioDeck em < 100 ms
- [ ] As teclas de volume do teclado atualizam o canal Geral
- [ ] Trocar o dispositivo predefinido (colunas → headset): a lista é reconstruída e o nome da saída é atualizado
- [ ] Desligar o único dispositivo: aparece o estado "Nenhum dispositivo de saída". Ao voltar a ligar, recupera sozinho.
- [ ] `net stop audiosrv` / `net start audiosrv` (consola de administrador, só para o teste): aparece o estado de erro e depois recupera sozinho
- [ ] Suspender e retomar o PC: os canais e os medidores continuam a funcionar
- [ ] Com um jogo protegido por anti-cheat (por exemplo, Valorant/Vanguard, EAC, BattlEye): o jogo aparece, o volume funciona e o anti-cheat não dá avisos

## 4. Recursos
- [ ] CPU com o mixer visível e 8 apps: anotar o valor (meta < 1%)
- [ ] CPU minimizado: anotar o valor (meta ≈ 0%)
- [ ] Working set após 10 minutos: anotar o valor (meta < 120 MB)
- [ ] Arranque a frio até aos canais visíveis: anotar o valor (meta < 1,5 s)

## 5. DPI e monitores
- [ ] 100%, 125%, 150% e 200%: o texto e os ícones ficam nítidos
- [ ] Mover a janela entre monitores com DPI diferentes: o redimensionamento é correto
- [ ] Fechar num 2.º monitor, desligá-lo e reabrir: a janela aparece no monitor principal

## 6. Idioma e dados
- [ ] Windows em português: a interface aparece em PT-PT. Noutro idioma, aparece em inglês.
- [ ] `%APPDATA%\AudioDeck\settings.json` guarda a posição da janela
- [ ] Corromper o `settings.json` à mão: a app arranca com as predefinições e cria um ficheiro `.corrupt-*`
- [ ] `%LOCALAPPDATA%\AudioDeck\logs` contém o log da sessão

---

# Checklist de validação — Fase 2

## Organização dos canais
- [ ] ⋯ e clique direito abrem o menu escuro (fixar, mover, repor 100%, ocultar); o canal Geral não tem menu
- [ ] Fixar o Discord: vai para o início, ganha o pino azul; fechar o Discord → continua visível como "Não está aberta", com fader desativado; reabrir → volta a funcionar no mesmo sítio
- [ ] Ocultar um canal: desaparece e aparece "1 ocultos"; clicar no chip volta a mostrá-lo
- [ ] Arrastar um canal pelo ícone/nome: os outros abrem espaço em tempo real; arrastar o fader **não** arrasta o canal
- [ ] Não é possível arrastar um canal não fixado para o meio dos fixados (e vice-versa)
- [ ] Reiniciar a app: ordem, fixados e ocultos mantêm-se

## Layout e segundo monitor
- [ ] Vista → Compacto: linhas com slider horizontal e medidor por baixo; Faders volta ao normal; Ctrl+L alterna
- [ ] Auto: estreitar a janela até ficar "em pé" (ou monitor vertical) → passa a compacto sozinho
- [ ] Escala 80–200% (Ctrl +/−, Ctrl+0): tudo escala; texto nítido
- [ ] Ocultar barra lateral (Ctrl+B) e voltar
- [ ] Sempre visível (Ctrl+T): a janela fica por cima de outras
- [ ] Ocultar barra de título (Ctrl+Shift+B): o topo da janela continua a arrastar; no canto superior direito aparecem Vista/sair/fechar ao passar o rato; Esc volta ao normal
- [ ] Ecrã inteiro (F11): cobre a barra de tarefas; Esc/F11 sai e volta ao tamanho anterior (incluindo se estava maximizada)
- [ ] Fechar no 2.º monitor (DPI diferente) e reabrir: volta ao mesmo monitor com o mesmo tamanho
- [ ] Fechar no 2.º monitor, desligá-lo, reabrir: aparece no monitor principal

## Mini Mixer
- [ ] Ctrl+M / botão da barra de título abre o Mini Mixer no canto inferior direito; sem favoritos mostra a explicação
- [ ] Com favoritos: linhas compactas funcionais (volume, mute, medidor)
- [ ] Minimizar a janela principal: o Mini Mixer continua com medidores a funcionar
- [ ] Botão "abrir" traz a janela principal para a frente
- [ ] Fechar o Mini Mixer desliga o interruptor na Vista; fechar a app com o Mini Mixer aberto → reabre no próximo arranque, na mesma posição
