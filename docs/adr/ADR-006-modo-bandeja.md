# ADR-006 — Modo bandeja

**Status:** proposto (M0); implementação e medição no M5

## Decisão
- É o **único** modo residente, **opcional** e desligado até o usuário ativar no assistente inicial, com explicação do que fica rodando.
- Funciona por eventos: `IMMNotificationClient` (dispositivos), mudança de janela em primeiro plano, atalho global (`Ctrl+Alt+F12`, configurável). Varredura de processos a cada 2 s só se houver regra que dependa de processo.
- Sem medidores e sem animações enquanto nenhuma tela está aberta; as páginas soltam timers, eventos e listas ao sair (lições do Lotus).
- OSD desligado por padrão (overlay por cima do jogo quebra o "direct flip").
- Consumo de RAM/CPU será medido e registrado aqui no M5. **Ainda não medido.**
