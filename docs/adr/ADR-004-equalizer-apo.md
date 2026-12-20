# ADR-004 — Equalizer APO

**Status:** aceito (M0); detecção definida no spike M7 (`docs/research/apo-deteccao.md`, 20/12/2026)

## Decisão
- Nunca instalar o Equalizer APO silenciosamente: sem ele, cartão explicativo com link para o site oficial.
- O Lotus Sound escreve **só** `config\LotusSound.txt` e **uma** linha `Include: LotusSound.txt` no `config.txt`, com backup ANTES/DEPOIS no OperationJournal, escrita atômica (temporário + renomear) e aviso se o arquivo novo for menor que o antigo.
- Equalizer APO é GPL v2: nenhum código dele é copiado ou incorporado; o app apenas gera texto de configuração no formato documentado.
- "EQ ativo" só aparece se houver verificação real (spike M7); senão, `NÃO VERIFICADO` com explicação.
