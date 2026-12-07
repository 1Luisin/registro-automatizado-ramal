# Integração Oracle — `DBAMV.SOLICITACAO_OS`

Auditoria somente leitura realizada em 4 de dezembro de 2026 na conexão `PRODUCAO1`.

## Conclusão

A gravação é tecnicamente viável. A chave `CD_OS` deve ser gerada dentro do próprio `INSERT` com `DBAMV.SEQ_OS.NEXTVAL`. A tabela não possui gatilhos; portanto, o aplicativo precisa fornecer todas as colunas obrigatórias e os campos de auditoria definidos neste contrato.

## Sequence confirmada

`DBAMV.SEQ_OS` foi confirmada no dicionário Oracle com:

- incremento: `1`;
- mínimo: `1`;
- máximo: `999999999999999999999999999`;
- cache: `NOCACHE`;
- ordem: `NOORDER`;
- ciclo: `NOCYCLE`;
- sinônimo público: `SEQ_OS`.

O `LAST_NUMBER` observado mudou enquanto a auditoria era executada porque outros usuários continuaram criando OS. Por isso, o aplicativo nunca deve consultar antecipadamente ou presumir o próximo número. O único uso seguro é atômico:

```sql
DBAMV.SEQ_OS.NEXTVAL
```

## Colunas obrigatórias

A tabela tem 66 colunas. As colunas `NOT NULL` que precisam ser atendidas são:

| Coluna | Origem proposta |
|---|---|
| `CD_OS` | `DBAMV.SEQ_OS.NEXTVAL` |
| `DT_PEDIDO` | início da ligação |
| `DS_SERVICO` | resumo do relato, limitado a 250 caracteres |
| `NM_SOLICITANTE` | nome da matrícula selecionada, limitado a 40 caracteres |
| `TP_SITUACAO` | `C` — concluída |
| `CD_SETOR` | código do setor selecionado |
| `CD_MULTI_EMPRESA` | obtido de `DBAMV.SETOR.CD_MULTI_EMPRESA` |
| `CD_TIPO_OS` | código do serviço selecionado |
| `NM_USUARIO` | matrícula de quem ligou |
| `DT_ULTIMA_ATUALIZACAO` | término da ligação/gravação |
| `SN_ORDEM_SERVICO_PRINCIPAL` | `S` |

## Mapeamento das 66 colunas

