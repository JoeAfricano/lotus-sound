# ADR-003 — Caso Realtek traseiro: "ensinar e repetir"

**Status:** aceito como direção (M0); depende do spike M3, que exige autorização do dono no PC dele

## Contexto
No PC de referência, caixa (azul) e fone (verde) estão no mesmo dispositivo de reprodução. Quem decide a saída é a função dos conectores no driver Realtek, e a Realtek não documenta onde isso fica gravado (muda entre versões).

## Decisão
- Nada de valores fixos ou chaves "conhecidas da internet". O app **aprende no próprio PC**: snapshot das chaves do dispositivo no "Estado Caixa" e no "Estado Fone", calcula a diferença e só reaplica essa diferença.
- Sem diferença → o método não serve para aquele driver; o app mostra as alternativas (automação do Realtek Audio Console, driver genérico só orientado, USB, painel frontal).
- Gravação só pelo auxiliar elevado (ADR-005), só nas chaves do dispositivo identificado pelo conteúdo (hardware id, instância, nome, vizinhos), com backup completo antes, confirmação por reenumeração e reversão automática em falha.
- Mudou a versão do driver → aprendizado vira `NÃO VERIFICADO`.
- Nenhum código de produção disso antes do spike `docs/research/realtek-retasking.md` concluído com evidências.
