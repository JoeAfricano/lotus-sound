# LOTUS SOUND — PROMPT MESTRE (v1)

> Cole este documento na raiz do novo repositório como `docs/PROMPT_MESTRE.md` e use as seções 1 a 4 também no `CLAUDE.md` (instruções do projeto). Ele é a fonte de verdade do projeto. Se algo aqui conflitar com o código existente do Lotus, **o padrão do Lotus vence** e a divergência é registrada em um ADR.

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

---

## 5. Escopo

### 5.1 Problema principal (teste de aceitação número 1)
PC do dono do projeto, áudio Realtek onboard, **somente painel traseiro**:

| Conector traseiro | Função no Realtek Audio Console | O que está ligado |
|---|---|---|
| Azul | Saída do alto-falante frontal | Caixa de som |
| Verde | Fone de ouvido | Fone de ouvido |
| Rosa | Entrada de linha | — |

Para o fone (verde) funcionar, ele precisa abrir o Realtek Audio Console e **trocar a função do conector azul para outra coisa**; para voltar à caixa, desfaz. O Windows vê tudo como **um único dispositivo de reprodução**, então trocar o dispositivo padrão do Windows não resolve.

**Meta: um botão `Fone ⇄ Caixa` (e um atalho de teclado) que faz essa troca sem o usuário abrir o Realtek e sem usar o painel frontal.** Estratégia na seção 7.2.

### 5.2 Dentro da v1
- Assistente de Conexões com detecção de conectores e o caso Realtek traseiro.
- Troca rápida de saída (botão, atalho global, Modo bandeja, confirmação).
- Mixer por aplicativo com grupos automáticos (Jogo, Chat, Mídia, Sistema, Outros) e **ChatMix sem driver**.
- Roteamento de aplicativo para dispositivo.
- Regras automáticas e perfis.
- **Equalizador via Equalizer APO** (paramétrico, presets PT-BR, preset por jogo, importação AutoEq, comparação A/B com volume igualado, vigia do APO).
- Diagnóstico com laudo.
- Conforto: anti-standby de caixas (desligado por padrão) e aviso de tempo em volume alto (estimativa, sem caráter médico).
- Gamificação: Saúde do Áudio, missões, conquistas locais, minijogos de calibração.

### 5.3 Fora da v1
- Qualquer recurso de **microfone**.
- **Redução de ruído** de qualquer tipo.
- **Integração com o Lotus** (nenhum named pipe nesta versão).
- Driver de áudio virtual próprio, mix separado para streaming, EQ diferente por aplicativo no mesmo dispositivo.
- Telemetria, contas, anúncios.

---

## 6. Arquitetura

### 6.1 Tecnologias
- **C#**, **.NET 10**, app **x64**, **WinUI 3** (Windows App SDK), **MVVM** com `CommunityToolkit.Mvvm`, **injeção de dependência** (`Microsoft.Extensions.Hosting`).
- **SQLite** (mesma biblioteca do Lotus).
- Logging igual ao Lotus, **sempre ligado**, registrando arquivo e linha dos erros.
- Áudio: **Core Audio APIs**. Pode usar `NAudio.CoreAudioApi` para MMDevice, sessões e medidores, e **interop COM próprio com `[GeneratedComInterface]`** para DeviceTopology (`IKsJackDescription`, `IKsJackDescription2`), `IPolicyConfig` e `IAudioPolicyConfigFactory`.
- Testes: xUnit (ou o do Lotus); testes de tela com **FlaUI / UI Automation por `AutomationId`**.