| # | Coluna | Tipo/regra | Mapeamento do aplicativo |
|---:|---|---|---|
| 1 | `CD_OS` | `NUMBER(10)` obrigatório, PK | `DBAMV.SEQ_OS.NEXTVAL` |
| 2 | `DT_PEDIDO` | `DATE` obrigatório | início da ligação |
| 3 | `DS_SERVICO` | `VARCHAR2(250)` obrigatório | primeiros 250 caracteres do relato |
| 4 | `DS_OBSERVACAO` | `LONG` | relato completo, tipo de atendimento, IP/código e metadados da chamada |
| 5 | `DT_EXECUCAO` | `DATE` | término da ligação, pois a OS nasce concluída |
| 6 | `DT_PREV_EXEC` | `DATE` | `NULL` |
| 7 | `NM_SOLICITANTE` | `VARCHAR2(40)` obrigatório | nome associado à matrícula |
| 8 | `TP_SITUACAO` | domínio `A,C,N,M,E,S,F,L,D` | `C` |
| 9 | `CD_SETOR` | `NUMBER(4)` obrigatório, FK | código do setor selecionado |
| 10 | `CD_MULTI_EMPRESA` | `NUMBER(4)` obrigatório, FK | consultado em `DBAMV.SETOR` pelo `CD_SETOR` |
| 11 | `CD_ESPEC` | FK opcional | `NULL` |
| 12 | `CD_TIPO_OS` | `NUMBER(3)` obrigatório, FK | código do serviço selecionado |
| 13 | `NM_USUARIO` | `VARCHAR2(30)` obrigatório | código/matrícula de quem ligou |
| 14 | `DT_ULTIMA_ATUALIZACAO` | `DATE` obrigatório | término da ligação/gravação |
| 15 | `CD_LOCALIDADE` | FK opcional | `NULL`; não existe origem determinística no formulário atual |
| 16 | `TP_LOCAL` | opcional | `NULL` |
| 17 | `CD_BEM` | opcional | `NULL`; bloquear serviços com `TIPO_OS.SN_BEM_OBRIGATORIO = 'S'` até haver campo de bem |
| 18 | `TP_MOT_CORRET` | domínio opcional | `NULL` |
| 19 | `SN_SOL_EXTERNA` | opcional | `NULL` |
| 20 | `CD_FORNECEDOR` | opcional | `NULL` |
| 21 | `CD_OFICINA` | opcional | configuração de oficina padrão; para o serviço 479, `29` é o padrão histórico predominante |
| 22 | `SN_ORDEM_SERVICO_PRINCIPAL` | padrão `S`, obrigatório | `S` |
| 23 | `CD_ORDEM_SERVICO_PRINCIPAL` | auto-FK opcional | `NULL` |
| 24 | `CD_MOT_SERV` | FK opcional | `NULL` |
| 25 | `SN_OS_IMPRESSA` | opcional | `NULL` |
| 26 | `DT_HORA_IMPRESSAO` | opcional | `NULL` |
| 27 | `CD_OS_INTEGRA` | `VARCHAR2(50)`, indexado | chave idempotente `SCMJF:<CallId>` |
| 28 | `CD_ORDEM_SERVICO_PRINC_INTEGRA` | opcional | `NULL` |
| 29 | `CD_SEQ_INTEGRA` | opcional | `NULL` |
| 30 | `DT_INTEGRA` | opcional | data/hora da sincronização Oracle |
| 31 | `SN_PACIENTE` | padrão `N` | `N` |
| 32 | `CD_LEITO` | FK opcional | `NULL` |
| 33 | `CD_MOV_INT` | FK opcional | `NULL` |
| 34 | `DS_EMAIL_ALTERNATIVO` | opcional | `NULL` |
| 35 | `DS_RAMAL` | `VARCHAR2(20)` | ramal/número remoto da chamada |
| 36 | `CD_USUARIO_REPROVA_OS` | opcional | `NULL` |
| 37 | `DT_USUARIO_REPROVA_OS` | opcional | `NULL` |
| 38 | `DT_ENTREGA` | opcional | `NULL` |
| 39 | `TP_PRIORIDADE` | padrão `M` | `M`, igual ao histórico do serviço 479 |
| 40 | `QT_PRONTUARIOS` | opcional | `NULL` |
| 41 | `SN_RECEBIDA` | padrão `N` | `N` |
| 42 | `CD_RESPONSAVEL` | opcional | matrícula do operador do aplicativo |
| 43 | `SN_ETIQUETA_IMPRESSA` | padrão `N` | `N` |
| 44 | `SN_EMAIL_ENVIADO` | padrão `N` | `N` |
| 45 | `CD_PROGRAMACAO_PLANO` | FK opcional | `NULL` |
| 46 | `TP_CLASSIFICACAO` | padrão `P` | `P`, igual aos 6.241 registros do serviço 479 |
| 47 | `DS_SERVICO_GERAL` | `VARCHAR2(3000)` | campo “Serviço realizado” |
| 48 | `CD_USUARIO_CADASTRO_SOL_SERV` | opcional | `NULL` |
| 49 | `DT_USUARIO_CADASTRO_SOL_SERV` | opcional | `NULL` |
| 50 | `CD_USUARIO_CADASTRO_OS` | `VARCHAR2(30)` | matrícula do operador |
| 51 | `DT_USUARIO_CADASTRO_OS` | `DATE` | término da ligação/gravação |
| 52 | `CD_USUARIO_ULTIMA_MODIFICACAO` | opcional | matrícula do operador |
| 53 | `DT_USUARIO_ULTIMA_MODIFICACAO` | opcional | término da ligação/gravação |
| 54 | `CD_USUARIO_RECEBE_SOL_SERV` | opcional | `NULL` |
| 55 | `DT_USUARIO_RECEBE_SOL_SERV` | opcional | `NULL` |
| 56 | `CD_USUARIO_FECHA_OS` | opcional | matrícula do operador |
| 57 | `DT_USUARIO_FECHA_OS` | opcional | término da ligação/gravação |
| 58 | `CD_USUARIO_GERA_OS` | opcional | `NULL` |
| 59 | `DT_USUARIO_GERA_OS` | opcional | `NULL` |
| 60 | `DS_CONCLUIDO` | `VARCHAR2(3000)` opcional | `NULL`; somente 50 das 540.857 OS concluídas usam este campo |
| 61 | `CD_PLANO` | opcional | `NULL` |
| 62 | `DS_JUSTIFICA_CANCELAMENTO` | opcional | `NULL` |
| 63 | `DT_CANCELAMENTO` | opcional | `NULL` |
| 64 | `CD_USUARIO_CANCELAMENTO` | opcional | `NULL` |
| 65 | `TP_PRIORIDADE_MODIFIC_NO_RECEB` | opcional | `NULL` |
| 66 | `ID_TIPO_ATENDIMENTO` | opcional, sem comentário/FK | `NULL`; está nulo nos 832.714 registros existentes |

