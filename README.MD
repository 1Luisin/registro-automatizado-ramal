# SCMJF Telefonia

Aplicativo desktop para Windows que integra computadores da Santa Casa de Misericórdia de Juiz de Fora a telefones IP Yealink pela rede interna. Ele recebe os eventos `Action URL` do telefone, consolida o ciclo de cada ligação, mantém o histórico local e permite enviar comandos de atender, recusar e encerrar ao aparelho.

> **Limitação importante:** o SCMJF Telefonia controla o Yealink, mas não transporta áudio para o computador. Ao atender, a chamada continua no telefone físico (normalmente no viva-voz). Esta versão não é um softphone e não implementa SIP, WebRTC nem captura de microfone.

O aplicativo foi projetado para operar sem internet. O banco, os logs, os backups e os segredos protegidos pertencem ao perfil do usuário do Windows; nenhum servidor externo é necessário.

## Visão geral

- Interface WPF em português, organizada com MVVM.
- receptor HTTP ASP.NET Core/Kestrel embutido, com endpoint legado e endpoint versionável;
- fila interna para responder rapidamente ao telefone e processar eventos em segundo plano;
- consolidação idempotente de eventos, inclusive duplicados, atrasados e fora de ordem;
- SQLite local por Entity Framework Core;
- controle remoto Yealink por HTTP Basic/Digest, sem credenciais na URL;
- credenciais protegidas por DPAPI no contexto do usuário atual;
- histórico, contatos, dispositivos, chamadas ativas, diagnóstico e configurações;
- pop-up WPF de chamada e operação pela bandeja do Windows;
- publicação Windows x64 autossuficiente e instalador Inno Setup.

Os endpoints padrão são:

```text
GET /
GET /api/telefonia/evento
GET /health
```

`/` e `/api/telefonia/evento` passam pelo mesmo pipeline. Eventos desconhecidos são preservados para diagnóstico e retornam HTTP 200 quando a requisição é autorizada e pôde ser enfileirada.

## Arquitetura

```text
SCMJF.Telefonia.sln
├── src/
│   ├── SCMJF.Telefonia.App/             WPF, MVVM, pop-up e bandeja
│   ├── SCMJF.Telefonia.Core/            domínio, contratos e máquina de estados
│   ├── SCMJF.Telefonia.Infrastructure/  EF Core, SQLite, DPAPI e cliente Yealink
│   └── SCMJF.Telefonia.Listener/        Kestrel, validação, fila e endpoints
├── tests/                               testes xUnit
├── docs/                                operação, arquitetura, testes e segurança
├── scripts/                             publicação, instalador e firewall
└── installer/                           projeto Inno Setup
```

O fluxo principal é:

```text
Yealink -> Kestrel -> validação de IP/token -> RawEvents -> Channel<T>
        -> processamento em segundo plano -> máquina de estados -> SQLite
        -> notificação thread-safe -> interface WPF
```

O comando enviado ao telefone apenas registra que a solicitação HTTP foi aceita. A confirmação definitiva vem de um evento posterior, por exemplo `ESTABLISHED` ou `TERMINATED`.

Detalhes e decisões estão em [docs/ARQUITETURA.md](docs/ARQUITETURA.md).

## Requisitos

### Desenvolvimento

- Windows 10 versão 1809 (build 17763) ou posterior, ou Windows 11, sempre em 64 bits;
- SDK .NET 10 (o `global.json` pede `10.0.100` e permite avançar até a feature band instalada mais recente);
- PowerShell 5.1 ou 7+;
- acesso à rede interna do telefone para testes reais;
- Inno Setup 6 apenas para gerar o instalador.

O runtime do .NET não precisa ser instalado nos computadores de destino quando for usada a publicação padrão autossuficiente.

O instalador bloqueia builds anteriores ao Windows 10 1809/17763. Em produção, use uma edição e um build do Windows ainda suportados pelo fabricante e atualizados pelo processo institucional.

As dependências NuGet usam Central Package Management em `Directory.Packages.props`; altere versões nesse arquivo, não em projetos isolados.

### Rede

