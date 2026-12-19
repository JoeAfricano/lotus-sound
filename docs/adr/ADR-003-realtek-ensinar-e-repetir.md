# ADR-003 — Caso Realtek traseiro: "ensinar e repetir"

**Status:** aceito, **revisado no M4 (19/12/2026)**. A versão do M0 (regravar o registro) foi substituída pela automação do Realtek Audio Console.

## Contexto
No PC de referência, caixa (azul) e fone (verde) estão no mesmo dispositivo de reprodução. Quem decide a saída é a função dos conectores no driver Realtek, e a Realtek não documenta onde isso fica gravado (muda entre versões).

## Decisão original (M0)
Aprender a diferença de registro entre "Estado Caixa" e "Estado Fone" e regravar só essa diferença com o auxiliar elevado, reiniciando o dispositivo.

## O que o spike M3 e o M4 mostraram
- A diferença existe (`Pin1a` + `PCOSS` em `Class\{4d36e96c…}\0002\Settings\Drv<versão>_…`), e regravar + reiniciar funcionou **uma vez** no spike.
- No M4, repetindo a troca, os valores antigos voltaram ao padrão: `PCOSS` funciona como assinatura e o driver a refaz a cada início. Gravar valores guardados não é confiável, exige administrador e corta o som. **Abandonado.**

## Decisão revisada (M4)
- O usuário **ensina uma vez**: no Realtek Audio Console, com o Lotus Sound lendo a tela, deixa no estado "caixa" (passo 1) e depois troca para "fone" (passo 2).
- O Lotus Sound guarda: página do console, opção escolhida em cada lista nos dois estados (pelo texto visível) e a **assinatura de conectores** que o Windows informa em cada estado (lista de conectores do endpoint, Core Audio).
- Para trocar, o app faz a mesma escolha no console por **UI Automation** (como uma pessoa faria) e só declara sucesso quando a assinatura de conectores bate com a aprendida.
- Assinatura não bateu → reaplica a escolha anterior (reversão automática) e mostra FALHA.
- Sem administrador, sem gravar registro, sem reiniciar dispositivo, sem cortar o som. Uma troca a cada 5 s no máximo. Tudo no diário de operações (antes/depois).
- Mudou o driver (hardware id/versão) → aprendizado vira `NÃO VERIFICADO` e o app pede para ensinar de novo.
- Console ausente → o app explica as alternativas (instalar o console pela fonte oficial da placa-mãe, painel frontal, USB). Nunca instala nada sozinho.

## Consequências
- Depende do console da Realtek estar instalado e da sua tela continuar com listas (ComboBox) acessíveis por UI Automation. Versão nova do console pode exigir ensinar de novo.
- O auxiliar elevado não ganhou os comandos `apply-registry-diff`/`restart-audio-device` (continuam "não implementado").
