# ADR-005 — Elevação pontual pelo auxiliar

**Status:** aceito; validação de pedidos implementada no M0, comandos reais a partir do M4/M8

## Decisão
- O app roda sempre `asInvoker`. Administrador só via `LotusSound.Elevated.exe`, iniciado com `runas` depois de o usuário confirmar **uma ação específica**, uma vez.
- O pedido vai num JSON temporário em `%LOCALAPPDATA%\LotusSound\elevated\`; o auxiliar recebe `--request <arquivo> --sha256 <hash>` e recusa se o arquivo estiver fora dessa pasta, se o hash não bater, se o JSON for inválido ou se faltar argumento.
- Lista fechada (`ElevatedCommands.Allowed`): `restart-audio-device`, `backup-registry`, `apply-registry-diff`, `write-apo-config`. Qualquer outro comando é recusado e registrado no log.
- No M0 os comandos aceitos respondem "ainda não implementado" (código 3); nada é alterado.
- Códigos de saída: 0 feito, 2 recusado, 3 não implementado, 4 erro.
