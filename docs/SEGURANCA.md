# Segurança

## Escopo e premissas

O SCMJF Telefonia recebe dados e envia comandos dentro da rede institucional. Ele não deve ser publicado na internet, não é um gateway SIP e não oferece áudio no computador. A segurança depende da combinação de controles do aplicativo, firewall do Windows, segmentação da rede, configuração do Yealink e proteção do perfil do usuário.

O conteúdo das chamadas — números, nomes exibidos, horários e setores — pode ser dado pessoal ou operacional sensível. A instituição deve definir base legal, perfis de acesso, retenção, backup e compartilhamento conforme suas políticas e a LGPD.

## Limites de confiança

```text
Telefone Yealink
  │ HTTP na rede interna
  ▼
Firewall do Windows ──> allowlist IP + token opcional ──> receptor Kestrel
                                                         │
                                                         ▼
perfil do usuário ──> DPAPI / SQLite / logs / backups / interface
```

Elementos fora do controle direto do aplicativo:

- segurança do firmware e da interface administrativa do telefone;
- confidencialidade física/lógica da VLAN;
- identidade real do chamador fornecida pela infraestrutura de voz;
- contas administrativas do Windows;
- cópias externas de banco, log, backup ou diagnóstico;
- processo institucional de assinatura e distribuição.

## Modelo de ameaças resumido

| Ameaça | Impacto | Controles |
|---|---|---|
| evento forjado | histórico/pop-up falso | firewall, IP cadastrado, token opcional, dispositivo habilitado |
| comando remoto indevido | atendimento/encerramento não autorizado | credencial DPAPI, autorização de IP no Yealink, estados de botão, sem repetição automática |
| captura de tráfego HTTP | exposição de metadados, token ou Basic | rede segmentada, acesso restrito, Digest quando oferecido, não expor à internet |
| roubo de arquivos locais | acesso a histórico/logs/backups | ACL do perfil, criptografia de disco, menor privilégio, retenção |
| vazamento por log/diagnóstico | segredos e dados pessoais | sanitização, pacote mínimo, revisão antes de compartilhar |
| injeção por parâmetro | erro, log forging, CSV formula | limites, parsing defensivo, saída codificada, sanitização de CSV/log |
| negação de serviço | receptor/fila/banco indisponível | allowlist, limites de requisição/fila, resposta rápida, transações curtas, rotação |
| regra de firewall ampla | acesso de outras redes | IP remoto exato, Domain/Private, recusa de `Any`, script idempotente |
| executável adulterado | execução de código | distribuição controlada, hash/assinatura institucional, CI protegido |

## Credenciais do Yealink

Usuário e senha são tratados por uma abstração de armazenamento de segredos e protegidos com DPAPI (`CurrentUser`). O aplicativo deve permitir salvar, substituir, remover, testar e apenas indicar a existência da credencial.

Nunca guardar a senha em:

- `appsettings.json` ou outro arquivo versionado;
- SQLite em texto claro;
- URL, query string ou argumento de linha de comando;
- logs e mensagens de exceção;
- pacote de diagnóstico;
- histórico de comandos;
- capturas de tela de documentação.

DPAPI no contexto do usuário protege o segredo em repouso contra leitura casual por outra conta, mas não protege contra código executado como o mesmo usuário, administrador comprometido ou perfil já desbloqueado. Use contas individuais, bloqueio de tela, proteção de endpoint e BitLocker conforme a política institucional.

Ao trocar a conta Windows, o blob DPAPI anterior não deve ser migrado como se continuasse legível. Cadastre novamente a credencial pelo novo usuário autorizado.

## Autenticação HTTP do controle remoto

O cliente envia:

```text
http://{ip-do-telefone}/servlet?key={comando}
```

`NetworkCredential` responde ao desafio Basic/Digest do telefone. Credencial não deve aparecer na URI e o cabeçalho `Authorization` nunca deve ser registrado. O host de destino deve vir de um dispositivo cadastrado e validado, não de URL livre fornecida por evento, evitando requisições arbitrárias.

Basic sobre HTTP não oferece confidencialidade contra alguém capaz de capturar tráfego. Digest reduz exposição direta da senha, mas não cifra os metadados. Use rede segmentada e restrita; quando modelo/firmware oferecer HTTPS validável, sua adoção deve passar por teste e política de certificados.

O cliente usa timeout curto, cancelamento e não repete automaticamente comandos de chamada. HTTP 200 confirma somente o envio; `ESTABLISHED`, `REJECTED` ou outro evento posterior confirma o efeito. Mensagens de 401/403/timeout são sanitizadas antes de persistência.

