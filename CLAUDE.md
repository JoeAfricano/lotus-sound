# Lotus Sound — instruções do projeto

Fonte de verdade: `docs/PROMPT_MESTRE.md`. As seções 1 a 4 estão copiadas abaixo. Responda em português do Brasil.
Projeto em `%USERPROFILE%\Documents\Projetos\Lotus Sound`. O Lotus (`%USERPROFILE%\Documents\Projetos\Lotus`) é **somente leitura**: só para copiar convenções.

## Estado em 19/12/2026 — M0 Fundação concluído

- Solução `LotusSound.slnx` (x64): Core, Infrastructure, App (WinUI 3), Elevated, Tests, UiTests, HardwareTests. Versão 0.1.0 em `Directory.Build.props`.
- DI (`Microsoft.Extensions.DependencyInjection`), log Serilog JSON em `<dados>\Logs`, `SafeDispatch` (callbacks da tela com arquivo:linha), `Motion.Enabled` respeita animações desligadas.
- SQLite `lotussound.db` com migração v1 (`settings`, `operation_journal`, `events_log`). Novas tabelas entram por migração no marco que as usa.
- `OperationJournal` (Core) + `SqliteOperationStore`: Pendente antes de aplicar, `Verificado` só com verificação OK, falha na verificação vira `Falhou`, `FindInterrupted` acha pendentes de execução anterior (aviso na tela).
- `CheckResult`: OK / AVISO / FALHA / NÃO VERIFICADO (motivo obrigatório fora do OK).
- Auxiliar elevado: só validação (pasta, SHA-256, lista fechada). Comandos respondem "não implementado".
- Tela: menu lateral com as 7 seções, cada uma "Em desenvolvimento", em cache; Início mostra a legenda dos 4 estados. Logo é provisória (logo final vem de `docs/brand/logo`, feita em outra conversa).
- Prova: build Debug x64 sem avisos; 24 de 24 unitários; 1 de 1 teste de tela (7 prints em `artifacts\ui-tests\`).
- Git local (branch `main`). Ainda **sem repositório no GitHub** e nada publicado.

## Estado em 19/12/2026 — M1 Enxergar o áudio concluído

- Interop COM próprio (`[GeneratedComInterface]`) em `Infrastructure/Audio/Interop`: IMMDeviceEnumerator, IMMDevice, IPropertyStore, IDeviceTopology, IConnector, IPart, IKsJackDescription(2), IMMNotificationClient. Só APIs documentadas, só leitura.
- `CoreAudioReader` (thread MTA, timeout 5 s) → `RawSnapshot`; `AudioInterpreter` (Core) → cores, traseiro/frontal, tipo, canais, plugado só com detecção de presença (senão `Unknown` = não verificado), leituras impossíveis viram anomalias no log.
- `CoreAudioChangeSource` (eventos do Windows, junta rajadas em 300 ms), ligado só enquanto o Início está visível.
- Início: saída atual, lista de saídas (esconde HDMI ausentes), gabinete com conectores traseiros/frontais nas cores do driver.
- PC de referência (lido em 19/12): Realtek ALC897 (`VEN_10EC&DEV_0897`), endpoint "Alto-falantes" com **verde e azul traseiros no mesmo endpoint**, ambos plugados e com detecção de presença (Caso B confirmado pela leitura). Frontal verde em "Realtek HD Audio 2nd output". Fixture: `tests/LotusSound.Tests/Fixtures/reference-pc-snapshot.json`.
- Testes de tela usam áudio falso (`LOTUSSOUND_FAKE_AUDIO` + `--dev-instance`). Prova: 36 de 36 unitários, 2 de 2 de tela, 3 de 3 de hardware (`HARDWARE=1`, leitura), app real conferido por UI Automation.
- Não verificado: atualização ao vivo ao plugar/desplugar (precisa de alguém mexer no cabo); medidores por grupo ficam para o M6 (precisam das sessões).
## Estado em 19/12/2026 — M2 Conexões (parte 1) concluído

- `Core/Connections`: conector identificado pelo conteúdo (`hdaudio#func_01&ven_10ec&dev_0897&subsys…|Rear|#0000FF|0`), `ConnectionClassifier` (Caso A separados / B mesmo dispositivo / C sem detecção / Incompleto) e checagem leve do que o usuário declarou (divergência = AVISO, nunca bloqueia).
- `ConnectionsViewModel` + tela Conexões: arrastar Caixa/Fone/Headset/Nada para o conector, ou escolher na lista (teclado e testes de tela). Desfazer desfaz só a última resposta. Sem conectores informados → escolher desenho do painel (3, 6, 6 + óptico).
- SQLite v2: `port_declarations`, `port_layout`. Só dados do Lotus Sound; nada muda no Windows.
- Logo final (conceito B) no menu e ícone do app/janela (`Assets/LotusSoundMark.png`, `Assets/LotusSound.ico`, copiados de `docs/brand/logo/final`).
- Prova: 47 de 47 unitários; 3 de 3 de tela (inclui Caixa=azul, Fone=verde → "Mesmo dispositivo de som").
- Não verificado: arrastar com o mouse de verdade (teste automático usa a lista).
## Estado em 19/12/2026 — M4 Troca caixa/fone (Realtek traseiro) concluído

- ADR-003 revisado: regravar `Pin1a`/`PCOSS` não persiste (o driver refaz `PCOSS` a cada início). A troca é feita **pelo próprio Realtek Audio Console por UI Automation** (`RealtekConsoleAutomation`), ensinada uma vez pelo usuário (passo 1 caixa, passo 2 fone), conferida pela assinatura de conectores do Windows, com reversão automática. Sem admin, sem registro, sem cortar o som; 1 troca a cada 5 s.
- Provado no driver 6.0.9235.1: 5 trocas seguidas conferidas. Checklist em `docs/checklists/M4-troca-realtek.md`.

## Estado em 19/12/2026 (tarde) — PC formatado; abas no topo e aba Drivers

- O PC foi formatado. Projeto agora em `%USERPROFILE%\Documents\Projetos\Lotus Sound`; Lotus (só leitura) em `%USERPROFILE%\Documents\Projetos\Lotus`. Código, git e docs sobreviveram. **Perdido**: dados do app em `%LOCALAPPDATA%\LotusSound` (o aprendizado do Realtek precisa ser ensinado de novo).
- PC agora: driver Realtek **6.0.9971.1**, Realtek Audio Console 1.53.393.0, NVIDIA RTX 5060, Gigabyte A520M K V2, AMD, Windows 11 26H2.
- Interface: **abas no topo** (NavigationView Top), marca + versão na barra de título, brilhos estáticos, animações curtas só com "efeitos de animação" do Windows ligados (`Motion.Stagger`, `Motion.Lift`, troca de página deslizando do lado da aba). Nada fica em loop.
- Nova seção **Drivers** (ADR-007), 2ª aba: lê placa-mãe/CPU/Windows/drivers de vídeo e som pelo registro (sem admin), 5 passos com estado (OK/AVISO/NÃO VERIFICADO), links só oficiais (conferidos à mão em 19/12), dicas de segurança e onde pedir ajuda. **Nunca instala driver.**
- Prova: build sem avisos; 60 de 60 unitários; 3 de 3 de tela (prints em `artifacts\ui-tests\2026-12-19_160638`); 4 de 4 de hardware (`HARDWARE=1`, leitura).
- Branch de trabalho `feature/m4-docs-abas-topo-drivers`; backup `backup/pos-formatacao-2026-12-19`.
## Estado em 19/12/2026 (noite) — M5 parte 1: troca rápida e Modo bandeja

- `QuickSwitchService` (Core): alvos = caixa/fone ensinados + saídas ativas do Windows; troca de padrão por `PolicyConfigDefaultSetter` (única classe com `IPolicyConfig`, ADR-002), OK só com leitura de volta; falha → volta ao anterior; tudo no diário. Atalho alterna caixa ⇄ fone se ensinados, senão a próxima saída.
- Modo bandeja (ADR-006): `TrayIcon` (copiado do padrão do Lotus), menu com saídas, `Ctrl+Alt+F12`, balão só em falha, som de confirmação (`MessageBeep`, desligável). Desligado por padrão, em **Configurações** (primeira parte real da seção). Segunda abertura do app mostra a janela escondida.
- Medido: escondido 30 s → CPU ≈ 0 (0–31 ms), ~161 MB working set / ~106 MB privada.
- Prova: 67 de 67 unitários, 4 de 4 de tela, 5 de 5 de hardware.
- Testes de tela agora na coleção `OneAppAtATime` (uma instância de dev por vez).
## Estado em 19/12/2026 (noite) — acabamento premium

- `Controls/JackIcon`: conector realista (moldura metálica, anel colorido fosco a partir da cor do driver, luva cromada, brilho na cor do conector quando há algo ligado, "?" sem detecção). Usado no Início e em Conexões.
- Títulos em Segoe UI Variable Display (`PageTitleStyle`), botões principais em degradê rosé, campos e botões escuros com borda rosé no hover, cartões de vidro (`GlassCardStyle`, `SlotBrush`, `IconTileBrush`).
- Prova: 4 de 4 de tela (prints em `artifacts\ui-tests\2026-12-19_163251`).

## Estado em 19/12/2026 (noite) — troca caixa ⇄ fone automática

- `RetaskService.AutoLearnAsync` (Core): com os conectores declarados (caixa e fone traseiros), descobre no Realtek Audio Console qual lista é cada conector e grava dois estados: só a caixa toca / só o fone toca (o outro vira entrada de linha). Sem ensino manual; o ensino manual continua como plano B.
- Provado no PC real (`HARDWARE_RETASK=1`): aprendeu em 7,6 s, trocas de 0,6 s e 1,2 s conferidas pelos conectores; console volta como estava.
- Início ganhou o botão de um clique (mesmo caminho da bandeja e do atalho). Cartão de status sem citar marca de driver; vira "Troca pronta" quando aprendido.
- Prova: 70 de 70 unitários; 4 de 4 de tela.

## Estado em 19/12/2026 (noite) — quatro abas (ADR-008)

- Abas: Início (com Conexões embutidas e botão de troca), Som, Ajuda (Drivers + Saúde), Configurações (+ Automação).
- Conexões mostra conectores traseiros usados como entrada agora ("Agora como entrada"), lidos dos dispositivos de gravação; caixa num deles e fone no outro, mesma placa = mesmo dispositivo.
- Prova: 71 de 71 unitários; 4 de 4 de tela (prints em `artifacts\ui-tests\2026-12-19_171618`).
- Lição: prints de tela capturam a área da tela; se o José estiver usando o PC, outra janela pode sair no print. Conferir antes de enviar.

## Estado em 19/12/2026 (noite) — Início resumo (ADR-009)

- 5 abas: Início (resumo + botão de troca), Conexões, Som, Ajuda, Configurações.
- Troca automática conserta o Realtek Audio Console minimizado (restaura a janela antes de ler; minimizado ele não mostra os conectores). Atualizações da tela após troca vão para a thread da interface.
- Bandeja ligada por padrão; janela abre na frente. Rosa (microfone) cinza.
- Início gamificado: missão "prepare seu som" (3 passos que acendem, barra de progresso, some quando tudo pronto); troca virou seletor Caixa | Fone com o lado ativo aceso.
- Prova: 71 de 71 unitários; 4 de 4 de tela (prints em `artifacts\ui-tests\2026-12-19_173123`); leitura do console minimizado no PC real em 3,5 s.

## Estado em 20/12/2026 — M5 parte 2

- `OutputLockService` (Core): travar saída padrão, desligado por padrão; por eventos (fonte de eventos própria), volta para a saída escolhida com leitura de volta e diário, conta as voltas, não briga por saída desplugada, desiste após 3 voltas em 1 minuto. Troca pedida pelo usuário (botão, bandeja, atalho) vira a nova saída travada (`QuickSwitchService.Switched`).
- Iniciar com o Windows: `RunKeyStartup` (HKCU Run, `--tray`, lido de volta); instância de dev usa `MemoryStartup` (nunca toca o registro). `--tray` abre escondido só se o Modo bandeja estiver ligado.
- Atalho escolhível (`Hotkeys`: Ctrl+Alt+F12/F11/F10/F9, Ctrl+Shift+F12, Ctrl+Alt+S), registrado de novo na hora.
- Prova: 76 de 76 unitários; 4 de 4 de tela (prints em `artifacts\ui-tests\2026-12-20_092655`).
- Não verificado: abrir pelo Windows com `--tray` e o travamento com um HDMI de verdade.

## Estado em 20/12/2026 — M6 Mixer

- Aba **Som** = Mixer: programas da saída atual (APIs documentadas de sessão: `IAudioSessionManager2`, `ISimpleAudioVolume`, `IAudioMeterInformation`, em `Interop/SessionInterop.cs`) em grupos Jogo/Chat/Mídia/Sistema/Outros (`SessionGrouper`: escolha do usuário > sons do sistema > pastas de jogos Steam/Epic/GOG/Riot/Xbox > listas de chat e mídia). Mudar de grupo fica salvo (`mixer.group.<programa>`).
- Volume e mudo por programa e por grupo, cada mudança lida de volta; falha vira aviso na tela. Lista a cada 2 s e medidores a cada 100 ms **só com a aba aberta**.
- ChatMix −100 (só jogo) a +100 (só chat), curva quadrática, originais salvos por programa (`mixer.chatmix.originals`); no centro todos voltam ao volume que tinham. Mídia/Sistema/Outros nunca mudam.
- Roteamento por programa (API não documentada) **não feito**: fica para depois, como Experimental.
- Lição: o GUID certo do `ISimpleAudioVolume` termina em `6DA47EF883D8`; um GUID errado dá `E_NOINTERFACE` (0x80004002) e o gerador COM transforma em `InvalidCastException`.
- Prova: 86 de 86 unitários; 5 de 5 de tela (prints em `artifacts\ui-tests\2026-12-20_093638`); leitura real do PC (Steam e sons do sistema) no teste de hardware.

## Estado em 20/12/2026 — M7 e M8 Equalizador

- M7: `docs/research/apo-deteccao.md`. APO detectado só pelo registro (`HKLM\SOFTWARE\EqualizerAPO\ConfigPath`); registrado numa saída quando um CLSID dos `FxProperties` aponta para uma DLL dentro da pasta do APO (sem CLSID fixo). Aprimoramentos por `PKEY_AudioEndpoint_Disable_SysFx`. "Processamento ativo" é sempre NÃO VERIFICADO. Neste PC o APO **não está instalado**.
- M8: Som ganhou duas partes (SelectorBar Mixer | Equalizador, sem aba nova). `Core/Eq`: biquads RBJ, curva, pré-amplificação automática, 6 presets pt-BR, importar AutoEq, exportar/importar `.lotussound-eq`, A/B com volume igualado (só se a pasta do APO for gravável sem admin). `EqualizerService`: diário + cópia em `backups\apo`, escrita atômica, leitura de volta, desfazer a última. Grava só `LotusSound.txt` e a linha `Include`; auxiliar elevado `write-apo-config` recusa qualquer outra mudança no `config.txt`.
- Testes de tela usam `FakeApoHost` (pasta `fake-apo` nos dados de teste).
- Não verificado: APO real (não instalado), aviso de administrador real, arrastar pontos com o mouse, A/B audível, "preset por jogo" (fica com a Automação, M9).
- Prova: 94 de 94 unitários; 6 de 6 de tela (prints em `artifacts\ui-tests\2026-12-20_094719`); detector no PC real (leitura).

## Estado em 20/12/2026 — M9 Automação

- `Core/Automation`: `AutomationEngine` (prioridade, espera de 1,5 s por regra, no máximo 5 execuções por minuto e depois pausa com AVISO, histórico das execuções), `AutomationEvents` (leituras viram eventos), `AutomationActions` (usa QuickSwitch, sessões do Mixer e o EqualizerService sem pedir administrador). Perfis Jogar/Trabalhar/Filme; 3 regras de exemplo **desligadas**; automação desligada por padrão e só roda com o Modo bandeja ligado.
- `App/AutomationHost`: eventos de áudio do Windows, janela da frente por WinEvent (sem varredura) e lista de programas a cada 3 s fora da thread da tela; tudo para quando a automação desliga.
- Tela: cartão Automação em Configurações (liga/desliga, perfis num clique, regras com liga/desliga, nova regra, "O que aconteceu"). "Preset por jogo" = regra Programa veio para a frente → Preset do equalizador.
- Rotear app (API não documentada) continua fora.
- Prova: 100 de 100 unitários; 7 de 7 de tela (prints em `artifacts\ui-tests\2026-12-20_095612`).
- Não verificado: regras disparando com jogos e cabos de verdade.

## Estado em 20/12/2026 — M10 Saúde e gamificação

- `Core/Health`: 9 checagens com evidência (conexões 25, equalizador 20, Bluetooth em modo chamada 15, saída padrão estável 24 h 15, desconexões 10, aprimoramentos 10, taxas de amostragem 5; áudio espacial e modo exclusivo só informativos). Nota 0–100 só com o que foi verificado; NÃO VERIFICADO não soma nem tira.
- Taxa de amostragem lida do Windows (`PKEY_AudioEngine_DeviceFormat`); neste PC 48000 Hz.
- Missões (6, "N de M") a partir do progresso real; conquistas locais (`achievements`).
- Minijogos: "De onde veio o som?" (esquerda/direita/centro: acha canais trocados ou mono) e teste cego ABX de 8 rodadas com ruído rosa filtrado pelo preset em software, volume igualado, chance de sorte binomial. Sons feitos em memória (`WinmmSoundPlayer`), só tocam com clique.
- Laudo HTML (identidade Lotus) e JSON em `<dados>\reports` (data, versão, build do Windows, drivers de som, cada checagem).
- Ajuda = SelectorBar Saúde | Drivers.
- Prova: 109 de 109 unitários; 8 de 8 de tela (prints em `artifacts\ui-tests\2026-12-20_100715`); hardware: checagens no PC real (leitura).
- Não verificado: os bipes e o ABX ouvidos de verdade; desconexões ainda sem histórico (NÃO VERIFICADO).

## Estado em 20/12/2026 — M11 Polimento (versão 0.9 Beta)

- Configurações ganhou: **Idioma** (Automático / pt-BR / en-US, `ui.language`, vale ao abrir de novo; `--lang` dos testes ganha), **Atualizações** (GitHub Releases, só hosts do GitHub, instalador só roda se o SHA-256 bater e o usuário confirmar; sem repositório = NÃO VERIFICADO; repositório em `LotusSoundRepository` no `Directory.Build.props`, vazio), **Restaurar tudo** (pergunta antes; desliga travar saída, iniciar com o Windows, Automação, ChatMix no centro, tira a linha `Include` do APO; cada passo conferido e tudo no diário; conectores do Realtek e saída padrão ficam como estão) e **Histórico** (diário, mais novo primeiro).
- Instalador: `tools\Build-Installer.ps1` + `tools\installer\LotusSound.iss` (por usuário, sem admin, `%LOCALAPPDATA%\Programs\Lotus Sound\app`, confere .NET Desktop Runtime 10, fecha o app da bandeja, mantém dados). Gera `artifacts\dist\Lotus-Sound-Setup-0.9.0-beta.exe` + `.sha256`. **Não foi instalado.**
- O build da solução sai em `src\LotusSound.App\bin\Release\...` (não `bin\x64\Release`, que tem um build antigo).
- `tools\Test-LotusSoundLeak.ps1`: 15 voltas por todas as abas, +0,8 MB por volta (limite 3).
- README, CHANGELOG (pt e en), `docs/RELEASE_NOTES_0_9_0.md`. Versão 0.9.0 (0.9 Beta).
- Prova: 117 de 117 unitários; 9 de 9 de tela no Debug e 9 de 9 na versão empacotada (`artifacts\dist\LotusSound`).
- Não verificado: instalar/desinstalar pelo instalador, atualização de verdade (sem repositório), idioma trocado pela tela e reaberto.

## Estado em 20/12/2026 — troca sem mostrar o Realtek

- `ConsoleCloak`: ao abrir o Realtek Audio Console para a troca, a janela vira transparente (camada com alfa 0, cliques passam), sai da barra de tarefas e o foco volta para o programa anterior (ex.: o jogo). Não minimiza (minimizado o console não mostra as listas). Achado por `FindWindow` a cada 15 ms.
- Provado no PC real (`ConsoleHiddenHardwareTests`, nada muda): leitura e "aplicar o que já está escolhido" com o console escondido; 2 de 230 amostras de 5 ms viram a janela antes de esconder (~10 ms no começo), foco voltou, console fechado no fim.
- Troca real (José autorizou, 20/12): aprendeu em 9,9 s, caixa e fone trocados e conferidos (2,8 s cada), terminou como estava (fone); 3 de 793 amostras viram a janela (alguns ms em cada abertura).
- Console escondido some da lista do UI Automation: fechar e achar pela janela (`FindWindow` + `WM_CLOSE`); console esquecido escondido por uma execução anterior é fechado antes de abrir de novo.
- Lição: testes que mexem no console ficam na coleção `RealtekConsole` (o xUnit rodava duas classes ao mesmo tempo e uma atrapalhava a outra).

## Estado em 20/12/2026 (noite) — desconexões e idioma conferidos

- Saúde: checagem "desconexões frequentes" agora real. `DisconnectWatcher` (Core) conta quedas (saída ativa que some/desplugada, conector com detecção que perde o plugue) por eventos do Windows enquanto o app está aberto ou na bandeja; quedas até 15 s depois de uma troca do próprio Lotus Sound não contam. Guardado em `events_log` (source `disconnect`, 30 dias). 5 ou mais em 24 h = AVISO; sem dados = NÃO VERIFICADO.
- Idioma: teste de tela escolhe English, fecha, abre sem `--lang` e confere as abas em inglês.
- Prova: 120 de 120 unitários; 10 de 10 de tela (prints em `artifacts\ui-tests\2026-12-20_190621`).
- Não verificado: queda real de cabo ou Bluetooth.

## Estado em 24/12/2026 — 0.9.1 Beta publicado no GitHub

- Repositório **público** `JoeAfricano/lotus-sound` (José escolheu público). `LotusSoundRepository` preenchido; CI pronto em `.github/workflows/ci.yml` mas **fora do GitHub**: o token do `gh` não tem o escopo `workflow` (José precisa rodar `gh auth refresh -s workflow`; depois commitar o arquivo e pôr o selo do CI no README).
- Visual novo (tokens em `App.xaml`: `PagePanelStyle`, `CardStyle`, `HeroCardStyle`, `IconTileStyle`, `EyebrowStyle`, `CardTitleStyle`; um rosa só, superfícies lisas, cantos 12/10).
- Atualização automática: `Updater` (App) procura 8 s depois de abrir, no máx. 1x a cada 20 h (`updates.autocheck`, ligado), barra "Atualizar agora"; `updates.autoinstall` desligado por padrão; instalador roda com `/SILENT /relaunch=1` só se o SHA-256 bater. Testes de tela (áudio falso) não têm repositório.
- Público geral: Início "Tocar em" lista todas as saídas ativas (caixa/fone ensinados primeiro); missão: passo 3 já vale com dispositivos separados; "pular" para fone USB/Bluetooth (`home.mission.skipped`).
- Ajuda ganhou "Como funciona" (6 cartões + promessa de segurança), aberta por padrão.
- Equalizador: galeria de presets com ícone e mini-curva (`PresetLook`); 12 presets (novos: Passos forte, Aventura, Corrida, Música, Menos chiado, Caixinhas pequenas).
- Correções da revisão: `CoreAudioChangeSource` com contagem de usuários; timeout da troca vira falha; `.sha256` precisa ter o nome do instalador; downloads com tempo maior.
- Testes de tela usam `tests/LotusSound.UiTests/Fixtures/reference-pc-two-outputs.json` (PC de referência + Steam ativo). `Retry` ignora elemento que some no meio da leitura.
- Lição: `Border` não aparece no UI Automation; dê o AutomationId a um texto dentro dele.
- Prova: 122 de 122 unitários; 10 de 10 de tela (prints em `artifacts\ui-tests\2026-12-24_210838`).
- Não verificado: atualização de verdade de uma versão para outra (só existe esta release), instalar pelo instalador.

## Estado em 24/12/2026 (noite) — M12 Motor de som próprio (Experimental, 0.9.2 não publicada)

- José trocou o Equalizer APO pelo **motor próprio** (`src/LotusSound.Engine`, C++17, sem código GPL): APO de efeito de saída (EFX) depois do Realtek, `{6F3A5C1E-6B0D-4C4B-9C2E-5A1F0E7D3B21}`, com agregação COM (o audiodg exige). Equalizador até 16 bandas, pré-amplificação, equilíbrio, mono, inverter lados, liga/desliga; um arquivo por saída em `C:\ProgramData\LotusSound\engine\{GUID}.txt` (ou `default.txt`); `status-{GUID}.txt` a cada 2 s prova que o som passa pelo EQ. Build: `src\LotusSound.Engine\build.cmd` (VS Build Tools C++ instalados).
- `EngineSetup.exe install|remove {guid}` (admin): copia/registra, liga `DisableProtectedAudioDG=1`, guarda os valores antigos em `backup-{guid}.txt`, lê de volta, reinicia o serviço de som. `remove` restaura byte a byte; só tira a DLL e o valor global na **última** saída (outra saída com motor continua funcionando); limpa cópias `.old-*` e arquivos do motor.
- App: `SwitchingApoHost` (motor se instalado, ou se o Equalizer APO não existe), `EngineHost`, `EngineSetupRunner` (auxiliar elevado, comandos `engine-install`/`engine-remove`). Equalizador ganhou Instalar/Remover (com confirmação), "Ajustes de canal" (equilíbrio, mono, inverter) e o "Som passando pelo EQ" vira OK de verdade.
- Prova: motor 23 de 23 (harness C++); unitários 149 de 149; telas 11 de 11 (`artifacts\ui-tests\2026-12-24_233255`); som real 2 de 2 (`HARDWARE_ENGINE={guid}`: corte de 2 kHz ouvido, A/B, desligar, -60 dB). 3 ciclos remover/instalar: registro igual ao original byte a byte.
- Tarefas agendadas de teste (`tools\Engine-DevTasks.ps1`, criadas com autorização do José) rodam o EngineSetup sem aviso; **apagar no fim** com `-Remove`.
- Instalado no PC (25/12, José autorizou) pelo instalador 0.9.2: app em `%LOCALAPPDATA%\Programs\Lotus Sound\app`, motor na saída Alto-falantes. Atalhos da área de trabalho e do menu Iniciar agora apontam para esta cópia (a cópia manual em `%USERPROFILE%\Programas\Lotus Sound` ficou sobrando). Corrigidos na instalação real: o instalador não achava o .NET 10 (a chave fica na visão 32 bits do registro, `HKLM32`; a 0.9.1 publicada tem esse bug) e o app empacotado não abria (o enxugamento tirava `Microsoft.UI.Xaml.Phone.dll`, que as abas usam). O motor agora compila igual byte a byte (`/Brepro`), para a atualização só pedir administrador quando o motor mudar de verdade.
- Lição: sempre rodar os testes de tela na pasta empacotada (`Run-UiTests.ps1 -App artifacts\dist\LotusSound\LotusSound.App.exe`) depois de mexer no que o instalador leva.
- Lição: testes de hardware que tocam e escutam a mesma saída ficam na coleção `Speakers` (rodando juntos, um ouvia o EQ do outro).
- Instalador único (25/12, pedido do José): a tarefa "engine" (marcada) roda `EngineSetup install default` (saída padrão atual) com um aviso de administrador só nesse passo; o app continua por usuário. Atualização silenciosa nunca traz aviso novo: só renova um motor já instalado (SHA-256 da DLL diferente). Desinstalar roda `EngineSetup remove all` (todas as saídas voltam pelo backup). `Build-Installer.ps1` compila o motor antes e mantém a pasta `engine`.
- Não verificado: Instalar/Remover pelo botão do app com o aviso de administrador real; motor em duas saídas de verdade (só simulado); fone USB/Bluetooth.

## Estado em 25/12/2026 — 0.9.2 Beta publicado

- Release `v0.9.2-beta` (PR #1, merge `af3d1b7`) com instalador único (app + motor) e `.sha256` conferido baixando de volta.
- Atualização no estilo do Lotus: procura ao abrir e a cada 12 h (laço de 30 min que só lê a configuração), ponto na aba Configurações, barra "Atualizar agora" + "Ver novidades", notas da versão em Configurações, "Instalar sozinho" com aviso de 20 s, "Depois", e nunca com jogo em tela cheia (`SHQueryUserNotificationState`). Versão mostrada como "0.9.2 Beta" (`DisplayTag`). Testar o fluxo sem instalar: instância de dev com `LOTUSSOUND_PRETEND_VERSION=0.9.0` (a instância de dev nunca roda o instalador).
- `tools\Engine-DevTasks.ps1` e `.github/` ficaram fora do commit (ferramenta local de teste; CI espera o escopo `workflow`).
- Pendente: apagar as tarefas agendadas de teste (`tools\Engine-DevTasks.ps1 -Remove`, admin) e a cópia antiga em `%USERPROFILE%\Programas\Lotus Sound` (esperando o José).

## Instalado no PC (19/12/2026)

- Cópia Release em `%USERPROFILE%\Programas\Lotus Sound` (cópia da saída de build `src\LotusSound.App\bin\x64\Release\...\win-x64`; `dotnet publish` não leva o `LotusSound.App.pri`/`.xbf`, por isso copiar a saída do build). Atalhos na área de trabalho e no menu Iniciar (`tools\Install-StartMenuShortcut.ps1`, rodado no terminal do José porque o menu Iniciar fica em %APPDATA%).
- Dados do app continuam em `%LOCALAPPDATA%\LotusSound` (o ensino da troca vale para a versão instalada).

## Pendências
- Repositório GitHub: NÃO criar por enquanto (José, 19/12/2026: primeiro deixar o app usável). Quando criar: preencher `LotusSoundRepository` e publicar o instalador + `.sha256` na release.
- Ver ao vivo as animações e o arrastar do mouse (só testes automáticos e prints até agora).
- Logo final e ícone (`docs/brand/logo`).
- Não verificados no M0: textos em inglês na tela (só teste automático), troca de seção com animações do Windows desligadas.

## Próximo marco
- **Ensinar de novo** a troca caixa/fone com o driver 6.0.9971.1 (precisa do José no PC) e conferir se o console novo mantém a mesma página e listas.
- **M5 parte 2**: travar saída padrão (desligado por padrão), trocar o atalho, iniciar com o Windows; atalho rápido Fone ⇄ Caixa no Início. Depois M6 Mixer.
- Avisar o José na conversa antes de qualquer aviso de administrador/permissão (ele costuma estar longe do PC).
- Gravar registro / reiniciar dispositivo continua exigindo autorização explícita do dono.

## Comandos
Ver `docs/build.md`. Resumo: `dotnet build LotusSound.slnx -c Debug -p:Platform=x64`; `dotnet test LotusSound.slnx -c Debug -p:Platform=x64`; `tools\Run-UiTests.ps1`.

## Lições
- Rode `dotnet test tests/LotusSound.Tests -c Debug -p:Platform=x64` **sem** `--no-build`: o build da solução sai em `bin\x64\Debug` e o `--no-build` pode testar uma dll velha (aconteceu em 19/12: 2 testes de abas quebrados passaram despercebidos).
- PowerShell 5.1: `Get-Content`/`Set-Content` estragam acentos em arquivos UTF-8 sem BOM. Para editar arquivos com acentos, use a ferramenta Edit ou `[IO.File]::ReadAllText(..., UTF8)`.
- Comentário XML não pode conter `--` (quebra o .csproj).
- Testes FlaUI: no `finally`, não chame `WaitWhileMainHandleIsMissing` depois de fechar o app — a exceção esconde o erro real.

---
## 1. O projeto

Você me ajuda a desenvolver o **Lotus Sound**, um aplicativo nativo para Windows, separado do Lotus, que **entende o que está conectado no áudio do PC, faz o som sair onde o jogador quer, equaliza e explica problemas**, feito para **jogadores de PC leigos em áudio**.

- Repositório: [link do GitHub]. Licença: MIT (confirmar antes do primeiro commit).
- Responda sempre em **português do Brasil**, simples e direto.
- Código, nomes de classes e mensagens de commit em **inglês**. Interface e documentação em **pt-BR, com tradução en-US**.

### 1.1 Decisões já tomadas pelo dono do produto (valem até ele mudar)
- Nome: **Lotus Sound**. Identidade visual Lotus.
- A v1 foca **somente na saída de som**. Microfone fica para depois.
- **Equalizer APO entra na v1.**
- **Redução de ruído não entra.**
- **Nenhuma ponte/integração com o Lotus por enquanto.**
- O dono do projeto **não usa o painel frontal**: o caso dele precisa ser resolvido só com o painel traseiro (seção 7.2).
- A opção de criar um driver de áudio virtual próprio (estilo SteelSeries Sonar) foi descartada por enquanto.

Não volte a sugerir algo recusado acima, a menos que eu peça.

---

## 2. Como trabalhar comigo

- Sou o dono do produto, não programador de ofício. Explique o **resultado primeiro**, em linguagem simples; detalhe técnico só se ajudar.
- **Sempre mostre prova**: testes passando (unitários e de tela, no formato "X de Y"), prints das telas e um relatório curto do que foi feito e do que **não** foi verificado.
- Em trabalhos longos, mande notas curtas de progresso e me pergunte quando houver escolha de design (com opções e uma recomendação).
- Não termine até implantar tudo o que eu pedi; se algo ficar de fora, diga claramente.
- Prefira **continuar o que existe** a reescrever; reaproveite serviços e padrões já presentes (inclusive os do Lotus).
- Eficiência: uma sessão, sem agentes auxiliares, um build e um teste por item. Gaste o mínimo de recursos.
- Mantenha um **CLAUDE.md** com estado atual, decisões, pendências e lições, atualizado ao fim de cada entrega.
- Nunca declare algo pronto sem ter compilado, testado e verificado.

Antes da primeira linha de código:
1. Se o repositório do Lotus estiver acessível (ex.: `C:\Projetos\Lotus\Lotus.slnx` — confirme o caminho real), leia-o para copiar as **convenções reais**: estrutura, DI, MVVM, logging, SQLite, temas, `Strings.resx`, `Directory.Build.props`, instalador, atualização, testes de tela e ADRs.
2. Se o Lotus não estiver acessível, siga este documento e registre em `docs/adr/ADR-000-ausencia-do-lotus.md` que as convenções foram inferidas daqui.
3. Leia este documento inteiro.

---

## 3. Segurança do trabalho (backup e publicação)

- Antes de mexer: backup pronto (branch `backup/<nome>-<data>` + `git stash create/store`, sem descartar arquivos locais).
- Teste na própria pasta do projeto, sem criar cópias.
- Um branch novo por correção. Mudanças grandes ficam em branch separado e só saem quando funcionam por completo.
- **Publicar, instalar ou mudar algo no meu PC só quando eu pedir com todas as letras.** Isso inclui: gravar registro, reiniciar dispositivo de áudio, mexer na configuração do Equalizer APO e trocar a função dos conectores na máquina real fora de um teste que eu autorizei. Você pode fazer merge dos seus próprios PRs de trabalho que eu pedi, depois de conferir.
- O GitHub mostra só trabalho final: itere no branch, me mostre aqui e abra um PR quando estiver pronto.
- A cada publicação: README, CHANGELOG e notas da release atualizados (notas descrevem resultados de forma geral, sem detalhe de teste); versão incrementada; commit só com os arquivos daquela entrega; instalador + arquivo `.sha256`.
- Funções novas e pouco testadas vão marcadas como **Experimental** / **Em desenvolvimento**.

---

## 4. Regras do produto (não negociáveis)

1. **Nada muda no sistema sem o usuário confirmar**, e tudo pode ser desfeito. Abrir ou analisar nunca altera nada.
2. **Sem números inventados**: nenhum ganho prometido. Áudio não dá FPS. O que não foi medido aparece como **"indisponível"** ou **"não verificado"**.
3. **Leve**: timers, medidores e animações só enquanto a tela está visível; respeitar "animações desligadas" do Windows. O único modo residente permitido é o **Modo bandeja** (seção 7.3), que é **opcional**, explicado ao usuário e funciona por **eventos**, não por varredura pesada.
4. **Segurança**: só executa o que o projeto prevê; downloads só de fonte oficial, conferindo SHA-256; nunca pede senhas; administrador (UAC) só quando o usuário aceita, para uma ação específica, uma única vez.
5. **Telas bonitas e intuitivas**: identidade visual própria, cartões, uma ação principal por cartão, textos curtos com o efeito real em uma linha.
6. Opções arriscadas vêm **desligadas por padrão**.
7. Nada de conteúdo pirata ou burla de proteção.
8. Princípios herdados do Lotus:
   - **NÃO REMOVA FUNCIONALIDADES. NÃO ACHATE O PROGRAMA.**
   - **NÃO MOSTRAR FALSO SUCESSO.** Toda ação tem verificação posterior.
   - Estados padronizados para qualquer verificação: `OK`, `AVISO`, `FALHA`, `NÃO VERIFICADO` (com motivo; "indisponível" é um motivo de `NÃO VERIFICADO` quando o hardware não repassa o dado).
   - Ciclo de qualquer alteração: **Detectar → Entender → Recomendar → Aplicar → Confirmar → Medir → Comparar → Reverter**, com estado **ANTES/DEPOIS** registrado.
   - Interface **sem excesso de abas**; abas novas só se forem necessárias.
   - Identidade: escura, premium, minimalista, futurista, referências japonesas sutis, **sempre rosa/rosé/magenta, nunca roxo**.