### 6.2 Camadas (as mesmas que funcionaram no Lotus)
```
LotusSound.slnx
Directory.Build.props                  ← versão em um só lugar
├─ src/
│  ├─ LotusSound.Core/                 Regras de negócio e ViewModels, sem depender do Windows
│  │   ├─ Domain/  Rules/  Eq/ (matemática de filtros, parser AutoEq, gerador de config APO)
│  │   ├─ Health/  Journal/  ViewModels/  Abstractions/ (interfaces dos serviços)
│  ├─ LotusSound.Infrastructure/       Tudo que toca o sistema
│  │   ├─ Audio/      (endpoints, conectores, sessões, padrão, roteamento, eventos)
│  │   ├─ Vendors/Realtek/ (aprender, aplicar, verificar, reverter)
│  │   ├─ EqualizerApo/ (detecção, escrita de config, vigia)
│  │   ├─ Data/       (SQLite, migrações, repositórios)
│  │   ├─ Http/       (AutoEq e atualização, com cache ETag e SHA-256)
│  │   └─ Elevation/  (cliente do auxiliar elevado)
│  ├─ LotusSound.App/                  Telas WinUI 3, navegação, temas, bandeja, recursos de texto
│  │   └─ Strings/ Strings.resx + Strings.en-US.resx
│  └─ LotusSound.Elevated/             Auxiliar mínimo que roda com UAC para comandos fechados (seção 6.5)
├─ tests/
│  ├─ LotusSound.Tests/                Unitários (Core e Infrastructure com fakes)
│  ├─ LotusSound.UiTests/              FlaUI contra instância `--dev-instance`
│  └─ LotusSound.HardwareTests/        Só rodam com HARDWARE=1
└─ docs/  (um arquivo por área: PROMPT_MESTRE.md, adr/, research/, checklists/, build.md…)
```
Regras: `Core` não referencia nada do Windows; `App` só usa interfaces do `Core`; nada de lógica em code-behind.

### 6.3 Textos e idiomas
- Todos os textos em `Strings.resx` (pt-BR) + `Strings.en-US.resx`. **Teste automático** confere que toda chave existe nos dois.

### 6.4 Instalação, dados e atualização
- Instalação **por usuário, sem administrador**. Dados em `%LOCALAPPDATA%\LotusSound`.
- Atualização automática pelo **GitHub Releases**, conferindo **SHA-256**, com cache **ETag** nas consultas (evitar estourar o limite da API).
- Comandos de build, teste e instalador documentados no `CLAUDE.md` e em `docs/build.md`.

### 6.5 Auxiliar elevado (LotusSound.Elevated)
Iniciado com `runas` só quando o usuário confirma uma ação específica que exige administrador. Aceita **apenas** estes comandos, recebidos por arquivo JSON temporário com caminho e hash validados:
- `restart-audio-device <instanceId>`
- `backup-registry <chaves>` / `apply-registry-diff <arquivo>` — somente chaves do dispositivo de áudio identificado (seção 7.2)
- `write-apo-config <arquivo>` — somente dentro da pasta de configuração do Equalizer APO, se ela não for gravável pelo usuário
Qualquer outro comando é rejeitado e registrado.

### 6.6 ADRs iniciais
- `ADR-001` Stack e camadas (espelhando o Lotus).
- `ADR-002` APIs não documentadas do Windows: isoladas atrás de interfaces, detecção de versão, fallback e **verificação por leitura de volta**.
- `ADR-003` Caso Realtek traseiro: "ensinar e repetir" em vez de valores fixos.
- `ADR-004` Equalizer APO: nunca instalar silenciosamente; escrever só o próprio arquivo; Equalizer APO é GPL v2 — não incorporar código dele, apenas gerar configuração.
- `ADR-005` Elevação pontual pelo auxiliar.
- `ADR-006` Modo bandeja: o que fica residente, por quê, e como é mantido leve.

### 6.7 Licenças e referências
Pode estudar EarTrumpet, SoundSwitch, Earmark, AutoEq e Equalizer APO, mas **não copie código de projetos GPL**. Registre em `docs/research/referencias.md` o que foi consultado e a licença. Dados do AutoEq: verificar licença antes de embutir.

---

## 7. Módulos da v1

### 7.1 Início — "Painel ao vivo"
- Ilustração do gabinete (traseira por padrão, frontal opcional) com os conectores **nas cores reais** reportadas pelo Windows. Conector com algo plugado acende em rosé; sem detecção, mostra "?" discreto.
- Cartão **Saída atual** com o alvo ativo e o botão **Fone ⇄ Caixa**. O visual só muda **depois** da verificação.
- Medidores por grupo (Jogo, Chat, Mídia), só enquanto a tela está visível.
- **Saúde do Áudio** (0–100) com missões pendentes.

### 7.2 Conexões — "Assistente de Conexões" (prioridade máxima)

