# Checklist manual — M4 Troca caixa/fone no Realtek (traseiro)

- [x] Ensinar: passo 1 com o console em "caixa", passo 2 depois de trocar para "fone"; diferença e assinaturas salvas (driver 6.0.9235.1).
- [x] 5 trocas seguidas pelos botões Usar caixa / Usar fone, todas conferidas pelos conectores do Windows; PC terminou na caixa.
- [x] Sem administrador e sem cortar o som.
- [x] Unitários: troca conferida, já está lá, não ensinado, driver mudou, limite de 5 s, falha do console, reversão automática.
- [ ] Ensinar de novo depois da formatação (driver 6.0.9971.1, console 1.53.393.0) — precisa do dono no PC.
- [ ] Console fechado no momento da troca (o app abre e fecha) com o driver novo.
- [ ] PC sem o Realtek Audio Console (só simulado nos testes).

## Aprendizado automático (19/12/2026, driver 6.0.9971.1, console 1.53.393.0)

- [x] O Lotus Sound acha sozinho qual lista do console é cada conector (liga uma por vez como saída e lê os conectores do Windows). Microfone não é mexido.
- [x] Caixa = só o azul toca (azul saída frontal, verde entrada de linha); fone = só o verde toca (o contrário). Conferido pelos conectores do Windows.
- [x] No PC real: aprendeu em 7,6 s, trocou para caixa em 0,6 s e para fone em 1,2 s, tudo conferido; console terminou como estava.
- [x] Console redesenha a página quando um conector muda: cada escolha tenta de novo até 3 vezes.
- [x] Botão no Início (Trocar para a caixa / Trocar para o fone), o mesmo da bandeja e do Ctrl+Alt+F12.
- [ ] Clique do dono no app real (precisa marcar Caixa = azul e Fone = verde em Conexões e tocar em Preparar a troca automática).