## Segurança do receptor

### Modo de compatibilidade

Aceita apenas origens associadas a dispositivos habilitados, por IP exato. A configuração inicial permite `172.18.93.168`; não use `any`, faixa ampla ou perfil `Public` para facilitar testes.

IP de origem é um controle de rede, não autenticação criptográfica. Em redes onde spoofing ou equipamento comprometido seja plausível, use segmentação, proteção de portas e token obrigatório como controles complementares.

Cada IP permitido pertence a no máximo um telefone habilitado. Um MAC informado na query só é aceito em conjunto com o `RemoteIp` daquele mesmo cadastro; não é possível usar o MAC de outro aparelho autorizado. `ip_tel` e `IP_CHANGED` são telemetria não confiável e não mudam o destino usado pelo cliente HTTP, evitando redirecionamento de comandos e credenciais. Mudanças reais de IP exigem alteração administrativa coordenada do cadastro e firewall.

### Token obrigatório

Quando habilitado, a requisição precisa satisfazer IP permitido **e** token correto. A comparação deve ser feita em tempo constante sobre representações de tamanho controlado. Token ausente ou inválido recebe a mesma resposta genérica; logs mostram no máximo um indicador/redação, nunca o valor completo.

O token aparece na query do telefone e trafega por HTTP. Portanto:

- não o trate como substituto de TLS ou segmentação;
- regenere todas as Action URLs ao rotacioná-lo;
- não copie URL completa para chamados ou documentação;
- sanitize query strings antes de log e pacote de diagnóstico;
- rotacione após suspeita de exposição.

### Endpoints

- `/` e `/api/telefonia/evento` aceitam somente eventos e usam a mesma política;
- `/health` retorna informações operacionais mínimas;
- nenhum endpoint expõe credenciais, banco, logs ou comandos administrativos;
- parâmetros desconhecidos são armazenados como dados, nunca executados;
- requisições têm limites de tamanho e quantidade compatíveis com Action URL;
- dados inválidos não derrubam o processo nem retornam detalhes internos.

O serviço deve capturar o IP direto da conexão. Cabeçalhos de proxy, como `X-Forwarded-For`, não devem substituir a origem sem proxy institucional explicitamente configurado e confiável.

## Firewall

O script cria uma regra com estas propriedades:

```text
Direção: entrada
Ação: permitir
Protocolo: TCP
Porta local: 8088 (configurável)
Perfis: Domain, Private
Endereço remoto: IP(s) exato(s) do(s) telefone(s)
```

Ele exige elevação, aceita `-WhatIf`, usa nome interno estável e marcadores de propriedade, não duplica regra e recusa substituir uma regra divergente. O script de remoção valida os mesmos marcadores e remove somente essa regra.

Após mudança de porta ou IP, faça uma alteração coordenada entre aplicativo, firewall e Action URLs. Não mantenha a regra antiga indefinidamente.

## Dados em repouso

Diretórios padrão:

```text
%LocalAppData%\SCMJF\Telefonia\Data
%LocalAppData%\SCMJF\Telefonia\Logs
%LocalAppData%\SCMJF\Telefonia\Backups
```

Use ACL herdada do perfil e criptografia de disco. Não mova esses arquivos para pasta pública ou compartilhamento sem controles equivalentes. O instalador não os remove durante atualização/desinstalação.

SQLite não é criptografado por padrão. Portanto, a confidencialidade do histórico depende do Windows/volume e dos controles de conta. Se houver requisito de criptografia de banco, ele precisa ser avaliado como evolução com biblioteca suportada, gestão de chaves e migração testada; renomear ou compactar o arquivo não é proteção.

Backups contêm o mesmo nível de sensibilidade do banco. Devem ter acesso restrito, retenção definida, verificação de integridade e descarte seguro. Uma restauração sempre requer confirmação: o arquivo é validado e preparado, o aplicativo encerra e a troca ocorre no próximo início, antes de qualquer acesso concorrente ao SQLite, com backup preventivo. Um lockfile exclusivo cobre também outras sessões do Windows. O banco ativo e a área pendente não são aceitos como origem; se o arquivo pendente se tornar inválido, ele é movido para quarentena e o banco atual continua em uso.

## Logs e diagnóstico

Pode ser registrado:

- inicialização/encerramento e versão;
- endereço de escuta e porta;
- IP remoto e tipo do evento;
- identificador interno/correlação necessária;
- resultado de processamento;
- comando não secreto, status HTTP e duração;
- exceção sanitizada.

Nunca registrar:

- senha, `Authorization` ou `NetworkCredential`;
- token completo;
- blob/arquivo DPAPI;
- URL que contenha token sem redação;
- stack trace ou exceção que incorpore credencial;
- conteúdo desnecessário de contato/chamada.

Serilog deve usar arquivos diários, rotação e retenção configurável. Dados controlados externamente devem ser estruturados como propriedade, não concatenados como template de mensagem, e caracteres de controle precisam ser neutralizados na apresentação.

O pacote de diagnóstico deve aplicar allowlist de arquivos, sanitizar configurações/query strings e excluir banco, backups e segredos por padrão. O usuário precisa revisar a lista antes de compartilhar.

## Exportação CSV

Nome, setor, observação e valores recebidos são não confiáveis. Na exportação, campos iniciados por `=`, `+`, `-` ou `@` devem ser tratados para impedir fórmula ao abrir em planilhas. Use UTF-8 com BOM, escape CSV correto e não exporte detalhes brutos ou tokens sem escolha explícita.

## Aplicativo desktop

- mutex evita duas instâncias e dois listeners concorrentes;
- botões incompatíveis com o estado ficam desabilitados;
- proteção contra múltiplos cliques impede comandos duplicados;
- tarefas em segundo plano atualizam WPF pelo `Dispatcher`;
- inicialização com Windows usa somente o usuário atual e não requer administrador;
- fechar pelo `X` minimiza; **Sair** encerra receptor e libera recursos;
- mensagens ao usuário não exibem stack trace, segredo ou URL autenticada.

O botão de firewall deve mostrar exatamente a mudança, pedir confirmação e só então solicitar elevação do Windows. Cancelar UAC é um resultado normal e não deve deixar alteração parcial.

## Desenvolvimento e cadeia de entrega

- pacotes NuGet devem ter versões centralizadas e revisadas;
- CI usa Windows e SDK .NET 10, com restore, build, test e publish;
- artefatos não devem conter banco, log, credencial ou configuração real;
- arquivos publicados devem passar por verificação antimalware institucional;
- dependências e SDK precisam de atualização planejada;
- branch protegida e revisão são recomendadas para alterações de segurança.

Não há certificado no repositório. O executável e o instalador são **não assinados** até o processo institucional aplicar uma assinatura Authenticode. Nunca armazene chave privada ou senha de certificado no repositório ou em script; use cofre de CI e agente de assinatura aprovado.

## Operação segura

Checklist para entrada em produção:

- [ ] IP do computador estável e inventariado;
- [ ] cada telefone tem IP/MAC conferidos;
- [ ] allowlist contém somente dispositivos necessários;
- [ ] firewall limita porta, perfis e IPs remotos;
- [ ] controle remoto do Yealink permite somente o receptor;
- [ ] credencial exclusiva e protegida foi testada;
- [ ] Action URLs não carregam credenciais;
- [ ] token habilitado quando suportado operacionalmente;
- [ ] retenção de logs/backups foi aprovada;
- [ ] diretórios têm ACL e volume protegido;
- [ ] build/instalador tiveram origem e hash verificados;
- [ ] procedimento de backup/restauração foi testado;
- [ ] responsáveis por incidente e suporte estão definidos.

## Resposta a incidente

Em suspeita de evento forjado, segredo exposto ou comando indevido:

1. preserve evidências sem divulgar dados pessoais;
2. pare o receptor pela interface se isso reduzir o impacto;
3. restrinja/remova temporariamente a regra específica do firewall;
4. remova/rotacione credenciais e token pelo fluxo aprovado;
5. revise a autorização de controle remoto no telefone;
6. identifique IP, MAC, horários UTC, versão e eventos relacionados;
7. não edite manualmente o banco original; trabalhe em cópia protegida;
8. acione segurança da informação e privacidade conforme política;
9. só retome após corrigir allowlist, telefone, rede e estação;
10. documente causa, alcance e ação preventiva.

Não envie banco, backup ou log bruto por e-mail/mensagem comum. Gere um pacote mínimo e sanitizado e use o canal institucional aprovado.

## Limitações conhecidas

- HTTP do Yealink não cifra Action URLs nem, necessariamente, comandos;
- IP allowlist não prova identidade criptográfica;
- DPAPI `CurrentUser` não protege um usuário já comprometido;
- SQLite padrão depende da proteção do volume para confidencialidade;
- binários sem assinatura podem gerar alerta e não comprovam editor;
- o aplicativo não transporta áudio; tentativas de habilitar portas SIP/RTP não corrigem essa limitação e ampliam a superfície de ataque.
