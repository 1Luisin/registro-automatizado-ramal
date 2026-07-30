# Testes manuais

Este roteiro valida a instalação e a integração ponta a ponta sem substituir os testes xUnit. Execute em uma estação de homologação, com telefone e ramal destinados ao teste, sem usar dados reais de pacientes.

Registre para cada caso: data/hora, versão do aplicativo, Windows, modelo/firmware, resultado esperado, resultado observado e evidência sanitizada. Não anexe senha, token, cabeçalho `Authorization`, arquivo DPAPI ou banco de produção.

## 1. Preparação

- Windows 10 versão 1809 (build 17763) ou posterior, ou Windows 11, sempre em 64 bits e atualizado;
- telefone Yealink acessível pela rede interna;
- IP estável para computador e telefone;
- URLs configuradas conforme [CONFIGURACAO_YEALINK.md](CONFIGURACAO_YEALINK.md);
- regra de firewall restrita ao IP do telefone;
- credencial de teste cadastrada pelo aplicativo;
- outro ramal para originar e receber chamadas;
- relógios do Windows, telefone e infraestrutura de voz sincronizados.

Anote os dados sem segredos:

| Item | Valor observado |
|---|---|
| Versão do SCMJF Telefonia | |
| Windows/build | |
| IP/porta do receptor | |
| IP do telefone | |
| MAC | |
| Modelo/firmware | |
| Ramal local | |

## 2. Verificações automatizadas de base

Na raiz do repositório:

```powershell
dotnet --info
dotnet restore .\SCMJF.Telefonia.sln
dotnet build .\SCMJF.Telefonia.sln -c Release --no-restore
dotnet test .\SCMJF.Telefonia.sln -c Release --no-build
```

Critério: todos os comandos terminam com código zero. Guarde a saída do pipeline como evidência. Não marque este item como aprovado se um projeto ou categoria tiver sido ignorado sem justificativa.

## 3. Primeira execução

1. Inicie o aplicativo em um perfil de usuário de teste.
2. Confirme que somente uma instância é aberta.
3. Verifique a criação dos diretórios em `%LocalAppData%\SCMJF\Telefonia`.
4. Confirme que o banco aparece em `Data\telefonia.db`.
5. Abra **Diagnóstico** e confira os caminhos exibidos.
6. Feche a janela pelo `X`.
7. Confirme que o ícone permanece na bandeja e que `/health` ainda responde.
8. Use **Sair** no menu da bandeja.
9. Confirme que `/health` deixa de responder e que uma nova execução pode adquirir a instância única.

Critério: fechar a janela não encerra o receptor; somente **Sair** finaliza o processo de forma limpa.

## 4. Health check e endpoints

Com o receptor ativo:

```powershell
$health = Invoke-RestMethod http://127.0.0.1:8088/health
$health | Format-List
```

Confirmar:

- `status` igual a `ok`;
- `listener` igual a `true`;
- `port` igual à porta configurada;
- `version` não vazio;
- `timestampUtc` válido e em UTC;
- ausência de credenciais, token, dados de chamadas e detalhes de exceção.

Para testar os endpoints de evento, a origem da requisição precisa estar autorizada. Prefira a ferramenta de simulação da tela **Diagnóstico**. Se a homologação autorizar temporariamente loopback, envie o mesmo evento para os dois caminhos e restaure a allowlist imediatamente depois:

```powershell
$query = 'evento=INCOMING&mac=805E0C22913E&ramal_local=STJF-2199&local=sip%3ASTJF-2199%40172.18.80.1&remote=sip%3A2197%40172.18.80.1&nome_remoto=Arthur&call_id=manual-endpoint-1'
Invoke-WebRequest -UseBasicParsing "http://127.0.0.1:8088/?$query"
Invoke-WebRequest -UseBasicParsing "http://127.0.0.1:8088/api/telefonia/evento?$query"
```

Critério: ambos usam a mesma validação e retornam rapidamente; dois eventos brutos são visíveis. Use `call_id` diferente em novo ensaio para não contaminar a correlação.

