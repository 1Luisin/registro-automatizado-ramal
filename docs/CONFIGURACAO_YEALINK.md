# Configuração do Yealink

Este guia configura um telefone Yealink para enviar eventos ao SCMJF Telefonia e receber comandos de controle remoto. Os nomes e a distribuição dos menus variam conforme modelo, firmware e idioma; os exemplos usam o cenário validado do SIP-T23G, mas todos os valores permanecem editáveis.

> Não inclua usuário ou senha administrativa em nenhuma URL. Faça backup da configuração do telefone antes de alterar Action URLs, especialmente quando aplicar mudanças em vários aparelhos.

## 1. Levantar os dados

Registre e confirme com a equipe de rede:

| Campo | Exemplo de referência | Observação |
|---|---|---|
| Nome do dispositivo | `Recepção - STJF-2199` | livre e editável |
| IPv4 do computador receptor | `172.18.2.6` | deve permanecer estável |
| Porta do receptor | `8088` | TCP; não expor à internet |
| IPv4 do telefone | `172.18.93.168` | usado na allowlist e no firewall |
| MAC | `805E0C22913E` | 12 hexadecimais; normalizado pelo aplicativo |
| Ramal local | `STJF-2199` | é texto e pode conter letras/hífen |
| Modelo | `SIP-T23G` | informativo e usado em diagnóstico |
| Firmware | `44.84.200.8` | confirme antes de escolher comandos alternativos |
| Usuário administrativo | sem padrão | salvo somente pelo armazenamento protegido |
| Senha administrativa | sem padrão | nunca registrar neste documento |

Também confirme se existe rota entre a rede do telefone e `172.18.2.6` e se a política institucional permite o tráfego.

## 2. Cadastrar o dispositivo no aplicativo

Na tela **Telefones**, crie ou edite o dispositivo e preencha:

- nome do dispositivo;
- IP do telefone;
- MAC;
- ramal local;
- modelo e firmware;
- IP de origem permitido, normalmente igual ao IP do telefone;
- comandos `ANSWER`, `CANCEL` e `CALLEND`, ou os equivalentes validados para o firmware;
- usuário e senha administrativa, sem reutilizar credenciais pessoais;
- estado habilitado.

Comandos iniciais:

| Ação | Comando inicial | Observação |
|---|---|---|
| Atender | `ANSWER` | costuma atender no viva-voz do telefone |
| Recusar | `CANCEL` | alguns firmwares podem exigir `X` |
| Encerrar | `CALLEND` | usar somente em chamada ativa |
| Viva-voz | `SPEAKER` | teste de diagnóstico |
| Confirmação | `OK` | teste de diagnóstico |

Use `X` apenas como teste controlado de recusa na tela **Diagnóstico**. Não altere globalmente o comando sem validar o modelo e firmware.

## 3. Configurar o receptor

Configuração inicial:

```text
Endereço de escuta: 0.0.0.0
Porta: 8088
Modo de segurança: Compatibilidade
IP permitido: 172.18.93.168
Token: desabilitado inicialmente
```

`0.0.0.0` é um endereço de escuta, não um endereço que o telefone possa acessar. As URLs devem usar o IPv4 real do computador, neste exemplo `172.18.2.6`.

Antes de editar o telefone, teste no computador:

```powershell
Invoke-RestMethod http://127.0.0.1:8088/health
```

A resposta deve indicar `status`, `listener`, `port`, `version` e `timestampUtc`. O health check não valida firewall, rota a partir da VLAN do telefone nem autenticação de controle remoto.

## 4. Configurar o firewall do Windows

Em um PowerShell elevado, use o script do repositório:

```powershell
.\scripts\configure-firewall.ps1 `
    -LocalPort 8088 `
    -RemoteAddress 172.18.93.168
```

A regra aceita apenas TCP, entrada, perfis `Domain`/`Private` e os IPs informados. Para vários telefones, passe uma lista explícita:

```powershell
.\scripts\configure-firewall.ps1 `
    -LocalPort 8088 `
    -RemoteAddress 172.18.93.168,172.18.93.169
```

