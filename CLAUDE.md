# Controle PC: contexto do projeto

Este arquivo resume a conversa em que o projeto foi feito, para outra sessão do Claude continuar sem ter que redescobrir nada. Situação em 22/12/2026, versão 2.0.1. As mudanças da 2.1.0 são de 25/12/2026.

## O que é

Um app Android que controla o PC pela rede local (mouse, teclado, atalhos, mídia, energia), no estilo do Unified Remote. São três programas: o app, o servidor Windows e o servidor Linux.

O dono do projeto fala português do Brasil. Responda em pt-BR; a interface, os nomes no código do servidor e os comentários também são em português. O código do app usa nomes em inglês, com comentários em português.

## Decisões do dono (não reabrir sem motivo)

- **Uso pessoal, só em rede local.** Não vai para a Play Store nem para a Microsoft Store. A 2.1.0 abriu uma exceção para o Tailscale, a pedido de `gabrielniimi`.
- **Genérico:** os executáveis têm de funcionar em qualquer PC e celular, sem instalar dependências. Nada fixo de uma máquina só.
- **Segurança:** a versão 1 não tinha senha, por escolha dele. Quando o servidor passou a controlar o UAC, ele pediu **senha e também aprovação** de cada celular no PC, porque sem isso qualquer aparelho da rede poderia virar administrador. O que é digitado continua sem criptografia (sem TLS).
- **Linux:** o alvo é CachyOS com KDE Plasma em Wayland. Ele pediu para **não testar em máquina virtual**. Não proponha VM nem WSL: confira contra as fontes do KDE e do kernel e peça a saída de `controle-pc --testar`.
- **Teclas e gestos pedidos por ele:** Windows, Shift+Tab, Esc e atalhos comuns no app; dois dedos rolam a página, e um toque com dois dedos é o botão direito.

## Estrutura

| Caminho | O que é |
|---|---|
| `PROTOCOLO.md` | Contrato entre o app e os servidores. **Fica na raiz:** os testes dos dois lados leem este arquivo |
| `servidor/Nucleo` | C#/.NET 10, comum aos dois sistemas: TCP, senha, controles, rede |
| `servidor/Windows` | Programa da bandeja em WinForms, serviço e ajudante do UAC |
| `servidor/Linux` | Janela em Avalonia, mouse e teclado virtuais, `instalar.sh` |
| `servidor/Testes` | xUnit. Só roda no Windows (`net10.0-windows`), mas cobre também o código Linux que não depende do sistema |
| `servidor/empacotar.cs` | Gera o `.tar.gz` do Linux com as permissões de execução, a partir do Windows |
| `android/` | App em Kotlin e Jetpack Compose (minSdk 26, targetSdk 36) |
| `gerar.ps1` | Gera tudo em `entrega/` (pasta fora do Git) |

### Fora do repositório, de propósito