#### Detecção
1. Enumerar endpoints de reprodução e, via DeviceTopology, os conectores de cada um: cor, local (traseiro/frontal), tipo, canais, plugado e se há **detecção de presença**. Sem detecção, "plugado" não vale como verdade: `NÃO VERIFICADO`. Leituras impossíveis são ignoradas e registradas (sensores podem mentir).
2. Montar o mapa físico; permitir escolher um **layout de painel** (3 conectores, 6 conectores, com óptico…) se o desenho automático não bater.
3. Perguntar de forma interativa: o usuário **arrasta ícones** de Caixa, Fone, Headset ou Nada para cada conector.
4. Classificar:
   - **Caso A — dispositivos separados**: a troca é só o padrão do Windows (7.3).
   - **Caso B — mesmo dispositivo (caso do dono do projeto)**: a troca precisa mudar a função dos conectores no driver.
   - **Caso C — sem detecção**: segue pelas respostas do usuário, tudo como `NÃO VERIFICADO`.
5. Explicar em uma frase: "Seu fone e sua caixa estão no mesmo dispositivo de som. O Windows não consegue escolher entre eles; quem decide é o driver da Realtek."

#### Solução principal para o Caso B: "Ensinar e repetir" (Experimental)
A Realtek não documenta onde guarda a função dos conectores, e isso muda entre versões do driver. Então o app **aprende no próprio PC**:

1. **Identificar o driver**: confirmar Realtek (provedor, hardware id `HDAUDIO\FUNC_01&VEN_10EC…`), versão, UAD/HDA.
2. **Spike obrigatório antes do código de produção** (`docs/research/realtek-retasking.md`), feito com a minha autorização no meu PC: descobrir onde a mudança feita no Realtek Audio Console fica gravada (chaves sob a classe de mídia do dispositivo, `HKLM\SYSTEM\CurrentControlSet\Control\Class\{4d36e96c-e325-11ce-bfc1-08002be10318}\<índice>\…`, e/ou serviço e arquivos da Realtek) e se ela tem efeito ao reaplicar e reiniciar o dispositivo — ou se o serviço da Realtek só lê ao iniciar e precisa ser reiniciado. **Não chute chaves. Meça.**
3. **Modo aprendizado** (uma vez): snapshot das chaves do dispositivo → "deixe o Realtek como você usa a **caixa**" (o app pode abrir o console) → snapshot "Estado Caixa" → o mesmo para "Estado Fone" → o app calcula a diferença e mostra quantos valores mudaram. Se nada mudou, o método não serve para esse driver → alternativas abaixo.
4. **Aplicar**: o botão grava só a diferença aprendida via auxiliar elevado e reinicia o dispositivo de áudio (o som corta 1–3 s; avisar na primeira vez).
5. **Confirmar** (nunca pular): reenumerar e comparar com a assinatura gravada no aprendizado. Bateu → `OK`. Não bateu → **reverter automaticamente** e mostrar `FALHA` com a evidência. Oferecer som de teste e a pergunta "Você ouviu no lugar certo?".
6. **Reverter**: backup completo das chaves antes da primeira gravação, pelo OperationJournal.
7. **Proteções**: driver mudou de versão → aprendizado vira `NÃO VERIFICADO` e pede para reaprender; no máximo uma troca a cada 5 s; nunca gravar fora das chaves do dispositivo identificado; identificar o dispositivo pelo conteúdo (hardware id, instância, nome, vizinhos), não só pelo índice da chave.

#### Alternativas, se "ensinar e repetir" não funcionar
Cartões do mais simples ao mais trabalhoso, com prós e contras:
- **Automação do Realtek Audio Console** (Experimental): UI Automation mudando a função do conector como o usuário faria. Frágil; só com consentimento e com a mesma verificação.
- **Driver genérico do Windows** (avançado, reversível): há relatos de que ele separa as saídas. O app só orienta e registra a versão atual para voltar; **nunca troca driver sozinho**.
- **Dispositivo USB separado** (adaptador ou fone USB).
- **Painel frontal + "dois fluxos simultâneos"** no Realtek: só como opção para outros usuários.

#### Critérios de aceite
- No PC de referência, depois do aprendizado, `Fone ⇄ Caixa` alterna **sem abrir o Realtek**, com verificação `OK` e reversão funcionando.
- Em PC sem Realtek ou sem detecção, o assistente não quebra, não inventa estado e explica o que dá para fazer.

