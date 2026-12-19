# ADR-006 — Modo bandeja

**Status:** aceito; **primeira parte implementada no M5 (19/12/2026)**

## Decisão
- É o **único** modo residente, **opcional** e desligado até o usuário ativar (hoje em Configurações; no assistente inicial quando ele existir), com explicação do que fica rodando.
- Funciona por eventos: ícone e atalho global numa janela só de mensagens (`TrayIcon`, mesmo padrão do Lotus). Atalho padrão `Ctrl+Alt+F12` (`MOD_NOREPEAT`). Varredura de processos a cada 2 s só se houver regra que dependa de processo (ainda não há regras).
- Janela escondida na bandeja = nenhuma página na tela: as páginas são descarregadas e soltam seus eventos de áudio.
- Fechar (X) com o modo ligado esconde; o primeiro esconder mostra um balão explicando. "Sair" no menu fecha de vez.
- Abrir o app de novo com ele escondido mostra a janela existente (evento nomeado do Windows, sem varredura).
- Troca pelo menu ou pelo atalho: sucesso confirmado só pelo **som curto** na saída nova (ligado por padrão, desligável); falha mostra balão. OSD continua desligado/inexistente (quebra o "direct flip").

## Medição (19/12/2026, instância de desenvolvimento, áudio falso, PC de referência)
Janela escondida na bandeja por 30 s (`TrayTests`):
- **CPU:** 0 a 31 ms em 30 s (0,000 % a 0,009 % da máquina) em três execuções.
- **Memória:** working set ~161 MB, privada ~105 a 108 MB, 44 a 45 threads.
- Leitura: a CPU fica praticamente parada. A memória é a de um app WinUI 3 com a janela criada e só escondida; reduzir (fechar a janela e recriar ao abrir) fica para o M11.

## Pendente
- Trocar o atalho (M11), iniciar com o Windows, "travar saída padrão" (desligado por padrão), regras automáticas (M9).