O script não aceita `Any`. Sempre use `-WhatIf` primeiro em ambientes controlados por mudança formal.

## 5. Autorizar o computador no Yealink

Na interface administrativa do telefone, procure:

```text
Características → Controle remoto
```

Autorize somente:

```text
172.18.2.6
```

Não use `any`, `0.0.0.0/0` nem a sub-rede inteira. No primeiro comando, alguns firmwares exibem uma confirmação no visor. Confirme fisicamente no telefone e repita uma única vez a ação.

Se houver HTTP 403, revise essa autorização antes de trocar credenciais. Se houver HTTP 401, revise a credencial administrativa salva no aplicativo.

## 6. Action URLs

### Base recomendada

```text
http://172.18.2.6:8088/api/telefonia/evento
```

O endpoint legado continua aceito para telefones já configurados:

```text
http://172.18.2.6:8088/
```

Para novas instalações, prefira `/api/telefonia/evento`. Os dois caminhos usam o mesmo processamento.

### Variáveis usadas pelo Yealink

As variáveis abaixo são inseridas pelo telefone quando o firmware oferece o valor:

| Variável | Destino | Exemplo depois da expansão |
|---|---|---|
| `$mac` | `mac` | `805E0C22913E` |
| `$ip` | `ip_tel` | `172.18.93.168` |
| `$model` | `modelo` | `SIP-T23G` |
| `$firmware` | `firmware` | `44.84.200.8` |
| `$active_user` | `ramal_local` | `STJF-2199` |
| `$local` | `local` | `sip:STJF-2199@172.18.80.1` |
| `$remote` | `remote` | `sip:2197@172.18.80.1` |
| `$display_remote` | `nome_remoto` | `Arthur` |
| `$call_id` | `call_id` | `45452` |
| `$callerID` | `caller_id` | `Arthur` |
| `$calledNumber` | `numero_chamado` | `2197` |

A disponibilidade e a grafia das variáveis dependem do firmware. Não substitua `$call_id` por um número fixo. O aplicativo trata `call_id` e `ramal_local` como texto.

### Chamada recebida

```text
http://172.18.2.6:8088/api/telefonia/evento?evento=INCOMING&mac=$mac&ip_tel=$ip&modelo=$model&firmware=$firmware&ramal_local=$active_user&local=$local&remote=$remote&nome_remoto=$display_remote&call_id=$call_id&caller_id=$callerID
```

### Chamada efetuada

```text
http://172.18.2.6:8088/api/telefonia/evento?evento=OUTGOING&mac=$mac&ramal_local=$active_user&local=$local&remote=$remote&nome_remoto=$display_remote&numero_chamado=$calledNumber&call_id=$call_id
```

### Demais eventos de ligação

Use a URL correspondente em cada campo Action URL do telefone:

```text
ESTABLISHED
http://172.18.2.6:8088/api/telefonia/evento?evento=ESTABLISHED&mac=$mac&ramal_local=$active_user&local=$local&remote=$remote&nome_remoto=$display_remote&call_id=$call_id

TERMINATED
http://172.18.2.6:8088/api/telefonia/evento?evento=TERMINATED&mac=$mac&ramal_local=$active_user&local=$local&remote=$remote&nome_remoto=$display_remote&call_id=$call_id

MISSED
http://172.18.2.6:8088/api/telefonia/evento?evento=MISSED&mac=$mac&ramal_local=$active_user&local=$local&remote=$remote&nome_remoto=$display_remote&call_id=$call_id

REJECTED
http://172.18.2.6:8088/api/telefonia/evento?evento=REJECTED&mac=$mac&ramal_local=$active_user&local=$local&remote=$remote&nome_remoto=$display_remote&call_id=$call_id

CANCEL_OUT
http://172.18.2.6:8088/api/telefonia/evento?evento=CANCEL_OUT&mac=$mac&ramal_local=$active_user&local=$local&remote=$remote&nome_remoto=$display_remote&call_id=$call_id

REMOTE_BUSY
http://172.18.2.6:8088/api/telefonia/evento?evento=REMOTE_BUSY&mac=$mac&ramal_local=$active_user&local=$local&remote=$remote&nome_remoto=$display_remote&call_id=$call_id

REMOTE_CANCELED
http://172.18.2.6:8088/api/telefonia/evento?evento=REMOTE_CANCELED&mac=$mac&ramal_local=$active_user&local=$local&remote=$remote&nome_remoto=$display_remote&call_id=$call_id

HOLD
http://172.18.2.6:8088/api/telefonia/evento?evento=HOLD&mac=$mac&ramal_local=$active_user&local=$local&remote=$remote&nome_remoto=$display_remote&call_id=$call_id

UNHOLD
http://172.18.2.6:8088/api/telefonia/evento?evento=UNHOLD&mac=$mac&ramal_local=$active_user&local=$local&remote=$remote&nome_remoto=$display_remote&call_id=$call_id

TRANSFER
http://172.18.2.6:8088/api/telefonia/evento?evento=TRANSFER&mac=$mac&ramal_local=$active_user&local=$local&remote=$remote&nome_remoto=$display_remote&call_id=$call_id

BLIND_TRANSFER
http://172.18.2.6:8088/api/telefonia/evento?evento=BLIND_TRANSFER&mac=$mac&ramal_local=$active_user&local=$local&remote=$remote&nome_remoto=$display_remote&call_id=$call_id

ATTENDED_TRANSFER
http://172.18.2.6:8088/api/telefonia/evento?evento=ATTENDED_TRANSFER&mac=$mac&ramal_local=$active_user&local=$local&remote=$remote&nome_remoto=$display_remote&call_id=$call_id

TRANSFER_FAILED
http://172.18.2.6:8088/api/telefonia/evento?evento=TRANSFER_FAILED&mac=$mac&ramal_local=$active_user&local=$local&remote=$remote&nome_remoto=$display_remote&call_id=$call_id

TRANSFER_FINISHED
http://172.18.2.6:8088/api/telefonia/evento?evento=TRANSFER_FINISHED&mac=$mac&ramal_local=$active_user&local=$local&remote=$remote&nome_remoto=$display_remote&call_id=$call_id

FORWARD_INCOMING
http://172.18.2.6:8088/api/telefonia/evento?evento=FORWARD_INCOMING&mac=$mac&ramal_local=$active_user&local=$local&remote=$remote&nome_remoto=$display_remote&call_id=$call_id

ANSWER_NEW_INCOMING
http://172.18.2.6:8088/api/telefonia/evento?evento=ANSWER_NEW_INCOMING&mac=$mac&ramal_local=$active_user&local=$local&remote=$remote&nome_remoto=$display_remote&call_id=$call_id
```

### Eventos do dispositivo

```text
PHONE_STARTED
http://172.18.2.6:8088/api/telefonia/evento?evento=PHONE_STARTED&mac=$mac&ip_tel=$ip&modelo=$model&firmware=$firmware&ramal_local=$active_user

REGISTERED
http://172.18.2.6:8088/api/telefonia/evento?evento=REGISTERED&mac=$mac&ip_tel=$ip&modelo=$model&firmware=$firmware&ramal_local=$active_user

UNREGISTERED
http://172.18.2.6:8088/api/telefonia/evento?evento=UNREGISTERED&mac=$mac&ip_tel=$ip&modelo=$model&firmware=$firmware&ramal_local=$active_user

REGISTER_FAILED
http://172.18.2.6:8088/api/telefonia/evento?evento=REGISTER_FAILED&mac=$mac&ip_tel=$ip&modelo=$model&firmware=$firmware&ramal_local=$active_user

IP_CHANGED
http://172.18.2.6:8088/api/telefonia/evento?evento=IP_CHANGED&mac=$mac&ip_tel=$ip&modelo=$model&firmware=$firmware&ramal_local=$active_user

AUTOP_FINISHED
http://172.18.2.6:8088/api/telefonia/evento?evento=AUTOP_FINISHED&mac=$mac&ip_tel=$ip&modelo=$model&firmware=$firmware&ramal_local=$active_user
```