### 7.3 Troca rápida e Modo bandeja
- Lista de alvos configurável. Um "alvo" pode ser um dispositivo do Windows **ou** um estado de conectores aprendido (7.2).
- **Modo bandeja (opcional, desligado até o usuário ativar no assistente inicial)**: ícone na bandeja, atalho global (padrão `Ctrl+Alt+F12`, configurável), regras automáticas e "travar saída padrão". Funciona por **eventos** (`IMMNotificationClient`, foco de janela); varredura de processos a cada 2 s **só se houver regra que dependa de processo**. Sem medidores, sem animações enquanto nenhuma tela está aberta. Documentar consumo de RAM/CPU medido no ADR-006.
- **Confirmação da troca**: por padrão, um **som curto** no novo dispositivo. O aviso visual por cima da tela (OSD) é **opcional e desligado por padrão**, porque overlays por cima do jogo podem causar travadas (quebram o "direct flip"); quando ligado, não aparece se houver jogo em tela cheia.
- **Travar saída padrão** (desligado por padrão): se o Windows trocar sozinho (ex.: monitor HDMI ligado), o app volta para o escolhido e registra quantas vezes aconteceu.

### 7.4 Mixer
- Sessões agrupadas automaticamente em **Jogo, Chat, Mídia, Sistema, Outros** (lista editável + heurística de pastas da Steam/Epic/GOG); mover app de grupo vira regra salva.
- Volume e mudo por app e grupo; medidores ao vivo só com a tela visível.
- **ChatMix sem driver**: controle de −100 (só jogo) a +100 (só chat), curva perceptual; centro mantém os volumes originais; volumes originais guardados para restaurar. Tooltip explica que funciona por programa, não separa sons dentro do mesmo app.
- Rotear app para dispositivo (API não documentada isolada, com leitura de volta). Como o Windows nem sempre reaplica a preferência salva ao iniciar, o app **reaplica** quando a sessão aparece (se o Modo bandeja estiver ligado).

### 7.5 Equalizador (Equalizer APO)
**Detecção**
- Verificar instalação, versão e **em quais dispositivos** o APO está registrado. Método descoberto no spike `docs/research/apo-deteccao.md`, estudando a documentação e o código do APO. **Não chutar chaves.**
- Verificar se os aprimoramentos de áudio do dispositivo estão ligados (o APO depende disso).
- Se não estiver instalado: cartão explicando o que é e link para o **site oficial**. **Nunca instalar silenciosamente.**

**Escrita**
- O app escreve **apenas** `config\LotusSound.txt` e adiciona **uma** linha `Include: LotusSound.txt` ao `config.txt`, com backup ANTES/DEPOIS. Se a pasta ainda não existir (APO nunca aberto), criar o que falta em vez de falhar.
- Condições `Device:` para o preset valer só no dispositivo escolhido.
- Escrita atômica (temporário + renomear). Confirmar no spike se o APO relê o arquivo sozinho; se só ler ao iniciar, documentar e orientar.
- Pasta não gravável → auxiliar elevado.

**Editor**
- Paramétrico de até 10 bandas (Peaking, LowShelf, HighShelf, LowPass, HighPass; 20–20.000 Hz; −15 a +15 dB; Q 0,3–10).
- Curva de resposta calculada no Core (biquads do "Audio EQ Cookbook"/RBJ). Arrastar pontos muda frequência e ganho; roda do mouse muda Q.
- **Preamp automático anti-distorção** = −(maior ganho positivo), com ajuste manual.
- Presets PT-BR: `Neutro`, `Passos (FPS competitivo)`, `Cinema`, `Voz clara`, `Graves`, `Noite (volume baixo)` — descrição curta, sem promessa numérica.
- **Preset por jogo** (via regras) e volta ao padrão quando o jogo fecha.
- **Importar AutoEq** (`ParametricEQ.txt`: linhas `Preamp:` e `Filter N: ON PK Fc … Gain … Q …`), validar e mostrar a curva antes de aplicar. Download sob demanda só de fonte oficial, commit fixado, SHA-256 registrado, com cache e o app funcionando sem internet.
- Exportar/importar presets em `.lotussound-eq` (JSON).

**Comparação A/B honesta**
- Segurar para comparar com **volume igualado** (loudness aproximado da curva em bandas de 1/3 de oitava com peso de ruído rosa, compensado no preamp durante a comparação). Explicar por que isso importa.