- porta TCP configurada (padrão `8088`) disponível no computador;
- endereço IPv4 estável do computador receptor;
- regra de firewall limitada aos perfis `Domain` e `Private` e ao IP de cada telefone;
- telefone e computador com rota entre suas sub-redes;
- `Action URL` e controle remoto habilitados no Yealink.

Valores iniciais editáveis usados no cenário de referência:

| Campo | Valor inicial |
|---|---|
| Receptor | `172.18.2.6:8088` |
| Telefone | `172.18.93.168` |
| MAC | `805E0C22913E` |
| Ramal local | `STJF-2199` |
| Modelo | `SIP-T23G` |
| Firmware | `44.84.200.8` |

Não há usuário nem senha padrão.

## Executar em desenvolvimento

Na raiz do repositório:

```powershell
dotnet restore .\SCMJF.Telefonia.sln
dotnet build .\SCMJF.Telefonia.sln -c Debug --no-restore
dotnet run --project .\src\SCMJF.Telefonia.App\SCMJF.Telefonia.App.csproj
```

Na primeira execução, revise o telefone e a interface de escuta antes de configurar as URLs no equipamento. Se a porta estiver ocupada, o aplicativo continuará disponível para diagnóstico, mas o receptor não poderá iniciar até que a disputa seja resolvida ou a porta seja alterada.

Para localizar o processo que usa a porta padrão:

```powershell
Get-NetTCPConnection -LocalPort 8088 -State Listen |
    Select-Object LocalAddress, LocalPort, OwningProcess
```

Não encerre um processo sem identificar antes seu proprietário e sua função.

## Dados locais

Por padrão, os artefatos de execução ficam fora de `Program Files`:

| Conteúdo | Caminho |
|---|---|
| Banco SQLite | `%LocalAppData%\SCMJF\Telefonia\Data\telefonia.db` |
| Logs | `%LocalAppData%\SCMJF\Telefonia\Logs\` |
| Backups | `%LocalAppData%\SCMJF\Telefonia\Backups\` |

Atualizar ou desinstalar o aplicativo não deve remover esses diretórios. A restauração pela interface valida e prepara o backup, encerra o aplicativo e aplica a troca no próximo início, antes de abrir o SQLite. Para manutenção manual, feche pelo comando **Sair** da bandeja e mantenha um backup válido.

## Personalizar o toque de chamada

Em **Configurações → Windows e notificações → Toque da chamada**, use **Escolher**
para selecionar um arquivo MP3, WAV, WMA, M4A ou AAC. O botão **Testar som** permite
ouvir a faixa antes de salvar. O toque é reproduzido somente enquanto a chamada está
tocando e é interrompido quando ela é atendida, encerrada ou quando o pop-up é fechado.

O aplicativo mantém apenas o caminho local do arquivo. Se ele for movido, excluído ou
não puder ser reproduzido, o som padrão do Windows é usado automaticamente. Use
**Usar padrão** para remover a seleção personalizada.

Durante qualquer chamada ativa — tocando, discando, em andamento ou em espera — o
aplicativo mantém uma sessão nativa classificada como **Comunicações** no Windows.
As demais sessões de áudio são temporariamente ajustadas para 50% do volume que
tinham antes da ligação. O valor original é restaurado quando a última chamada
termina, inclusive quando existem várias chamadas simultâneas.

A interface utiliza transições curtas na abertura das janelas, troca de páginas e
conteúdo das abas, além de resposta animada nos botões. Essas transições respeitam a
configuração de acessibilidade do Windows para animações da área de trabalho.

## Configurar o Yealink

1. Cadastre o telefone no SCMJF Telefonia, confirme MAC, IP, ramal e comandos.
2. Mantenha inicialmente o receptor em modo de compatibilidade, restrito ao IP real do telefone.
3. Gere as URLs na tela do dispositivo ou use os modelos em [docs/CONFIGURACAO_YEALINK.md](docs/CONFIGURACAO_YEALINK.md).
4. No Yealink, preencha os campos `Action URL` correspondentes sem inserir usuário ou senha na URL.
5. Em **Características → Controle remoto**, autorize somente o IP do computador receptor, por exemplo `172.18.2.6`. Não use `any`.
6. No primeiro comando, confirme fisicamente no visor do aparelho a autorização solicitada.
7. Faça uma chamada controlada e confira os eventos brutos e a ligação consolidada em **Diagnóstico**.

Os nomes exatos dos menus variam entre modelo, firmware e idioma. Faça backup da configuração do telefone antes de alterações em lote.

## Configurar os catálogos Oracle

O formulário de pós-atendimento pode carregar opções do MV sem gravar no Oracle:

- matrículas ativas de `DBASGU.USUARIOS`, exibidas como `matrícula - nome completo`;
- setores ativos de `DBAMV.SETOR`;
- localidades de `DBAMV.LOCALIDADE`, exibidas somente quando vinculadas ao setor selecionado.

Em **Configurações → Catálogos Oracle (somente leitura)**, confirme o servidor,
informe um usuário com permissão de `SELECT` nesses objetos e digite a senha.
Use **Testar leitura dos catálogos** antes de habilitar a opção. A senha é protegida
por DPAPI para o usuário atual do Windows e não é salva no JSON de configurações.

As consultas são constantes, a sessão é aberta como transação somente leitura e o
aplicativo não expõe comandos SQL livres. Se o Oracle estiver indisponível, o
formulário continua usando os valores já conhecidos no banco local.

Quando a gravação direta estiver habilitada, o atendimento concluído gera, na mesma
transação Oracle, uma OS em `DBAMV.SOLICITACAO_OS` e o respectivo serviço em
`DBAMV.ITSOLICITACAO_OS`. O tipo da OS é fixo em `479 - TI - ATENDIMENTO TELEFÔNICO`
e o item obrigatório usa `1455 - TI - TRIAGEM`; nenhum dos dois pode ser alterado no
formulário. Consulte o contrato completo em
[docs/INTEGRACAO_ORACLE_SOLICITACAO_OS.md](docs/INTEGRACAO_ORACLE_SOLICITACAO_OS.md).

## Configurar o firewall

Visualize a alteração sem aplicá-la:

```powershell
.\scripts\configure-firewall.ps1 -WhatIf
```

Depois, abra o PowerShell como administrador e execute, informando os IPs exatos autorizados:

```powershell
.\scripts\configure-firewall.ps1 `
    -LocalPort 8088 `
    -RemoteAddress 172.18.93.168