## 5. Cenário real de referência

Use a simulação de diagnóstico ou um teste automatizado com relógio controlado para reproduzir exatamente:

| Horário local em 24/07/2026 | Evento |
|---|---|
| `14:21:14` | `INCOMING` |
| `14:21:20` | `ESTABLISHED` |
| `14:21:29` | `TERMINATED` |

Parâmetros:

```text
mac=805E0C22913E
ip_tel=172.18.93.168
modelo=SIP-T23G
firmware=44.84.200.8
ramal_local=STJF-2199
local=sip:STJF-2199@172.18.80.1
remote=sip:2197@172.18.80.1
nome_remoto=Arthur
call_id=45452
caller_id=Arthur
```

Critério obrigatório:

```text
Quantidade: 1 ligação
Direção: Recebida
Ramal local: STJF-2199
Ramal remoto: 2197
Nome exibido: Arthur
Tempo tocando: 00:00:06
Tempo conectado: 00:00:09
Tempo conversado: 00:00:09
Tempo em espera: 00:00:00
Duração total: 00:00:15
Situação: Finalizada
```

Nos detalhes devem existir três eventos brutos, na ordem temporal, sem transformar `call_id` em inteiro.

## 6. Chamadas recebidas e pop-up

1. Ligue de outro ramal para `STJF-2199`.
2. Confirme que `INCOMING` abre o pop-up no canto inferior direito.
3. Verifique nome, ramal remoto, ramal local e cronômetro.
4. Navegue pelos botões usando teclado e confirme foco visível.
5. Clique **Atender** uma única vez.
6. Confirme o estado “Atendendo...” e botões protegidos contra clique repetido.
7. Se o telefone solicitar autorização física, confirme-a e repita o cenário desde o início.
8. Confirme que o áudio permanece no telefone.
9. Aguarde `ESTABLISHED`; confirme o estado ativo e a ação **Encerrar**.
10. Encerre e aguarde o evento terminal.

Critério: o pop-up reage aos eventos confirmatórios, não somente ao HTTP 200 do comando, e fecha ao receber evento terminal.

Repita em escalas de 100%, 125% e 150% e, se disponível, com dois monitores. Para duas chamadas simultâneas, os pop-ups devem ser empilhados sem sobreposição.

## 7. Recusa, perda e cancelamentos

Execute separadamente, sempre com novo `call_id`:

| Cenário | Sequência esperada | Situação final |
|---|---|---|
| não atender | `INCOMING → MISSED` | Perdida |
| recusar no aplicativo | `INCOMING → REJECTED/REMOTE_CANCELED/TERMINATED` | Rejeitada ou terminal compatível |
| origem desiste | `INCOMING → REMOTE_CANCELED` | Cancelada pelo chamador |
| cancelar saída | `OUTGOING → CANCEL_OUT` | Cancelada localmente |
| destino ocupado | `OUTGOING → REMOTE_BUSY` | Destino ocupado |

Critérios:

- conectado e conversado iguais a zero quando não houve atendimento;
- duração total nunca negativa;
- pop-up fecha ao evento terminal;
- botão **Recusar** só aparece em estado compatível;
- o histórico distingue os estados e direções.

Se `CANCEL` não funcionar no firmware, teste `X` na área de diagnóstico e documente modelo/firmware antes de alterar a configuração do dispositivo.

## 8. Espera

### HOLD/UNHOLD normal

1. Simule `INCOMING`, `ESTABLISHED`, `HOLD`, `UNHOLD` e `TERMINATED` com intervalos conhecidos.
2. Abra detalhes e confira um intervalo fechado.
3. Confirme que `tempo conversado = conectado - espera`.

### HOLD sem UNHOLD

1. Simule `INCOMING`, `ESTABLISHED`, `HOLD` e `TERMINATED`.
2. Confirme que o intervalo termina no horário de `TERMINATED`.

### Duplicidade

