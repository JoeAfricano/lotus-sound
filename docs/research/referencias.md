# Referências consultadas

| Projeto | Licença | Uso no Lotus Sound |
|---|---|---|
| Lotus (C:\Projetos\Lotus, JoeAfricano/Lotus) | MIT | Convenções copiadas: camadas, `Directory.Build.props`, `TextCatalog` + `Strings.resx`, `SafeDispatch`, padrão de migração SQLite (`PRAGMA user_version`), log Serilog, testes FlaUI com `--dev-instance`. Somente leitura; nada foi alterado no Lotus. |
| FlaUI | MIT | Biblioteca dos testes de tela. |

A estudar nos próximos marcos (registrar aqui antes de usar): EarTrumpet (MIT), SoundSwitch (GPL v2 — só estudar, não copiar), Earmark, AutoEq (verificar licença dos dados), Equalizer APO (GPL v2 — só gerar configuração).

## Equalizer APO (M7/M8, 20/12/2026)
- Documentação oficial no SourceForge (Developer documentation, Documentation, Configuration reference). Licença do APO: GPL v2. **Nenhum código copiado**; o Lotus Sound só gera texto no formato documentado (`Device:`, `Preamp:`, `Filter:`, `Include:`).
- Filtros: fórmulas públicas do "Audio EQ Cookbook" (Robert Bristow-Johnson), escritas do zero em `Core/Eq/EqModel.cs`.
- AutoEq: só o formato de texto `ParametricEQ.txt` é lido de um arquivo escolhido pelo usuário; nenhum dado do AutoEq é embutido nem baixado.
