# Arquitetura do SCMJF Telefonia

## Objetivos arquiteturais

O SCMJF Telefonia une uma aplicação WPF e um servidor HTTP local no mesmo processo, sem depender de internet ou serviço externo. A separação em projetos mantém a interface substituível, concentra regras no domínio e impede que detalhes de WPF, EF Core ou Kestrel contaminem a máquina de estados.

Os princípios usados são:

- eventos brutos nunca são descartados por serem desconhecidos ou incompletos;
- a resposta ao telefone não depende de atualização de tela ou consolidação no banco;
- processamento repetido deve produzir o mesmo estado consolidado;
- horários persistidos são UTC e convertidos apenas na apresentação;
- comandos remotos e eventos recebidos são fluxos distintos;
- segredos não atravessam logs, URLs ou entidades de negócio;
- banco, receptor e interface encerram de maneira coordenada.

## Projetos e dependências

```text
SCMJF.Telefonia.App
  ├── SCMJF.Telefonia.Core
  ├── SCMJF.Telefonia.Infrastructure
  └── SCMJF.Telefonia.Listener

SCMJF.Telefonia.Infrastructure ──> SCMJF.Telefonia.Core
SCMJF.Telefonia.Listener       ──> SCMJF.Telefonia.Core
```

### `SCMJF.Telefonia.Core`

Contém modelos, enums, contratos, parser de URI SIP, regras de correlação, cálculos de duração e máquina de estados. Não referencia WPF, Kestrel ou a implementação do banco.

### `SCMJF.Telefonia.Infrastructure`

Implementa persistência SQLite/EF Core, migrations, repositórios, cliente HTTP Yealink, auditoria de comandos, armazenamento DPAPI, backups e logs. Depende dos contratos definidos no Core.

### `SCMJF.Telefonia.Listener`

Hospeda os endpoints Kestrel, captura dados da requisição, valida IP/token, persiste o evento bruto e o entrega à fila `Channel<T>`. `IIncomingEventStore` é o limite de persistência durável e `IIncomingEventProcessor` é o limite de consolidação; o worker consome a fila sem bloquear a requisição HTTP.

### `SCMJF.Telefonia.App`

É o ponto de composição do Generic Host. Registra serviços, inicia Kestrel e workers, aplica migrations, cria as janelas WPF, gerencia bandeja, mutex, navegação, temas e atualização thread-safe da interface.

### Testes

Os projetos xUnit acompanham os limites arquiteturais. Regras determinísticas ficam em testes unitários; persistência e endpoints usam testes de integração com recursos isolados e descartáveis.

Todos os projetos têm alvo `net10.0-windows`. O SDK é fixado por `global.json` em `10.0.100`, com `rollForward: latestFeature`, e as versões estáveis são centralizadas por `Directory.Packages.props` (incluindo EF Core/SQLite 10.0.10).

## Inicialização e encerramento

Sequência de inicialização:

1. adquirir o mutex de instância única;
2. resolver os diretórios do usuário e iniciar logging sanitizado;
3. construir o `IHost` e o contêiner de injeção;
4. validar/criar o SQLite e aplicar migrations pendentes;
5. iniciar worker de eventos e Kestrel;
6. criar a interface WPF ou permanecer na bandeja quando iniciado automaticamente;
7. publicar o estado de saúde para a interface.

Se Kestrel não puder ocupar a porta, a falha deve ser visível no diagnóstico sem ocultar a causa. O aplicativo não deve iniciar um segundo receptor em outra porta silenciosamente.

No encerramento explícito por **Sair**, a aplicação deixa de aceitar eventos, conclui ou cancela de forma controlada o processamento pendente, fecha o host, libera SQLite/arquivos e, por último, libera o mutex e o lockfile exclusivo do diretório de dados. O lockfile também impede que outra sessão/RDP do mesmo usuário abra simultaneamente o mesmo `%LocalAppData%`. Fechar a janela principal apenas minimiza para a bandeja por padrão.

## Pipeline de entrada