## Conteúdo estruturado de `DS_OBSERVACAO`

O banco não possui coluna confiável para “VNC”, “ANYDESK” ou “Somente voz”. Essas informações não devem ser gravadas em `ID_TIPO_ATENDIMENTO`, porque esse campo não tem uso no histórico atual. O formato proposto é:

```text
RELATO:
<texto informado pelo operador>

ATENDIMENTO: <Somente voz | VNC | ANYDESK>
IP/CÓDIGO: <valor, quando aplicável>
ORIGEM: SCMJF Telefonia
CHAMADA: <Recebida | Efetuada>
INÍCIO: <data/hora>
TÉRMINO: <data/hora>
DISPOSITIVO: <telefone Yealink>
CALL-ID LOCAL: <Guid>
```

## Situações e validações confirmadas

- `A`: aberta;
- `C`: concluída;
- `N`: não atendida;
- `M`: aguardando material;
- `E`: conserto externo;
- `S`: solicitação;
- `L`: aguardando liberação do setor;
- `F`: a agendar;
- `D`: cancelada.

Outras validações relevantes:

- `SN_RECEBIDA`, `SN_ETIQUETA_IMPRESSA` e `SN_EMAIL_ENVIADO`: `S` ou `N`;
- `SN_PACIENTE`: `S`, `N` ou vazio;
- `TP_PRIORIDADE`: `M`, `A`, `E`, `B` ou `U`;
- `TP_CLASSIFICACAO`: `C`, `P` ou `M`;
- serviços com `TIPO_OS.SN_BEM_OBRIGATORIO = 'S'` não podem ser enviados pelo formulário atual sem coletar `CD_BEM`.

## Chaves estrangeiras

| Coluna | Referência |
|---|---|
| `CD_LOCALIDADE` | `DBAMV.LOCALIDADE.CD_LOCALIDADE` |
| `CD_ESPEC` | `DBAMV.MANU_ESPEC.CD_ESPEC` |
| `CD_MULTI_EMPRESA` | `DBAMV.MULTI_EMPRESAS.CD_MULTI_EMPRESA` |
| `CD_SETOR` | `DBAMV.SETOR.CD_SETOR` |
| `CD_TIPO_OS` | `DBAMV.TIPO_OS.CD_TIPO_OS` |
| `CD_ORDEM_SERVICO_PRINCIPAL` | `DBAMV.SOLICITACAO_OS.CD_OS` |
| `CD_MOT_SERV` | `DBAMV.MOT_SERV.CD_MOT_SERV` |
| `CD_LEITO` | `DBAMV.LEITO.CD_LEITO` |
| `CD_MOV_INT` | `DBAMV.MOV_INT.CD_MOV_INT` |
| `CD_PROGRAMACAO_PLANO` | `DBAMV.PROGRAMACAO_PLANO.CD_PROGRAMACAO_PLANO` |

## Serviço telefônico já existente

O serviço `479 — TI - ATENDIMENTO TELEFÔNICO` foi confirmado com `SN_BEM_OBRIGATORIO = 'N'`. Nos 6.241 registros existentes:

- 100% estão com `TP_SITUACAO = 'C'`;
- 100% usam `TP_CLASSIFICACAO = 'P'`;
- 100% usam `TP_PRIORIDADE = 'M'`;
- 100% usam `SN_RECEBIDA = 'N'`;
- 100% usam `SN_ORDEM_SERVICO_PRINCIPAL = 'S'`;
- 100% usam `SN_PACIENTE = 'N'`;
- oficina `29`: 6.146 registros;
- oficina `18`: 90 registros;
- oficina `35`: 5 registros.

Não existe uma tabela direta que relacione `TIPO_OS` a `OFICINA`. Por isso, `CD_OFICINA` precisa ser uma configuração explícita do aplicativo. Para a operação atual de TI, `29` é o valor padrão recomendado, mas não deve ser inferido para todos os serviços.

## Identificação do operador

O operador deve ser diferente do solicitante:

- `NM_USUARIO`: matrícula de quem ligou;
- `NM_SOLICITANTE`: nome de quem ligou;
- `CD_RESPONSAVEL`, `CD_USUARIO_CADASTRO_OS`, `CD_USUARIO_ULTIMA_MODIFICACAO` e `CD_USUARIO_FECHA_OS`: matrícula do operador do Windows, validada em `DBASGU.USUARIOS`.