Se o firmware não oferecer uma variável em determinado evento, remova apenas o par `nome=valor` indisponível; não preencha dados inventados. O aplicativo preserva campos ausentes e tenta completar a ligação com eventos posteriores.

Por segurança, `ip_tel` é apenas telemetria: nem mesmo `IP_CHANGED` altera automaticamente o endereço usado para comandos ou a allowlist. Se o telefone mudar de IP, atualize o cadastro e a regra de firewall por um fluxo administrativo, regenere as URLs quando necessário e teste novamente. Telefones habilitados não podem compartilhar o mesmo IP de origem permitido.

### URLs com token

Habilite token somente depois de atualizar **todas** as URLs do telefone. A tela do aplicativo deve gerar o valor correto. Conceitualmente, o sufixo é:

```text
&token=VALOR_GERADO_NO_APLICATIVO
```

Não copie token real para documentação, chamado, captura de tela ou mensagem. Como Action URL usa HTTP na rede interna, o token pode ser observado por quem consegue capturar esse tráfego; ele complementa, mas não substitui, segmentação, allowlist por IP e firewall.

## 7. Aplicar as URLs no telefone

1. Abra a interface administrativa do Yealink por uma estação autorizada.
2. Localize a seção de Action URL/URL de ação.
3. Associe cada URL ao evento de mesmo nome oferecido pelo firmware.
4. Salve e aguarde a aplicação da configuração.
5. Se o telefone reiniciar, confirme o estado `REGISTERED` no diagnóstico.
6. Não faça provisionamento em massa antes de validar um único telefone.

O gerador no SCMJF Telefonia é a fonte preferencial porque aplica IP, porta e modo de token atuais e reduz erros de digitação.

## 8. Primeiro teste

1. Abra **Diagnóstico** e confirme que o receptor está ativo em `0.0.0.0:8088`.
2. Confirme que o IP do telefone aparece na allowlist.
3. Faça uma chamada para o ramal configurado.
4. Verifique a chegada de `INCOMING` e o pop-up.
5. Clique **Atender** uma vez.
6. Se o visor pedir autorização, confirme fisicamente e repita o teste.
7. Confirme `ESTABLISHED`, fale pelo telefone e encerre.
8. Confirme `TERMINATED` e uma única ligação no histórico.
9. Abra os detalhes e compare URI bruta, ramais, horários e linha do tempo.

Áudio e microfone permanecem no Yealink durante todo o teste.

## 9. Diagnóstico

### Nenhum evento recebido

- teste `/health` no próprio computador;
- confirme o IPv4 do computador usado nas URLs;
- confira porta, Action URL, rota e regra de firewall;
- confirme que a regra está no perfil de rede ativo;
- procure erro de DNS somente se tiver usado nome em vez de IP;
- veja se o telefone aplicou/reiniciou a configuração.

### Evento recebido como não autorizado

- compare o IP remoto registrado com `AllowedSourceIp`;
- corrija DHCP/reserva caso o telefone tenha mudado de IP;
- confira o token sem expô-lo em logs;
- não libere uma faixa maior apenas para concluir o teste.

### Nome ou ramal incorreto

- preserve `remote` e confira a URI nos detalhes;
- confirme se `$remote` existe nesse evento/firmware;
- lembre que `$display_remote` e `$callerID` podem vir da agenda local do telefone;
- cadastre o contato interno pelo ramal confiável, sem alterar o dado bruto.

### Controle remoto falha

- 401: substitua a credencial protegida;
- 403: autorize o IP em **Características → Controle remoto** e confirme o visor;
- timeout: valide IP, rota e disponibilidade do telefone;
- HTTP 200 sem transição: aguarde o evento definitivo e valide o comando do firmware;
- nunca repita automaticamente um comando de chamada.

Para um roteiro completo, consulte [TESTES_MANUAIS.md](TESTES_MANUAIS.md).