```

O script cria no máximo uma regra, não inclui o perfil `Public` e recusa `Any`. Se uma regra gerenciada já existir com outra configuração, ele para sem substituí-la. Para uma mudança intencional, remova a regra do aplicativo e crie outra:

```powershell
.\scripts\remove-firewall-rule.ps1 -WhatIf
.\scripts\remove-firewall-rule.ps1
.\scripts\configure-firewall.ps1 -LocalPort 8088 -RemoteAddress 172.18.93.168
```

A remoção usa o nome interno e os marcadores do SCMJF Telefonia; ela não remove regras apenas por texto de exibição.

## Testar

Execute a suíte automatizada:

```powershell
dotnet test .\SCMJF.Telefonia.sln -c Release
```

Teste o receptor localmente:

```powershell
Invoke-RestMethod http://127.0.0.1:8088/health
```

Simule eventos somente em ambiente controlado e a partir de um IP autorizado. A tela **Diagnóstico** oferece uma simulação que percorre o mesmo pipeline interno dos eventos reais. O roteiro de aceite, incluindo o cenário `INCOMING → ESTABLISHED → TERMINATED`, está em [docs/TESTES_MANUAIS.md](docs/TESTES_MANUAIS.md).

## Publicar para Windows x64

```powershell
.\scripts\publish-win-x64.ps1 -AppVersion 1.0.0
```

O script usa `Release`, `win-x64`, `--self-contained true` e `PublishSingleFile=true`. Antes de publicar, ele substitui a pasta de saída inteira para impedir que arquivos obsoletos sejam distribuídos. A saída operacional esperada é:

```text
artifacts\publish\win-x64\
├── SCMJF.Telefonia.exe
├── SHA256SUMS.txt
└── scripts\
    ├── configure-firewall.ps1
    └── remove-firewall-rule.ps1