1. Envie o mesmo `HOLD` duas vezes.
2. Envie o mesmo `UNHOLD` duas vezes.

Critério: todos os eventos brutos permanecem visíveis, mas a espera é calculada uma única vez e nunca excede o tempo conectado.

## 9. Ordem, duplicidade e correlação

| Caso | Procedimento | Resultado esperado |
|---|---|---|
| fora de ordem | `ESTABLISHED`, depois `INCOMING`, depois `TERMINATED` | uma ligação completada |
| duplicado | repetir cada evento com mesmos dados | eventos brutos preservados, duração não duplicada |
| mesmo ID em dois aparelhos | mesmo `call_id`, MACs diferentes | duas ligações independentes |
| reutilização futura | repetir MAC/ID após janela de correlação | nova ocorrência |
| desconhecido | enviar `evento=EVENTO_FUTURO` | `UNKNOWN`, HTTP 200 e diagnóstico disponível |
| incompleto | omitir `remote` e completar depois | sem falha; registro completado quando possível |

Confirme `CorrelationOccurrence` e os identificadores internos distintos quando aplicável.

## 10. Parser e contatos

Na simulação, valide:

| Entrada | Resultado esperado |
|---|---|
| `sip:2197@172.18.80.1` | `2197` |
| `sips:STJF-2199@servidor;user=phone` | `STJF-2199` |
| valor externo codificado | número decodificado sem quebrar o pipeline |
| nome `José Ângelo` | acentos preservados |
| `remote` ausente | campo vazio, sem exceção |

Cadastre um contato interno diferente do nome do telefone. Critério: a interface prioriza o contato interno, os detalhes continuam mostrando o nome recebido e nenhum dado bruto é sobrescrito. Edite, pesquise e desative o contato; a desativação não deve apagar ligações históricas.

## 11. Histórico, filtros e CSV

1. Gere chamadas recebidas, efetuadas, perdidas e transferidas em datas/ramais diferentes.
2. Teste intervalo, nome, ramal, direção, situação, dispositivo, somente perdidas e somente transferidas.
3. Combine filtros e depois use **Limpar filtros**.
4. Ordene colunas e percorra páginas/rolagem virtualizada.
5. Exporte o resultado filtrado.
6. Abra o CSV em um editor hexadecimal ou ferramenta que identifique codificação.

Critério: somente os itens filtrados são exportados; o arquivo usa UTF-8 com BOM, mantém acentos, evita fórmulas executáveis em campos controlados por entrada e não trava a interface durante consulta grande.

## 12. Credenciais e comandos

1. Cadastre uma credencial de homologação.
2. Feche e reabra o aplicativo.
3. Confirme apenas o indicador “credencial configurada”, nunca a senha.
4. Teste autenticação, `OK` e `SPEAKER`.
5. Substitua a credencial e confirme que a antiga deixa de funcionar.
6. Remova-a e confirme que o indicador é limpo.
7. Inspecione logs, banco, configuração e pacote de diagnóstico.

Critério: senha, `Authorization`, token completo e blob DPAPI não aparecem em texto claro. As auditorias contêm comando, duração e status sanitizado. Nenhum comando de chamada é repetido automaticamente.

Erros a validar:

- credencial inválida: mensagem clara de 401;
- IP não autorizado no aparelho: orientação de 403 e confirmação física;
- telefone offline: mensagem após o limite de 8 segundos e nova tentativa com conexão renovada;
- falha de comando: pop-up permanece aberto com nova tentativa explícita.

## 13. Segurança do receptor

### Allowlist

1. Envie evento do IP cadastrado: deve ser aceito.
2. Envie de origem não cadastrada: deve ser rejeitado e não enfileirado.
3. Desative o dispositivo: sua origem deixa de ser aceita.

### Token

1. Em homologação, habilite token e regenere todas as URLs.
2. Teste token correto, ausente e incorreto.
3. Confirme que os dois endpoints aplicam a mesma regra.
4. Procure o token completo em logs e diagnóstico.

