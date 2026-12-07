# Integração Oracle — ordem e item de serviço

Contrato implementado para o pós-atendimento telefônico. A auditoria foi feita em
modo somente leitura no Oracle de produção; o aplicativo não executa `DELETE` de OS.

## Regra transacional

Cada atendimento gera obrigatoriamente:

1. uma ordem em `DBAMV.SOLICITACAO_OS`;
2. um serviço filho em `DBAMV.ITSOLICITACAO_OS` ligado pelo mesmo `CD_OS`.

Os dois `INSERT`s usam uma única transação. O commit só ocorre depois que o item é
criado. Se a validação ou o segundo `INSERT` falhar, a transação inteira é desfeita.

## `SOLICITACAO_OS`

| Coluna | Valor/origem |
|---|---|
| `CD_OS` | `DBAMV.SEQ_OS.NEXTVAL` |
| `DT_PEDIDO` | início da chamada |
| `DS_SERVICO` | literal `ATENDIMENTO TELEFONICO` |
| `DS_OBSERVACAO` | campo **Relato** |
| `DT_EXECUCAO` | fim da chamada |
| `NM_SOLICITANTE` | nome da matrícula selecionada |
| `TP_SITUACAO` | `C` — concluído |
| `CD_SETOR` | setor selecionado |
| `CD_MULTI_EMPRESA` | obtido do setor |
| `CD_TIPO_OS` | literal `479` |
| `NM_USUARIO` | matrícula de quem ligou |
| `CD_OFICINA` | oficina configurada, padrão `29` |
| `DS_RAMAL` | ramal/número remoto |
| `DS_SERVICO_GERAL` | tipo de atendimento: voz, VNC ou ANYDESK |
| campos de auditoria/responsável | usuário ativo do operador |

O fluxo atual nasce concluído. Os estados reconhecidos pela regra são `C`
(concluído), `S` (solicitado), `A` (atendimento), `R` (recusado) e `M`
(aguardando material); `M` não é usado por este aplicativo.

`CD_OS_INTEGRA` não é preenchido. `CD_PLANO` nunca é usado.

## `ITSOLICITACAO_OS`

| Coluna | Valor/origem |
|---|---|
| `CD_ITSOLICITACAO_OS` | `DBAMV.SEQ_ITOS.NEXTVAL` |
| `HR_INICIO` | início da chamada |
| `HR_FINAL` | fim da chamada |
| `VL_TEMPO_GASTO` | horas inteiras da duração |
| `VL_TEMPO_GASTO_MIN` | minutos restantes, arredondados |
| `CD_OS` | código retornado pelo `INSERT` da OS |
| `CD_SERVICO` | código de `DBAMV.MANU_SERV` selecionado na tela |
| `CD_FUNC` | funcionário ativo ligado ao usuário do operador |
| `DS_SERVICO` | campo **Serviço realizado**, máximo 2.000 caracteres |
| `SN_CHECK_LIST` | `N`, obrigatório no esquema atual |

`CD_PLANO` não é enviado. As demais colunas permanecem sem preenchimento nesta etapa.

## Catálogo de serviços

O seletor não usa mais `TIPO_OS`. Ele lê `DBAMV.MANU_SERV`, cruza com
`DBAMV.OFI_SERV`, limita à oficina configurada e mostra somente nomes iniciados por
`TI -`. O código exibido é o mesmo gravado em `ITSOLICITACAO_OS.CD_SERVICO`.

Antes da gravação, o aplicativo valida matrícula, setor, operador, funcionário e
serviço. O usuário do operador deve existir ativo em `DBASGU.USUARIOS` e possuir um
registro ativo correspondente em `DBAMV.FUNCIONARIO`; na estação auditada,
`F19033` corresponde ao `CD_FUNC 8585`.

## Sequences confirmadas

- OS: `DBAMV.SEQ_OS.NEXTVAL`;
- item: `DBAMV.SEQ_ITOS.NEXTVAL`.

O aplicativo não consulta previamente o “próximo” valor. Ambos são consumidos
atomicamente no respectivo `INSERT ... RETURNING`.

## Retentativa e não duplicação

O atendimento é salvo primeiro no SQLite e fica pendente quando o Oracle está
indisponível. A fila tenta novamente em segundo plano. Como `CD_OS_INTEGRA` não pode
ser usado, a recuperação procura uma combinação exata de chamada, solicitante,
setor, oficina, datas, ramal, tipo de atendimento, serviço e texto executado antes
de criar outra OS.

Após o commit, o SQLite guarda tanto o `CD_OS` quanto o
`CD_ITSOLICITACAO_OS`. Registros já sincronizados em versões anteriores continuam
considerados concluídos e não são duplicados automaticamente.

## Permissões mínimas

O usuário dedicado deve possuir:

- `SELECT` em `DBASGU.USUARIOS`, `DBAMV.SETOR`, `DBAMV.MANU_SERV`,
  `DBAMV.OFI_SERV`, `DBAMV.FUNCIONARIO`, `DBAMV.SOLICITACAO_OS` e
  `DBAMV.ITSOLICITACAO_OS`;
- acesso a `DBAMV.SEQ_OS` e `DBAMV.SEQ_ITOS`;
- `INSERT` em `DBAMV.SOLICITACAO_OS` e `DBAMV.ITSOLICITACAO_OS`;
- nenhuma permissão de `DELETE`, `ALTER` ou `DROP`.

Não foi executada gravação artificial no banco de produção durante a validação.