```text
Requisição HTTP
    │
    ├─ captura ReceivedAtUtc e RemoteIp imediatamente
    ├─ lê query string e parâmetros conhecidos/desconhecidos
    ├─ valida IP do dispositivo e token opcional
    ├─ persiste RawEvent
    ├─ tenta escrever no Channel<T>
    └─ responde rapidamente
             │
             ▼
       BackgroundService
             │
    ├─ normaliza evento e URI SIP
    ├─ encontra ocorrência correlacionável
    ├─ aplica transição idempotente
    ├─ recalcula intervalos e durações
    ├─ persiste numa transação curta
    └─ publica atualização para a UI
```

Os endpoints `/` e `/api/telefonia/evento` invocam o mesmo manipulador. O endpoint `/health` não expõe dados de telefone, credenciais ou detalhes internos; informa apenas estado do listener, porta, versão e horário UTC.

Uma requisição não autorizada não entra no pipeline. Um tipo de evento desconhecido, por outro lado, é um dado válido para diagnóstico: fica como `UNKNOWN` e não derruba o receptor.

Depois da allowlist global, a persistência vincula o evento ao telefone somente quando o `RemoteIp` da conexão coincide com o IP permitido daquele cadastro e, quando há MAC válido, ele também coincide. Essa identidade é revalidada no worker, inclusive ao recuperar eventos pendentes. Campos de telemetria nunca alteram `IpAddress`, `AllowedSourceIp`, comandos, credenciais ou estado habilitado; a atualização EF grava apenas `LastSeen`, modelo, firmware, ramal observado e registro.

## Modelo e correlação

Cada evento bruto tem identidade própria. Uma ligação consolidada usa um `Guid` interno e é procurada por:

```text
MAC normalizado + call_id textual + janela de correlação
```

`call_id` nunca é convertido para inteiro. A combinação não é uma chave eterna: depois que uma ocorrência termina e sai da janela configurável (12 horas por padrão), a reutilização do mesmo identificador cria outra ocorrência. Dois telefones com o mesmo `call_id` continuam independentes.

A consolidação serializa alterações conflitantes de uma mesma correlação e executa transações curtas. Eventos duplicados permanecem em `RawEvents`, mas não abrem intervalos de espera duplicados nem alteram horários já determinados. Eventos fora de ordem podem criar registros provisórios e preencher dados ausentes posteriormente.

As informações brutas (`local`, `remote`, `caller_id` e nome exibido pelo telefone) são preservadas. A identidade confiável do número vem do usuário da URI `remote`; o contato cadastrado no aplicativo tem precedência apenas na apresentação.

## Máquina de estados

Estados de domínio são apresentados com rótulos em português. As principais transições são:

| Evento | Efeito principal |
|---|---|
| `INCOMING` | cria/completa recebida em **Tocando** |
| `OUTGOING` | cria/completa efetuada em **Discando** |
| `ESTABLISHED` | marca atendimento e chamada em andamento |
| `HOLD` | inicia um intervalo de espera ainda aberto |
| `UNHOLD` | encerra o intervalo aberto |
| `TERMINATED` | encerra a ligação e qualquer espera aberta |
| `MISSED` | encerra como **Perdida** |
| `REJECTED` | encerra como **Rejeitada** |
| `REMOTE_CANCELED` | encerra como **Cancelada pelo chamador** |
| `CANCEL_OUT` | encerra como **Cancelada localmente** |
| `REMOTE_BUSY` | encerra como **Destino ocupado** |
| `TRANSFER_*` | registra tipo e resultado da transferência |

Eventos de dispositivo atualizam presença/registro, mas não criam ligação. Uma transição sem contexto suficiente deixa o registro **Incompleto** em vez de inventar dados.

### Isolamento das simulações

As ligações criadas pela simulação do **Diagnóstico** usam identificação própria. Elas continuam persistidas e visíveis no diagnóstico para inspeção do pipeline, mas não entram nos indicadores nem na lista de últimas ligações do Dashboard. Eventos simulados também não atualizam `LastSeen` ou o estado online dos telefones cadastrados.

## Tempo

Instantes são persistidos em UTC. A interface converte para o fuso local do Windows, esperado como `America/Sao_Paulo` (identificador equivalente no Windows), sem alterar o valor original.