Critério: apenas IP permitido mais token correto são aceitos no modo obrigatório; comparação não revela diferença por prefixo; token não aparece integralmente em logs.

### Firewall

```powershell
.\scripts\configure-firewall.ps1 -WhatIf
.\scripts\configure-firewall.ps1 -LocalPort 8088 -RemoteAddress 172.18.93.168
.\scripts\configure-firewall.ps1 -LocalPort 8088 -RemoteAddress 172.18.93.168
.\scripts\remove-firewall-rule.ps1 -WhatIf
.\scripts\remove-firewall-rule.ps1
```

Critério: a segunda configuração não duplica a regra; perfis são somente Domain/Private; endereço remoto é exato; remoção afeta apenas a regra marcada do aplicativo.

## 14. Porta ocupada e instância única

1. Com o aplicativo aberto, tente iniciar uma segunda instância.
2. Confirme que ela não cria outro listener nem outro ícone de bandeja.
3. Em homologação, ocupe a porta configurada com ferramenta aprovada e inicie o aplicativo.

Critério: a interface explica a porta ocupada, permanece útil para diagnóstico e não escolhe outra porta silenciosamente. Depois de liberar a porta, o receptor pode ser iniciado de forma explícita.

## 15. Backup, integridade e restauração

1. Gere histórico identificável sem dados pessoais.
2. Execute backup manual enquanto o aplicativo está operando.
3. Confirme nome com data/hora e integridade do arquivo.
4. Habilite backup diário com retenção curta em homologação.
5. Confirme que somente backups excedentes gerenciados são removidos.
6. Solicite restauração e cancele na confirmação.
7. Repita e confirme; verifique que o aplicativo encerra sem substituir o banco durante a sessão ativa.
8. Inicie novamente, confirme no log que a restauração pendente foi aplicada antes da abertura do banco e verifique a criação do backup preventivo.
9. Abra o histórico restaurado e reinicie mais uma vez para confirmar que a operação não se repete.

Critério: cópia consistente, restauração confirmada e aplicada somente no início seguinte, dados preservados e nenhum histórico apagado sem configuração explícita. O banco ativo não pode ser escolhido como arquivo de restauração.

## 16. Inicialização com Windows

1. Habilite a opção no aplicativo sem elevação administrativa.
2. Termine a sessão de teste e entre novamente.
3. Confirme início minimizado na bandeja e receptor ativo.
4. Desabilite a opção.
5. Entre novamente e confirme que o aplicativo não inicia.

Critério: alteração somente para o usuário atual e reversível pela interface.

## 17. Publicação e instalador

Em uma estação Windows com SDK .NET 10:

```powershell
.\scripts\publish-win-x64.ps1 -AppVersion 1.0.0
.\scripts\build-installer.ps1 -AppVersion 1.0.0
```

Valide em máquina Windows 10 versão 1809/build 17763 ou posterior e em Windows 11, ambos de 64 bits e sem runtime .NET instalado:

