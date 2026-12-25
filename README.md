# Controle PC

App Android que controla o computador pela rede local: touchpad, teclado, atalhos, mídia, apresentações e energia. Funciona com Windows 10 e 11 e tem uma versão para Linux com KDE Plasma em Wayland.

> Projeto pessoal. A versão Linux ainda não foi testada em um computador com Linux.

## Como funciona

O programa do PC fica na bandeja e recebe os comandos do celular. Na primeira conexão, você digita no app a senha que aparece no PC (ou lê o QR code) e clica em "Permitir" no computador.

- **Só rede local ou Tailscale:** outras conexões de fora são recusadas. Com o [Tailscale](https://tailscale.com) no PC e no celular, digite no app o IP 100.x que aparece na janela do PC.
- **Senha e aprovação** para cada celular. Um celular aprovado também pode responder aos pedidos de administrador do Windows, então aprove só os seus.
- **Sem criptografia:** o que você digita pode ser lido por quem capturar o tráfego da mesma rede. Evite usar em Wi-Fi público. Pelo Tailscale, a conexão é criptografada por ele.
- **Controles editáveis:** os botões são arquivos JSON no PC; o formato está em [PROTOCOLO.md](PROTOCOLO.md).

## Gerar os programas

No Windows, com o SDK do .NET 10, o Android Studio e o SDK do Android:

```powershell
.\gerar.ps1
```

O resultado fica na pasta `entrega`. O app precisa de uma chave de assinatura sua; veja [CLAUDE.md](CLAUDE.md), que também traz as decisões do projeto, a arquitetura e o que falta testar.

## Instalar

Baixe os programas na página de [Releases](https://github.com/GustavoGovetri/controle-pc/releases/latest).

- **Windows:** abra o `ControlePC.exe` e aceite instalar.
- **Linux:** extraia o `ControlePC-Linux.tar.gz` e rode `./instalar.sh` dentro da pasta.
- **Android 8 ou mais novo:** instale o `ControlePC.apk`.
