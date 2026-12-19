# ADR-008 — Quatro abas, Início como centro

Data: 19/12/2026. Pedido do dono: "a aba Início deve ter as conexões principais, ser a parte central do app; poucas abas, mas efetivo".

## Decisão
- **Início**: saída atual, botão de um clique Caixa ⇄ Fone, saídas de som, gabinete e as **Conexões** completas logo abaixo (mesma tela de Conexões, embutida).
- **Som**: Mixer (M6) e Equalizador (M8).
- **Ajuda**: Drivers (ADR-007) e Saúde (M10).
- **Configurações**: bandeja, atalho, som de confirmação e Automação (M9).

Nenhuma função foi removida: as sete áreas do prompt mestre continuam, agrupadas em quatro abas.

## Consequências
- Chaves das seções: `home`, `sound`, `help`, `settings`. Testes de tela usam `Nav_home`, `Nav_sound`, `Nav_help`, `Nav_settings`.
- Conexões lista também os conectores traseiros que o driver usa como **entrada** agora (ex.: azul como entrada de linha), lidos dos dispositivos de gravação, para que o usuário possa marcá-los e a troca possa transformá-los em saída.