**Vigia do APO**
- Ao abrir o app e quando a build do Windows mudar: APO instalado, registrado no dispositivo, aprimoramentos ligados, `Include` presente, arquivo válido.
- Spike: dá para confirmar que o processamento está **ativo de verdade** (ex.: loopback de sinal de teste + comparação espectral)? Se não, mostrar `NÃO VERIFICADO` com a explicação, **nunca** "EQ ativo".
- Quebrou depois de atualização do Windows → cartão `AVISO` com passo a passo.

### 7.6 Automação (Regras e Perfis)
- Gatilhos: app iniciou/fechou; entrou/saiu do primeiro plano; dispositivo conectou/desconectou; conector plugado/desplugado (com detecção); padrão do Windows mudou; perfil ativado.
- Ações: ativar alvo de saída; definir padrão por função; rotear app; volume de app/grupo; preset de EQ; ativar perfil.
- Motor no Core, **testável sem Windows**: prioridade, debounce (1,5 s), proteção de laço (no máximo 5 execuções da mesma regra por minuto; acima disso pausa com `AVISO`), registro de cada execução.
- Perfis prontos e editáveis: **Jogar**, **Trabalhar**, **Filme**. Exemplos prontos **desligados**.
- Regras só rodam com o Modo bandeja ligado; a tela explica isso.

### 7.7 Saúde (Diagnóstico + gamificação)
Checagens (cada uma com evidência bruta, explicação leiga e ação sugerida):
1. Conectores de saída no mesmo dispositivo (Caso B) e estado do aprendizado.
2. Fone Bluetooth em perfil de chamada (Hands-Free) com saída estéreo disponível → `AVISO`: o perfil de chamada reduz a qualidade e vira mono.
3. Taxas de amostragem diferentes entre as saídas usadas → `AVISO` informativo.
4. Aprimoramentos desligados no dispositivo com APO → `FALHA` para o EQ.
5. Padrão do Windows trocado sozinho nas últimas 24 h.
6. Dispositivo desconectando com frequência.
7. Áudio espacial: ler estado se houver forma suportada; senão `NÃO VERIFICADO` com atalho para a configuração do Windows.
8. Modo exclusivo permitido/bloqueado (informativo).

Laudo exportável em **HTML** (identidade Lotus) e **JSON**: data, versão do app, build do Windows, versões de driver e cada checagem.

### 7.8 Conforto
- **Anti-standby** (desligado por padrão, exige Modo bandeja): sinal inaudível de baixíssima amplitude a cada N minutos. Avisar que algumas caixas ignoram; só marcar como funcionando se o usuário confirmar.
- **Tempo em volume alto**: estimativa pelo volume do sistema e tempo de uso; deixar claro que não mede decibéis. Aviso gentil, configurável, sem linguagem médica.

### 7.9 Configurações
Idioma, Modo bandeja, iniciar com o Windows, atalhos, confirmação (som/OSD), travar saída, layout do painel, pasta de dados, exportar/importar, histórico de alterações, logs, sobre/licenças, atualização.
- **Desfazer** em cada tela desfaz **só a última mudança**.
- **Restaurar tudo** (separado, com confirmação explícita e lista do que será revertido) desfaz todas as alterações do Lotus Sound.

---

## 8. Gamificação (premium, não infantil)

- **Saúde do Áudio (0–100)**: só conta checagens `OK`/`AVISO`/`FALHA`; `NÃO VERIFICADO` não soma nem subtrai e aparece numa faixa "a verificar". Pesos documentados e testados (ex.: Caso B resolvido 25, EQ verificado 20, Bluetooth fora do modo chamada 15, padrão estável 15, sem desconexões 10, taxas alinhadas 5, aprimoramentos coerentes 10).
- **Missões** derivadas de problemas reais ("Ensine o Lotus Sound a trocar seus conectores", "Ative um preset para seu jogo favorito"), progresso "3 de 5".
- **Conquistas** locais e discretas (ex.: "Primeira troca sem abrir o Realtek", "Ouvido treinado").
- **Minijogos de calibração**:
  - "De onde veio o som?": esquerda/direita/centro no alvo atual; detecta canais invertidos ou saída mono.
  - Teste cego A/B (ABX): 8 rodadas com volume igualado; acertos e probabilidade de ter sido sorte (binomial); resultado honesto.

---

## 9. OperationJournal e dados

