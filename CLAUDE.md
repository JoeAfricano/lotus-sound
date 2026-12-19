# Lotus Sound — instruções do projeto

Fonte de verdade: `docs/PROMPT_MESTRE.md`. As seções 1 a 4 estão copiadas abaixo. Responda em português do Brasil.
Projeto em `C:\Projetos\Lotus Sound`. O Lotus (`C:\Projetos\Lotus`) é **somente leitura**: só para copiar convenções.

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
## Pendências
- Repositório GitHub: NÃO criar por enquanto (José, 19/12/2026: primeiro deixar o app usável).
- Logo final e ícone (`docs/brand/logo`).
- Não verificados no M0: textos em inglês na tela (só teste automático), troca de seção com animações do Windows desligadas.

## Próximo marco
- **M3 — Spike Realtek**: só com autorização explícita do dono, no PC dele. Sem código de produção até concluir com evidências.
- M3 (spike Realtek) e qualquer gravação de registro/reinício de dispositivo exigem autorização explícita do dono.

## Comandos
Ver `docs/build.md`. Resumo: `dotnet build LotusSound.slnx -c Debug -p:Platform=x64`; `dotnet test LotusSound.slnx -c Debug -p:Platform=x64`; `tools\Run-UiTests.ps1`.

## Lições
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
