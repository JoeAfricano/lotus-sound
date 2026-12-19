# Spike M3 — Onde o Realtek grava a função dos conectores (PC de referência)

**Data:** 19/12/2026 · **Autorizado por:** José ("Pode seguir com o projeto… faça tudo que o prompt pede", 19/12/2026)
**Ferramenta:** `tools/Realtek-Snapshot.ps1` (só leitura) · evidências brutas em `artifacts/realtek/` (fora do git)

## PC de referência
- Dispositivo: `HDAUDIO\FUNC_01&VEN_10EC&DEV_0897&SUBSYS_1458A194&REV_1005\5&2D73551F&0&0001` (Realtek ALC897, placa Gigabyte).
- Driver: Realtek Semiconductor Corp. **6.0.9235.1** (UAD), data 09/06/2021. Chave da classe: `{4d36e96c-e325-11ce-bfc1-08002be10318}\0002`.
- Serviço: `RtkAudioUniversalService` (em execução). Console: app "Realtek Audio Console" (marca GIGABYTE).
- Console → Configurações avançadas do dispositivo → "Redefinição de tarefas do conector": traseiro azul / verde / rosa; frontal verde / rosa.

## Método
1. Snapshot "caixa" (azul = *Saída do alto-falante frontal*, verde = *Fone de ouvido*, rosa = *Entrada de linha*).
2. No console, azul → *Entrada de linha* (o jeito do dono usar o fone). Snapshot "fone".
3. Comparação das exportações de registro (classe, Enum, HKLM/HKCU\Software\Realtek, MMDevices\Render) e hash dos arquivos do console/serviço.

## Resultado da diferença (caixa → fone)
| Onde | Valor | Caixa | Fone |
|---|---|---|---|
| `HKLM\…\Class\{4d36e96c…}\0002\Settings\Drv9235_DevType_0897_SS1458a194` | `Pin1a` (REG_BINARY) | `04 00 00 00` | `00 00 00 00` |
| mesma chave | `PCOSS` (REG_BINARY, 64 bytes) | `f3 67 7c 48…` | `9a bf 11 f8…` |
| `MMDevices\Audio\Render\{…}\FxProperties` | `{3ba0cd54-830f-4551-a6eb-f3eab68e3700},4` | 0 | 1 (3 endpoints) |
| `Enum`, `Software\Realtek` | — | sem mudança | sem mudança |
| `settings.dat` do app do console | — | mudou (estado da interface) | |

- `Pin1a` = nó 0x1A do codec (conector azul traseiro). Os outros conectores ficam em `Pin14` (verde), `Pin18`, `Pin19`, `Pin1b`. O valor parece ser a função escolhida (04 = alto-falante frontal, 00 = entrada de linha).
- `PCOSS` muda junto: parece uma assinatura/verificação dos valores. **Não sabemos o algoritmo** e não tentamos descobrir.
- O nome da subchave inclui a versão do driver (`Drv9235`). Se o driver for atualizado, a chave muda de nome: por isso o aprendizado vira `NÃO VERIFICADO` quando a versão muda (ADR-003).

## Efeito visto pelo Windows (assinatura para verificação)
- **Caixa:** endpoint "Alto-falantes (Realtek(R) Audio)" com dois conectores traseiros, verde `#00FF00` e azul `#0000FF`.
- **Fone:** o mesmo endpoint só com o verde `#00FF00` (o azul saiu da saída). Fixture: `tests/LotusSound.Tests/Fixtures/reference-pc-snapshot-fone.json`.

## Reaplicar (teste com administrador, uma vez)
Script `artifacts/realtek/spike/apply-caixa.ps1`, executado com UAC às 11:05:
1. Backup da chave (`backup-before-apply.reg`).
2. Gravou `Pin1a = 04 00 00 00` e `PCOSS` do estado caixa.
3. **Sem reiniciar**: nada mudou nos conectores informados pelo Windows.
4. `pnputil /restart-device <instância>`: sucesso (o som corta por alguns segundos).
5. Releitura: o endpoint "Alto-falantes" voltou a ter **verde + azul** = assinatura "caixa". **OK.** O console da Realtek, reaberto, mostrou o azul como *Saída do alto-falante frontal*.

Depois do reinício o próprio driver **regravou** `PCOSS` com outro valor e criou entradas `Vol*/Mute*` novas: são efeitos colaterais do driver, não parte da troca. A comparação de produção precisa ignorar esses ruídos (`Vol*`, `Mute*`) e só considerar o que mudou no aprendizado.

## Conclusões para o M4
- "Ensinar e repetir" **funciona neste driver**: gravar a diferença aprendida (`Pin1a` + `PCOSS`) e **reiniciar o dispositivo** faz a troca. Sem o reinício não acontece nada.
- A verificação pela lista de conectores do endpoint (Core Audio) distingue os dois estados sem ambiguidade.
- Precisa de administrador (chave da classe em HKLM e reinício do dispositivo) → auxiliar elevado com `apply-registry-diff` + `restart-audio-device`.
- Não testado: gravar só `Pin1a` sem `PCOSS`; reiniciar o serviço `RtkAudioUniversalService` em vez do dispositivo; outras versões do driver.
- Estado final do PC: **igual ao inicial** (azul = alto-falante, verde = fone), conferido pelo Windows e pelo console.

## Adendo M4 (19/12/2026) — regravar não persiste
- Ao repetir o caminho do spike (gravar `Pin1a` + `PCOSS` guardados e reiniciar), o driver descartou os valores e voltou ao padrão. `PCOSS` é refeito pelo driver a cada início; um valor guardado de outro momento deixa de valer.
- Por isso o M4 troca a função dos conectores **pelo próprio Realtek Audio Console**, automatizado por UI Automation, sem administrador (ADR-003 revisado).
- Resultado no PC de referência: 5 trocas seguidas caixa ↔ fone, todas conferidas pela lista de conectores do Windows; PC terminou na caixa.

## Depois da formatação do PC (19/12/2026, tarde)
- O PC foi formatado. Agora: driver Realtek **6.0.9971.1** (antes 6.0.9235.1) e Realtek Audio Console **1.53.393.0**.
- O aprendizado (guardado em `%LOCALAPPDATA%\LotusSound`) foi perdido com a formatação: é preciso **ensinar de novo**.
- Ainda **não verificado** com o driver e o console novos: se a página e as listas do console continuam iguais.