**operation_journal**: `id, created_at, module, kind, target, before_json, after_json, status (Pendente/Aplicado/Verificado/Falhou/Revertido), verification_state, evidence_json, reverted_at, error`.
- Gravar `Pendente` **antes** de aplicar. Ao abrir, se houver `Pendente` antigo (queda no meio), verificar o estado real e oferecer reverter.
- Fluxos que substituem arquivos do usuário (ex.: `config.txt` do APO): backup antes, desfazer depois e **aviso se o arquivo novo for menor que o antigo**.

**SQLite** (`%LOCALAPPDATA%\LotusSound\`): `settings`, `devices_seen`, `port_layout`, `port_declarations`, `output_targets`, `realtek_learned_states`, `rules`, `rule_runs`, `profiles`, `eq_presets`, `game_eq_bindings`, `diagnostic_runs`, `diagnostic_results`, `health_history`, `missions`, `achievements`, `operation_journal`, `events_log`. Migrações versionadas. Backups de registro e arquivos em `backups\` com SHA-256.

---

## 10. Interface e identidade visual

- Navegação (7 itens, nenhum a mais sem ADR): **Início · Conexões · Mixer · Equalizador · Automação · Saúde · Configurações**. Uma página por seção, **em cache**.
- Tokens (reutilize os do Lotus se existirem): fundo `#0B0A0C`, superfície `#151316`, superfície elevada `#1D1A1E`, borda `#2E262B`, texto `#F2ECEF`, texto secundário `#A89DA4`, rosé `#F2A7BE`, rosa `#E86A9E`, magenta `#E0408A`; estados OK `#5FD3A0`, AVISO `#F2C46B`, FALHA `#F06A6A`, NÃO VERIFICADO `#8C8389`. **Nenhum roxo/violeta**, inclusive em gradientes.
- Premium: Composition API, 60 fps, transições de 200–300 ms, brilho rosé só em estados ativos, gabinete vetorial nítido em qualquer DPI, microinterações ("aplicando…" → "verificado"; em falha, recuo e mensagem clara). Respeitar animações desligadas do Windows.
- Cartões com **uma ação principal** cada; efeito real em uma linha; termo técnico só com explicação ao passar o mouse.
- Acessibilidade: teclado completo, `AutomationId` e nome para o Narrador em todo controle (também usados nos testes de tela), contraste AA.

---

## 11. Lições técnicas do Lotus (aplicar desde o início)

**Estabilidade**
- Todo callback para a thread de tela (`DispatcherQueue.TryEnqueue`) passa por um helper com try/catch que registra "falhou em arquivo:linha". Exceção ali fecha o app sem rastro.
- Um cursor de mouse para a tela inteira; cursor por item travou o Lotus quando a página se refez sob o mouse.
- Chamadas COM de áudio com timeout, na thread correta, `HRESULT` traduzido para mensagem PT-BR.

**Memória e leveza**
- Timer que referencia a si mesmo cria ciclo invisível ao coletor: desligue o `Tick` e zere o campo no `Unloaded` real (`!IsLoaded`).
- Eventos de objetos de vida longa (serviços de áudio, notificações de dispositivo): ligar no `Loaded`, desligar no `Unloaded`.
- Listas ligadas a coleções de longa vida: soltar o `ItemsSource` ao sair da tela.
- Script de teste de vazamento (navega em loop e mede RAM); `dotnet-dump` + `gcroot` para achar quem segura memória. Medidores de áudio são o primeiro suspeito.
- Imagens e ícones de apps decodificados no tamanho certo.

**Windows e outros programas**
- Programas externos podem só ler configuração ao iniciar (Realtek, APO): confirmar no spike e, se for o caso, reiniciar o que for preciso, com confirmação.
- Programas externos podem não ter criado pastas/chaves ainda: criar o que falta em vez de falhar.
- Identificar dispositivos pelo conteúdo (hardware id, instância, nome, vizinhos), não só pelo caminho/índice, para sobreviver a reinstalação de driver.
- Sensores podem mentir e hardware pode não repassar dados: ignorar leituras impossíveis e mostrar "indisponível".
- APIs não oficiais (inclusive AutoEq/GitHub): cache, ETag e o app funcionando se falharem.

**Desempenho em jogos**
- Overlays e notificações por cima do jogo causam travadas (quebram o "direct flip") — por isso o OSD é opcional e desligado.
- Medir antes de prometer; registrar resultado e guardar backup do que mudou.

---

## 12. Testes

- Testes desde o primeiro dia, rodando **sempre com build** (`--no-build` já mostrou resultado falso com DLL antiga) e na mesma plataforma (x64) no build e no teste.
- **Unitários** (sem hardware): classificação de conectores com fixtures do PC de referência; diff de snapshots e rejeição de chaves fora do dispositivo; motor de regras (prioridade, debounce, laço); curva do ChatMix e restauração; biquads, preamp automático e compensação do A/B; leitura/escrita do `config.txt` (ida e volta sem perder linhas do usuário, `Include` único, escrita atômica, aviso de arquivo menor); parser AutoEq; Saúde do Áudio; recuperação do OperationJournal; **todas as chaves de texto existem em pt-BR e en-US**.
- **Testes de tela** (FlaUI por `AutomationId`) numa instância separada `--dev-instance`, com serviços de áudio **falsos**. Scripts **nunca** apertam ações reais: `Fone ⇄ Caixa` real, aplicar EQ, gravar registro, reiniciar dispositivo, Restaurar tudo.
- **Hardware** só com `HARDWARE=1`; **internet** só com `LIVE=1`.
- Testes de tempo instáveis sob carga: marcar e tratar, nunca ignorar em silêncio.
- Checklists manuais em `docs/checklists/`: PC de referência Realtek traseiro, fone USB, fone Bluetooth, monitor HDMI com áudio, PC sem APO, APO quebrado.

---

## 13. Marcos

Cada marco só termina com: build sem warnings novos, testes "X de Y" passando, checklist manual do marco, prints, `CLAUDE.md` atualizado e relatório (seção 14).

- **M0 — Fundação**: backup do repositório, solução e camadas, `Directory.Build.props`, DI, logging, helper do DispatcherQueue, SQLite + migrações, `Strings.resx` + en-US com teste, tema, 7 páginas vazias marcadas *Em desenvolvimento*, OperationJournal, ADRs 001–006, `CLAUDE.md`, `docs/build.md`.
- **M1 — Enxergar o áudio**: endpoints, eventos, conectores, painel ao vivo.
- **M2 — Conexões (parte 1)**: declaração interativa, classificação A/B/C, explicação.
- **M3 — Spike Realtek** no PC de referência, **só com minha autorização**. Sem código de produção até concluir com evidências.
- **M4 — Conexões (parte 2)**: "ensinar e repetir", auxiliar elevado, verificação, reversão.
- **M5 — Troca rápida e Modo bandeja**.
- **M6 — Mixer**.
- **M7 — Spike APO**.
- **M8 — Equalizador**.
- **M9 — Automação**.
- **M10 — Saúde e gamificação**.
- **M11 — Polimento e distribuição**: instalador por usuário + `.sha256`, atualização pelo GitHub Releases, README, CHANGELOG, notas da release, ícone derivado do Lotus mas distinguível (rosé, sem roxo), revisão visual e de textos, teste de vazamento.

---

## 14. Formato do relatório de cada entrega

1. **O que mudou** (em linguagem simples).
2. **Prova**: testes "X de Y" (unitários e de tela) e prints.
3. **O que não foi verificado.**
4. **Estado dos recursos**: OK / Experimental / Em desenvolvimento / Não verificado.
5. **Próximos passos ou perguntas** (com opções e uma recomendação).

Nunca escreva "pronto", "funcionando" ou "resolvido" sem a prova correspondente.

---

## 15. Proibições

- APIs não documentadas fora das classes isoladas do ADR-002.
- Gravar registro fora das chaves do dispositivo de áudio identificado.
- Trocar, instalar ou remover drivers.
- Instalar o Equalizer APO ou qualquer software de terceiros sem o usuário usar o instalador oficial.
- Alterar o `config.txt` do APO além da linha `Include` do Lotus Sound.
- Microfone, redução de ruído ou integração com o Lotus na v1.
- Abas além das 7 previstas sem ADR.
- Roxo.
- Números de melhoria inventados.
- `OK` sem verificação.
- Publicar, instalar ou mudar algo no meu PC sem eu pedir com todas as letras.

---

## 16. Roadmap (não implementar agora)

- **v2 — Microfone**: EQ do microfone via APO, teste gravar/ouvir, medidor, alerta "você está mudo e falando", quem está usando o microfone.
- **v3**: laudo em PDF, presets da comunidade via GitHub, perfis de outros fabricantes além da Realtek, possível integração com o Lotus (named pipe restrito ao usuário atual, conferindo o programa do outro lado).