- `android/controlepc.jks` e `android/keystore.properties`: a chave que assina o app. O dono tem os arquivos. **Nunca os publique nem mostre a senha.** Um APK assinado com outra chave não instala por cima do atual.
- `android/local.properties`: caminho do SDK e, opcionalmente, `build.dir` para tirar a pasta de build de um caminho longo demais.
- `entrega/`: os executáveis. Só o `ControlePC.exe` já passa dos 100 MB que o GitHub aceita por arquivo no Git. Os prontos ficam nas [Releases](https://github.com/GustavoGovetri/controle-pc/releases).

## Como gerar e testar

Precisa do SDK do .NET 10, do Android Studio e do SDK do Android (plataforma 37.0 e build-tools 37.0.0; o Gradle está proibido de baixar outros por `android.builder.sdkDownload=false`).

```powershell
.\gerar.ps1                                    # tudo, em entrega\
dotnet test servidor\Testes\Testes.csproj      # 92 testes
cd android; .\gradlew.bat testDebugUnitTest lintRelease   # 69 testes
```

- O `JAVA_HOME` pode ser o `jbr` do Android Studio; sem `JAVA_HOME`, o `gerar.ps1` usa esse.
- Este projeto não deixa ferramentas instaladas no PC do dono. A 2.0.1 foi gerada com versões portáteis (.NET SDK, Java 21 e linha de comando do Android em uma pasta temporária, com `DOTNET_CLI_HOME`, `NUGET_PACKAGES`, `GRADLE_USER_HOME` e `ANDROID_USER_HOME` apontando para ela), apagadas no fim. Pergunte antes de instalar algo.
- Ao mudar a versão: `<Version>` nos dois `.csproj` do servidor, e `versionName` e `versionCode` em `android/app/build.gradle.kts`.
- Sem a chave de assinatura, o `gerar.ps1` para na etapa do app. Use `.\gradlew.bat assembleDebug`, ou crie a sua chave e um `keystore.properties` com `storeFile`, `storePassword`, `keyAlias` e `keyPassword`.
- Para testar o servidor sem mexer no firewall nem se anunciar na rede: `ControlePC.exe --local --minimizado --dados <pasta>`. É também o único modo que aceita um emulador neste mesmo PC, e nele o ajudante do UAC fica desligado.

## Como funciona

### Protocolo (versão 2)

TCP 9600, um JSON por linha. Entrada: `hello` → `auth` → `welcome`, `pending` ou `denied`. A senha nunca passa pela rede: o app prova que a sabe com PBKDF2 e HMAC, e guarda só a chave derivada. Cinco erros bloqueiam o endereço por 1 minuto. O app acha o PC por mDNS (`_controlepc._tcp`), QR code ou IP digitado. As versões 1 e 2 não conversam; cada lado pede para atualizar o outro.

Os controles (mídia, vídeo, apresentação etc.) são arquivos JSON no servidor, com botões e ações. As ações não vão para o celular. Mudar um arquivo atualiza o app na hora.

### Só rede local

`Rede.Aceita` recusa quem não vem de 10.x, 172.16–31.x ou 192.168.x. Isso é de propósito mais rígido que o firewall: a regra `localsubnet` do Windows inclui VPNs como a Radmin (26.x), onde pode haver gente de fora. O servidor só escuta IPv4.

**Tailscale:** a faixa 100.64.0.0/10 é aceita só quando a conexão chega pela placa do Tailscale, reconhecida pelo nome. A faixa sozinha não basta, porque operadoras também a usam entre clientes. Senha e aprovação valem igual, mas todo aparelho da mesma conta do Tailscale, ou com quem o PC foi compartilhado, consegue tentar entrar. O firewall não precisou mudar no Windows: o Tailscale cria a própria regra (`Tailscale-In`), que vale com a placa dele como rede privada. No Linux isso não foi testado.

O app guarda o mesmo PC duas vezes, pela rede de casa e pelo Tailscale (`Pc.viaTailscale`). Sem isso, a descoberta automática trocava o endereço do Tailscale pelo da rede de casa.

Também recusa conexões do próprio PC, por loopback ou por qualquer endereço dele. A senha e os `id` aprovados estão legíveis no `config.json`; sem isso, um programa qualquer da conta se passaria por um celular aprovado e, pelo ajudante, responderia "Sim" ao UAC. Só o `--local` aceita loopback, e com ele o ajudante não liga.

**Isso reduz o risco, não o elimina.** Um programa da mesma conta ainda pode injetar código no Controle PC, ou conectar de um WSL, Docker ou máquina virtual, que têm outro endereço. Não descreva como proteção completa.

### Windows e o UAC

O pedido de administrador e a tela de bloqueio ficam numa área de trabalho protegida, que só a conta SYSTEM alcança. Por isso o controle parava quando o UAC abria. A solução tem três peças, no mesmo `.exe`:

1. **Programa normal**, sem privilégio, que fala com o celular.
2. **Serviço `ControlePC`**, ligado sob demanda, que só cria o ajudante na sessão certa e termina.
3. **Ajudante** (`--ajudante`, SYSTEM), que recebe por um pipe só movimentos e teclas, e sai quando o programa fecha.

O ajudante só aceita o executável instalado em Arquivos de Programas, que um programa comum não consegue alterar. Abrir programas continua no processo sem privilégio. **Mantenha essas três regras:** são elas que impedem que o ajudante vire uma porta para ganhar poder de administrador.

A instalação (`--instalar`, um único UAC) copia o programa, cria o serviço, a regra do firewall, o atalho e a entrada em Aplicativos.

### Linux (Wayland)

- **Entrada:** mouse e teclado virtuais por `/dev/uinput`. O Wayland não deixa um programa controlar os outros; o `uinput` fica abaixo dele e deve funcionar também em diálogos de senha e na tela de bloqueio.
- **Permissão:** regra do udev com `uaccess`, só para quem está usando o PC na tela.
- **Texto:** o mapa do teclado é lido do KWin pelo socket do Wayland, e o libxkbcommon diz quais teclas formam cada letra. Emoji e textos longos são colados (Klipper, depois `wl-copy`).
- **Descoberta:** `avahi-publish`, iniciado com `setpriv --pdeathsig` para não sobrar se o programa cair.
- **Diagnóstico:** `~/.local/lib/controle-pc/controle-pc --testar` imprime linhas `ok`, `aviso` ou `FALHA`.

## História

1. **Estudo (21/12).** Pesquisa sobre o Unified Remote: servidor que simula mouse e teclado, controles como pastas no servidor, falhas graves de segurança conhecidas. Foram escolhidos Kotlin com Compose, pelo acesso direto a toque e rede, e C# com .NET 10, pelo acesso às APIs do Windows e por levar o .NET no executável.
2. **Versão 1 (21 e 22/12).** Servidor Windows e app, sem senha, com touchpad, teclado, atalhos e controles.
3. **Versão 2 (22/12).** O dono relatou que o controle parava com a janela do UAC aberta. Vieram a correção, a senha com aprovação, a redução de memória, o servidor Linux e as mudanças no app (senha, espera pela aprovação, teclas "Meta" quando o PC é Linux).
4. **Versão 2.0.1 (22/12).** Correções enviadas por `gabrielniimi` no pull request 1: trava ao instalar no modo escuro, app que fechava ao ler o QR code, início com o Windows e recusa de conexões do próprio PC.
5. **Versão 2.1.0 (25/12).** Conexão pelo Tailscale e botão "Desconectar" com texto no app; antes era só um ícone de setas, que o usuário não reconheceu.

## Problemas já resolvidos (para não voltarem)

- O servidor anunciava o endereço da VPN em vez do da rede de casa: `Rede.Enderecos` agora prefere as faixas locais que têm roteador.
- O app perdia a letra digitada logo após um atalho com Ctrl ou Enter, porque limpar o campo reiniciava o teclado do Android. O campo só é limpo após 1,5 s de pausa.
- `targetSdk` é 36 de propósito: com 37, a permissão `ACCESS_LOCAL_NETWORK` vira obrigatória.
- O `.exe` **não usa compressão** de propósito: comprimido tinha 47 MB, mas gastava cerca de cinco vezes mais memória.
- As bibliotecas nativas do WPF são retiradas da publicação para nada ser extraído em pasta temporária, o que seria perigoso com o serviço.
- No Avalonia, o ícone da bandeja só aparece depois de `TrayIcon.SetIcons`.
- No Linux, o servidor só começa a escutar depois que a janela pode perguntar pela aprovação; antes disso, um celular novo seria recusado sem pergunta.
- O teclado virtual do Linux declara a luz do Caps Lock, para dar para saber se ele está ligado.
- No Linux, `ć` é colado, porque em português acento agudo e `c` formam `ç`.
- `servidor/Directory.Build.props` tira dos executáveis o caminho das pastas de quem os gerou. Confira isso antes de publicar uma release.
- A instalação travava ou quebrava com o Windows no modo escuro. `Application.SetColorMode` manda uma mensagem para a janela de outra cópia aberta do programa e espera a resposta, e essa cópia estava parada esperando o instalador. Por isso `SetColorMode` só é chamado no programa normal, depois do `Initialize`, e quem pede administrador espera pela classe `Espera`, que não congela a janela.
- "Desistir" não impedia um "Sim" atrasado de instalar. Agora cada tentativa tem uma `Ficha` de uso único: quem a pega primeiro, a janela ou a cópia que roda como administrador, decide.
- "Iniciar com o Windows" continuava abrindo a cópia de antes da instalação, que não liga o ajudante. A instalada corrige o caminho ao abrir, e a antiga chamada com `--minimizado` passa a vez para ela.
- O app fechava ao tocar em "Ler QR code", só na versão release: o R8 retirava o construtor dos `ComponentRegistrar`, que o leitor do Google cria pelo nome. `proguard-rules.pro` os mantém. Não tem relação com a permissão da câmera, que o app não precisa ter. Conferido num Xiaomi com Android 14.
- `instalar.sh` e `gradlew` precisam de fim de linha LF; o `.gitattributes` cuida disso.

## O que foi testado

- **Automáticos:** 92 testes do servidor e 69 do app, todos aprovados.
- **UAC de verdade**, com o programa instalado: dois pedidos respondidos com "Não" pela rede, um com Esc e outro com clique do mouse.
- **App em emulador com Android 16:** gestos, teclas e digitação (na versão 1); senha certa e errada, aprovação, recusa, QR code com a senha e teclas do Linux (na versão 2, com o servidor Windows real ou um servidor de mentira).
- **Programa Linux aberto no Windows:** a janela, o ícone da bandeja e a entrada com senha funcionaram.
- **Código Linux:** revisado contra as fontes do KWin, kernel, libinput, xkbcommon, Avahi e Avalonia.

Medições no Windows: cerca de 25 MB de memória própria com o celular conectado (programa e ajudante), 28 MB em uso contínuo, processador em 0 parado e em 3,5% de um núcleo com 120 movimentos por segundo. A versão 1 usava 63 MB só aberta.

## O que falta verificar

- **Tudo no Linux de verdade:** instalação, mouse, teclado, colagem, Avahi e bandeja. É o próximo passo natural.
- Um celular de verdade, com a descoberta automática e a câmera lendo o QR code.
- Tela de bloqueio do Windows, inclusive digitar a senha por lá.
- Desinstalação no Windows e `./instalar.sh --remover`.
- Bloquear, suspender, reiniciar e desligar de verdade.
- Versões ARM64: são geradas, mas nunca rodaram.
- Reconexão automática na versão 2: coberta só pelos testes automáticos.

Pontos do Linux que a revisão não conseguiu confirmar:

- Colar com `wl-copy` pode falhar em kitty, alacritty e foot se o Klipper estiver desligado.
- Uma janela já aberta atrás de outras pode só piscar na barra de tarefas.
- `--remover` não desfaz as regras do firewalld, só as do ufw.

## Armadilhas ao testar

- O **Mouse Without Borders** (PowerToys) captura o ponteiro quando ele está em outro PC. Nesse estado, nenhum programa consegue mover o mouse aqui, e o servidor parece quebrado sem estar.
- Testar o UAC exige o programa instalado e alguém no PC para o primeiro "Sim".
- Para testar o app sem mexer no PC, use um servidor de mentira que só anote os comandos recebidos.