Na estação auditada, o usuário do Windows `f19033` corresponde a um usuário Oracle ativo. Em outras estações, o aplicativo deve validar o usuário antes de permitir a sincronização.

## SQL-base proposto

```sql
insert into dbamv.solicitacao_os (
    cd_os,
    dt_pedido,
    ds_servico,
    ds_observacao,
    dt_execucao,
    nm_solicitante,
    tp_situacao,
    cd_setor,
    cd_multi_empresa,
    cd_tipo_os,
    nm_usuario,
    dt_ultima_atualizacao,
    cd_oficina,
    sn_ordem_servico_principal,
    cd_os_integra,
    dt_integra,
    sn_paciente,
    ds_ramal,
    tp_prioridade,
    sn_recebida,
    cd_responsavel,
    sn_etiqueta_impressa,
    sn_email_enviado,
    tp_classificacao,
    ds_servico_geral,
    cd_usuario_cadastro_os,
    dt_usuario_cadastro_os,
    cd_usuario_ultima_modificacao,
    dt_usuario_ultima_modificacao,
    cd_usuario_fecha_os,
    dt_usuario_fecha_os
) values (
    dbamv.seq_os.nextval,
    :dt_pedido,
    :ds_servico,
    :ds_observacao,
    :dt_execucao,
    :nm_solicitante,
    'C',
    :cd_setor,
    :cd_multi_empresa,
    :cd_tipo_os,
    :nm_usuario,
    :dt_ultima_atualizacao,
    :cd_oficina,
    'S',
    :cd_os_integra,
    :dt_integra,
    'N',
    :ds_ramal,
    'M',
    'N',
    :cd_operador,
    'N',
    'N',
    'P',
    :ds_servico_geral,
    :cd_operador,
    :dt_cadastro,
    :cd_operador,
    :dt_cadastro,
    :cd_operador,
    :dt_cadastro
)
returning cd_os into :cd_os_gerado
```

## Idempotência e recuperação de falhas

`CD_OS_INTEGRA` possui índice e comporta a chave `SCMJF:<CallId>`. Antes de inserir, o aplicativo deve consultar esse valor; se já existir, deve reutilizar o `CD_OS` encontrado. O campo não tem restrição `UNIQUE`, então a sincronização deve ser serializada por ligação.

O fluxo recomendado é:

1. salvar o atendimento no SQLite local com estado `Pendente`;
2. tentar o `INSERT` Oracle imediatamente;
3. confirmar a transação e persistir localmente `CD_OS`, data de sincronização e estado `Sincronizado`;
4. em falha de rede/Oracle, manter o registro local e tentar novamente;
5. nunca criar uma segunda OS para o mesmo `CallId`.

## Permissões mínimas recomendadas

O acesso auditado usa o proprietário `DBAMV`, o que funciona, mas concede privilégios excessivos. Para produção, o ideal é um usuário dedicado com:

- `SELECT` em `DBASGU.USUARIOS`, `DBAMV.SETOR` e `DBAMV.TIPO_OS`;
- `SELECT` em `DBAMV.SEQ_OS`;
- `SELECT` e `INSERT` em `DBAMV.SOLICITACAO_OS`;
- nenhuma permissão de `DELETE`, `ALTER` ou `DROP`.

## Implementação no aplicativo

A gravação direta foi implementada com ativação explícita em **Configurações > Integração Oracle MV**. O fluxo:

- grava primeiro o atendimento no SQLite local;
- usa `DBAMV.SEQ_OS.NEXTVAL` e recupera o `CD_OS` pelo `RETURNING`;
- valida matrícula, operador, setor e serviço ativos antes do `INSERT`;
- bloqueia tipos de OS que exijam `CD_BEM` enquanto o formulário não coletar esse dado;
- identifica cada atendimento por `CD_OS_INTEGRA = SCMJF:<CallId>` para impedir duplicação em retentativas;
- mantém falhas temporárias como `Pending` e repete o envio em segundo plano;
- marca rejeições de dados como `Rejected`, permitindo que o operador corrija e salve novamente;
- registra localmente o `CD_OS`, número de tentativas, datas e erro sanitizado.

O campo “Serviço realizado” foi limitado a 3.000 caracteres. A oficina padrão é configurável e inicia em `29`.

Os seletores ainda preservam os rótulos `código - descrição` para exibição, mas o sincronizador extrai e valida os códigos antes de montar o comando Oracle parametrizado.
