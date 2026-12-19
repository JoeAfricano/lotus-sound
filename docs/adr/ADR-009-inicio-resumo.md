# ADR-009 — Início como resumo, Conexões de volta como aba

Data: 19/12/2026. Revê o ADR-008 a pedido do dono: "está muita informação na tela inicial; quero que a tela inicial seja o resumo depois das configurações; o botão de trocar está excelente".

## Decisão
- Abas (5): Início · Conexões · Som · Ajuda · Configurações.
- **Início (resumo):** saída atual com o botão de troca em um clique; linha curta "Caixa no azul · Fone no verde · Troca pronta"; lembrete do atalho e da bandeja; link "Ver conexões". Antes de configurar, um cartão só ("Configure em 2 passos") com um botão para Conexões.
- **Conexões (detalhes):** saídas de som, gabinete com os conectores e o assistente completo (Caixa/Fone/Nada, status, preparar a troca).
- Nenhuma função removida; as mesmas peças mudaram de lugar. Um único `HomeView` com dois construtores (resumo e detalhes); `HomeViewModel` conta as telas ativas.

## Também em 19/12/2026
- Modo bandeja **ligado por padrão** (dono: "quando fechar, aí minimize"); desligável em Configurações.
- Conector rosa = só microfone: aparece cinza e sem escolha até a versão com microfone.