```text
tempo tocando    = max(0, estabelecida - início)
tempo conectado  = max(0, término - estabelecida)
tempo em espera  = soma dos intervalos HOLD/UNHOLD válidos
tempo conversado = max(0, conectado - espera)
duração total    = max(0, término - início)
```

Uma espera sem `UNHOLD` termina no evento terminal. Ligações não atendidas têm tempo conectado e conversado igual a zero. Valores em andamento são calculados para exibição, sem regravar o banco a cada segundo.

## Persistência

O SQLite padrão é `%LocalAppData%\SCMJF\Telefonia\Data\telefonia.db`. As tabelas principais são `Devices`, `RawEvents`, `Calls`, `HoldIntervals`, `Contacts` e `CommandAudit`, com índices sobre MAC, IP, `call_id`, datas, ramais, direção e situação.

Migrations são aplicadas na inicialização antes do receptor aceitar tráfego. Operações de backup usam a API consistente do SQLite. A restauração exige confirmação, valida uma cópia em área pendente e encerra o aplicativo; a troca é aplicada somente no início seguinte, antes de criar o host, workers ou contextos EF, e gera um backup preventivo. O próprio banco ativo é recusado como origem. Históricos não são apagados sem retenção explicitamente configurada.

## Controle do Yealink

O cliente reutiliza `HttpClient` e envia o comando configurado para:

```text
http://{ip-do-telefone}/servlet?key={comando}
```

Usuário e senha são fornecidos por `NetworkCredential` ao desafio HTTP Basic/Digest, nunca incluídos na URL. Cada ação tem cancelamento, timeout curto e proteção contra cliques simultâneos. Não há repetição automática, pois repetir `ANSWER`, `CANCEL` ou `CALLEND` pode atingir uma chamada diferente.

O `CommandAudit` guarda tipo, comando, duração, código HTTP e resultado sanitizado. HTTP 200 significa **enviado**, não **confirmado**. O view model mantém um estado transitório como “Atendendo...” até receber `ESTABLISHED`.

## Comunicação com a interface

Workers não acessam objetos WPF diretamente. Atualizações são publicadas por contratos de notificação e aplicadas no `Dispatcher` da interface. Consultas são assíncronas, canceláveis e paginadas/virtualizadas para que histórico e diagnóstico não bloqueiem a thread visual.

Depois de uma gravação bem-sucedida, os repositórios publicam quais áreas de dados mudaram. O módulo visível atualiza somente quando a mudança lhe interessa, com uma consulta periódica curta como fallback para eventos perdidos. As coleções são sincronizadas incrementalmente e a atualização automática preserva campos ainda não salvos nos formulários de telefones e contatos.

O pop-up é uma janela WPF independente, empilhada por área útil do monitor e escala DPI. Além do evento inicial de chamada recebida, o evento específico de nova chamada atendida também abre o pop-up já conectado; isso cobre o atendimento diretamente no Yealink físico sem confundir ligações efetuadas. O telefone precisa enviar a Action URL `ANSWER_NEW_INCOMING` com o identificador da ligação. O encerramento de uma ligação fecha sua janela; falhas de comando a mantêm aberta com uma ação explícita de nova tentativa.

## Configuração

Configurações não secretas incluem endereço/porta do listener, dispositivos, allowlist, comandos, preferências da interface, correlação, retenção e backup. Credenciais e token são tratados como segredos e protegidos para o usuário atual do Windows.

Mudanças que afetam a URL do receptor — IP, porta ou token — exigem regenerar e reaplicar todas as Action URLs no telefone. Mudanças de listener também podem exigir atualização coordenada da regra de firewall.

## Observabilidade e privacidade

Serilog registra inicialização, listener, tipos de evento, correlação, processamento, comandos e erros sanitizados em arquivos diários. Os logs nunca devem conter senha, `Authorization`, token completo ou conteúdo DPAPI. Query strings são dados brutos potencialmente sensíveis; sua visualização e inclusão em diagnóstico devem ser controladas e sanitizadas.

Consulte [SEGURANCA.md](SEGURANCA.md) para limites de confiança e [TESTES_MANUAIS.md](TESTES_MANUAIS.md) para validação ponta a ponta.
