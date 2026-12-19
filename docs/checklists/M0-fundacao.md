# Checklist manual — M0 Fundação

- [x] `dotnet build LotusSound.slnx -c Debug -p:Platform=x64` sem avisos e sem erros.
- [x] `dotnet test` (com build): unitários passando; tela e hardware ignorados sem as variáveis.
- [x] `tools\Run-UiTests.ps1`: as 7 seções abrem na instância `--dev-instance` e geram 7 prints.
- [x] App abre com tema escuro rosé, sem roxo, e a versão aparece no rodapé do menu.
- [ ] Inglês: abrir com `--lang=en-US` e conferir os textos (feito só por teste automático no M0).
- [ ] "Animações desligadas" do Windows: conferir que a troca de seção fica sem animação (não verificado no M0).
