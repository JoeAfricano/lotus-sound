# Changelog

Formato: [Keep a Changelog](https://keepachangelog.com/pt-BR/1.1.0/). Versões: [SemVer](https://semver.org/lang/pt-BR/).

## [0.9.3-beta] — 2026-12-25

### Mudado
- **Configurações organizada** em quatro partes: Geral (bandeja, atalho, som de confirmação, iniciar com o Windows, travar saída, idioma), Automação, Atualizações e Restaurar e histórico. "Ver novidades" abre direto a parte Atualizações.

## [0.9.2-beta] — 2026-12-25

### Adicionado
- **Motor de som do Lotus Sound** (Experimental): o equalizador agora tem um motor próprio, feito do zero. Ele entra depois dos efeitos do driver (sem tirar nenhum), aplica até 16 bandas, pré-amplificação, equilíbrio, mono e inverter lados, e mostra de verdade que o som está passando pelo equalizador. Instalar e remover pela tela, com confirmação; remover devolve cada valor como era. Quem já usa o Equalizer APO pode continuar com ele.
- **Instalador único**: instala o app e o motor de som de uma vez (o motor pede administrador uma vez, só nesse passo). Desinstalar tira o motor de todas as saídas.
- **Ajustes de canal** no Equalizador: equilíbrio, som em mono e inverter esquerda e direita.
- **Meus sons** no Início: crie sons com nome e capa (capas prontas ou sua imagem) que trocam saída e equalizador juntos, num toque.
- **Área de teste** no Equalizador: sons de passos, tiroteio, vozes, chuva e música para ouvir os presets antes de aplicar.
- Fundos com tema em cada aba e presets com arte.

### Mudado
- **Atualizações como no Lotus**: procura ao abrir e a cada 12 horas enquanto o app está aberto, ponto na aba Configurações, barra com "Atualizar agora" e "Ver novidades", notas da versão em Configurações. "Instalar sozinho" avisa 20 segundos antes, deixa adiar e nunca instala com um jogo em tela cheia.
- Início em estilo hub: "Tocando agora" com a saída atual, seletor de saídas e resumo das conexões; a missão foi unida a Meus sons.
- Instalação menor (só os arquivos que o app usa).

### Corrigido
- O instalador dizia que faltava o .NET 10 mesmo com ele instalado.
- Avisos de administrador repetidos em atualizações sem mudança no motor.

## [0.9.1-beta] — 2026-12-24

Primeira versão publicada no GitHub.

### Adicionado
- **Atualização automática**: ao abrir, o Lotus Sound procura uma versão nova (no máximo uma vez a cada 20 horas) e oferece "Atualizar agora". Opção "Instalar sozinho" (desligada por padrão). O instalador só roda se o SHA-256 bater com o publicado.
- Saúde: contagem de desconexões reais, por eventos do Windows.
- **Tocar em** no Início: todas as saídas ativas (caixa, fone, USB, Bluetooth, HDMI) em um toque, não só caixa e fone do painel traseiro.
- Missão do Início se ajusta ao seu PC: com caixa e fone em dispositivos separados, a troca já está pronta; quem usa fone USB ou Bluetooth pode pular.
- **Como funciona** na Ajuda: um passeio curto por todas as abas.
- 6 presets novos de equalização: Passos forte (Battle royale), Aventura (mundo aberto), Corrida, Música, Menos chiado (fone agudo) e Caixinhas pequenas.

### Mudado
- **Visual novo**: superfícies escuras e lisas, um só tom de rosa para ações e seleção, cantos e larguras iguais em todas as telas, abas mais limpas. Início com a saída atual e a missão lado a lado.
- Saúde: os dados técnicos de cada checagem ficam num ícone de informação (e no laudo), não mais como texto cru.
- Troca do Realtek Audio Console sem mostrar a janela do console.

### Corrigido
- Conexões podia parar de acompanhar as mudanças do Windows ao vir do Início.
- Troca de saída que travava no Windows ficava como "pendente" no histórico; agora vira falha.
- Textos de dicas (Mudo, Grupo, Remover) em inglês também.
- Atualizações: o `.sha256` precisa ter o mesmo nome do instalador; download do instalador com tempo maior.

## [0.9.0-beta] — 2026-12-20

Primeira versão com todas as partes da v1.

### Adicionado
- **Início** com resumo, missão "prepare seu som" e seletor Caixa | Fone de um clique.
- **Conexões**: conectores com as cores do driver, arrastar Caixa/Fone/Headset, Desfazer.
- **Troca caixa ⇄ fone** no painel traseiro pelo Realtek Audio Console, aprendida sozinha e conferida pelos conectores (Experimental).
- **Modo bandeja**, atalho escolhível, **travar saída padrão** (desligado por padrão) e **iniciar com o Windows**.
- **Mixer**: volume e mudo por programa e por grupo, ChatMix com volumes originais guardados.
- **Equalizador** pelo Equalizer APO: curva, presets, importar AutoEq, exportar e importar, A/B com volume igualado, desfazer (Experimental).
- **Automação**: regras e perfis Jogar/Trabalhar/Filme, desligada por padrão, com proteção contra repetição (Experimental).
- **Saúde**: 9 checagens com evidência, nota de 0 a 100, missões, conquistas, minijogos "De onde veio o som?" e teste cego A/B, laudo HTML e JSON (Experimental).
- **Drivers**: passo a passo com links oficiais e dicas de segurança.
- **Configurações**: idioma, histórico de alterações, **Restaurar tudo** e atualizações pelo GitHub com conferência de SHA-256.
- Instalador por usuário, sem administrador, com arquivo `.sha256`.
