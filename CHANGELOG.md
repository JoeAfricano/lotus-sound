# Changelog

Formato: [Keep a Changelog](https://keepachangelog.com/pt-BR/1.1.0/). Versões: [SemVer](https://semver.org/lang/pt-BR/).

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