```

Use `-WhatIf` para inspecionar o comando e a limpeza prevista. Consulte a ajuda embutida do script com `Get-Help .\scripts\publish-win-x64.ps1 -Full` para parâmetros de configuração e saída.

O pacote operacional não inclui PDBs e o manifesto `SHA256SUMS.txt` permite conferir o executável recebido. Embora o executável principal seja publicado como arquivo único, componentes nativos podem ser extraídos pelo runtime para o diretório temporário do usuário. Distribua sempre a pasta inteira para preservar também os scripts de firewall.

## Gerar o instalador

Instale o Inno Setup 6 por um canal aprovado pela instituição. Em seguida:

```powershell
.\scripts\build-installer.ps1 -AppVersion 1.0.0
```

Para publicar e compilar numa única chamada:

```powershell
.\scripts\build-installer.ps1 -AppVersion 1.0.0 -PublishFirst
```

`AppVersion` deve ser o mesmo nas duas etapas. O script de publicação grava essa versão no executável, e o script do instalador interrompe a geração se encontrar uma versão diferente.

Saída esperada quando o compilador estiver disponível:

```text
artifacts\installer\SCMJF-Telefonia-Setup.exe
```

O instalador instala em `Program Files`, oferece atalhos e inicialização com o Windows, e preserva banco, logs e backups no perfil do usuário. Ao desinstalar pelo mesmo perfil do Windows, o valor `SCMJF Telefonia` da chave `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` é removido mesmo quando tiver sido criado posteriormente pela interface. O projeto não inclui certificado; portanto, os binários permanecem **não assinados** até que o processo institucional de assinatura seja aplicado.

## Solução de problemas

### HTTP 401 — não autenticado

- confira o usuário administrativo salvo para o telefone;
- substitua a credencial pela interface e teste novamente;
- confirme se o firmware habilita controle remoto autenticado;
- não coloque a credencial na URL nem compartilhe logs contendo dados sensíveis.

### HTTP 403 — controle remoto recusado

O telefone recusou o controle remoto. Em **Características → Controle remoto**, autorize o IP do computador receptor. Na primeira tentativa, confirme também a autorização no visor do Yealink. Nunca libere `any` para contornar o erro.

### Timeout ou telefone offline

- confirme IP, cabo/rede, VLAN e rota;
- teste conectividade de acordo com a política da rede;
- verifique se o IP cadastrado ainda pertence ao telefone;
- confira logs sanitizados e o estado do dispositivo;
- não aumente indiscriminadamente o timeout e não repita comandos de chamada automaticamente.

### Porta ocupada

- identifique o processo com `Get-NetTCPConnection`;
- feche outra instância pelo ícone da bandeja;
- confirme se uma instância anterior ainda está encerrando;
- altere a porta no aplicativo e no firewall e regenere todas as URLs do telefone.

### Evento não chega

- consulte `/health` localmente;
- confirme a URL, a porta, a regra de firewall e o IP de origem permitido;
- valide se o telefone está enviando para o IPv4 correto do computador;
- confira se o token é exigido e se a URL correspondente foi gerada novamente;
- veja eventos rejeitados e erros sanitizados em **Diagnóstico**.

### Comando retorna HTTP 200, mas nada acontece

HTTP 200 significa apenas que o comando foi enviado. Confirme o evento posterior, teste o comando configurável do firmware e verifique a autorização física no Yealink. Para recusa, alguns firmwares podem exigir `X` no lugar de `CANCEL`; teste isso apenas na tela de diagnóstico.

## Segurança e operação

- restrinja sempre o receptor por IP e, quando compatível com o equipamento, também por token;
- não versionar banco, backups, logs, arquivos DPAPI ou pacotes de diagnóstico;
- não expor a porta à internet;
- manter telefone, Windows e aplicativo atualizados pelo processo institucional;
- revisar o pacote de diagnóstico antes de compartilhá-lo;
- usar somente dados fictícios em testes fora da rede assistencial.

Veja [docs/SEGURANCA.md](docs/SEGURANCA.md) para o modelo de ameaças, tratamento de segredos e resposta a incidentes.

## Documentação adicional

- [Configuração do Yealink](docs/CONFIGURACAO_YEALINK.md)
- [Arquitetura](docs/ARQUITETURA.md)
- [Testes manuais](docs/TESTES_MANUAIS.md)
- [Segurança](docs/SEGURANCA.md)
