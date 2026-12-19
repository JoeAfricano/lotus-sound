# ADR-007 — Aba "Drivers" (primeiros passos)

**Status:** aceito (19/12/2026, pedido do dono)

## Contexto
Quem acabou de montar ou formatar o PC costuma ficar com drivers genéricos do Windows. No áudio isso esconde a detecção de fone, a função dos conectores e o Realtek Audio Console, que o Lotus Sound usa na troca fone/caixa (ADR-003). O dono pediu uma aba inicial que oriente a instalar os drivers certos, de fontes oficiais, e diga onde pedir ajuda.

## Decisão
- Nova seção **Drivers**, logo depois do Início (8 seções; abas no topo).
- Só **orienta**: lê sem administrador (registro: placa-mãe, processador, Windows, drivers de vídeo e de som) e abre páginas oficiais. **Nunca baixa, instala ou altera driver.**
- Estados: driver do fabricante = OK; driver genérico da Microsoft = AVISO; o que não dá para ler daqui (Windows Update, chipset) = NÃO VERIFICADO com motivo. Nada de "atualizado" sem verificação: o app não consulta versões mais novas.
- Links só de fabricantes (Gigabyte, ASUS, MSI, ASRock, AMD, Intel, NVIDIA, Microsoft), conferidos à mão em 19/12/2026. Fabricante desconhecido → texto pedindo o site oficial, sem link inventado.
- Ajuda: Clube do Hardware, Fórum Adrenaline e Microsoft Q&A.

## Consequências
- Links de fabricante podem mudar; conferir a cada release (checklist de publicação).
- A lista de drivers vem das chaves de classe do Windows, que guardam também dispositivos removidos; o guia prefere o driver que não é da Microsoft.