- execução a partir da pasta publicada;
- instalação em `Program Files`;
- atalho no menu Iniciar;
- tarefa opcional de atalho na área de trabalho;
- tarefa opcional de inicialização com Windows;
- atualização sobre versão anterior;
- desinstalação;
- remoção do valor `SCMJF Telefonia` em `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, inclusive quando a inicialização tiver sido habilitada pela interface depois da instalação;
- preservação de `Data`, `Logs` e `Backups` no perfil do usuário.

Critério: o aplicativo funciona sem instalar o runtime; executável e instalador exibem a mesma versão; o desinstalador remove a inicialização automática e não remove dados do usuário. Registre que os binários são não assinados enquanto não houver certificado institucional.

## 18. Operação offline e desempenho

1. Desconecte apenas o acesso à internet, mantendo a rede interna de homologação.
2. Confirme receptor, histórico e controle do telefone.
3. Carregue volume representativo de eventos e navegue no histórico.
4. Altere filtros rapidamente para exercitar cancelamento.
5. Minimize por período representativo e acompanhe CPU/memória.
6. Encerre durante atividade e confirme desligamento gracioso.

Critério: nenhuma função básica depende da internet; a interface continua responsiva; consultas canceladas não sobrescrevem resultados mais novos; não há crescimento contínuo de recursos.

### 18.1 Isolamento das simulações

1. Anote os indicadores, as últimas ligações e o total de telefones online no Dashboard.
2. Execute no **Diagnóstico** uma sequência completa de simulação.
3. Confirme que os eventos e a ligação simulados continuam visíveis no Diagnóstico.
4. Volte ao Dashboard sem usar o botão de recarregar.

Critério: a simulação não altera recebidas, efetuadas, perdidas, tempo médio, ligações em andamento, últimas ligações ou presença online do Dashboard.

### 18.2 Atualização automática dos módulos

1. Mantenha aberto cada módulo que exibe dados operacionais e gere, em outra origem, uma alteração relevante: evento de chamada, dispositivo, contato ou auditoria de comando.
2. Confirme que a tela visível recebe a alteração sem navegação e sem atualização manual.
3. Inicie a edição de um telefone ou contato, altere um campo sem salvar e provoque outra atualização do mesmo cadastro.
4. Aguarde também o intervalo periódico de fallback.

Critério: listas e indicadores visíveis se atualizam automaticamente; rajadas são consolidadas sem travar a interface; texto ainda não salvo em formulário não é sobrescrito.

### 18.3 Chamadas controladas pelo telefone físico

1. Confirme no Yealink que a Action URL `ANSWER_NEW_INCOMING` aponta para o receptor e inclui o `call_id`.
2. Ligue de outro ramal e atenda usando somente o botão do telefone, sem clicar no aplicativo.
3. Confirme que o evento de atendimento/estabelecimento abre o pop-up já no estado em andamento, com dados e controles da chamada.
4. Inicie outra ligação diretamente pelo Yealink e confirme que o pop-up aparece durante a discagem, sem precisar abrir ou recarregar uma tela.
5. Com o auto-refresh em andamento, use **Atender** e **Encerrar** no pop-up e na tela de ligações ativas.
6. Encerre no telefone e confirme que o pop-up fecha.

Critério: tanto o atendimento físico de uma chamada recebida quanto uma chamada originada no Yealink abrem um único pop-up com estado e controles atualizados. Nenhum clique é descartado durante a atualização automática.

### 18.4 Rolagem de páginas e listas

1. Percorra com a roda do mouse todas as páginas que possuem conteúdo vertical.
2. Repita sobre listas, grades, menus suspensos e janelas com rolagem interna.
3. Em uma lista aninhada, alcance o início e o fim e continue girando a roda.
4. Use `Shift` com a roda em um conteúdo horizontal e teste também teclado, barra de rolagem e toque, quando disponíveis.

Critério: a rolagem é suave e contínua, a lista entrega o movimento à página ao atingir o limite, e listas extensas continuam virtualizadas sem travamentos.

## 19. Registro de aceite

| Grupo | Aprovado | Evidência/observação |
|---|---:|---|
| Build e testes automatizados | ☐ | |
| Primeira execução e banco | ☐ | |
| Kestrel e health | ☐ | |
| Endpoint legado e definitivo | ☐ | |
| Cenário 6/9/15 segundos | ☐ | |
| Pop-up e comandos | ☐ | |
| Correlação/idempotência | ☐ | |
| Histórico, contatos e CSV | ☐ | |
| Credenciais e sanitização | ☐ | |
| Allowlist, token e firewall | ☐ | |
| Backup/restauração | ☐ | |
| Bandeja e inicialização | ☐ | |
| Publicação/instalação | ☐ | |
| Windows 10 1809+/Windows 11 x64 e offline | ☐ | |

Uma falha de segurança, perda de evento bruto, duração incorreta, exposição de segredo ou exclusão inesperada de dados bloqueia a aprovação.
