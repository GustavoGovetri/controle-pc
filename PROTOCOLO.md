# Protocolo do Controle PC (versão 2)

Contrato entre o app Android (`android/`) e os servidores Windows e Linux (`servidor/`).
Uso pessoal em rede local: com senha e aprovação do celular, mas sem criptografia do que é digitado.

## Conexão

- TCP, porta padrão **9600**, com `TCP_NODELAY` nos dois lados.
- Cada mensagem é um objeto JSON em UTF-8, em uma única linha terminada por `\n`. Máximo de 64 KB por linha.
- O campo `t` diz o tipo da mensagem. Tipos e campos desconhecidos são ignorados.
- O servidor só aceita conexões de endereços de rede local (10.x, 172.16–31.x, 192.168.x) e, pela placa do Tailscale, da faixa dele (100.64.0.0/10).
- A conexão começa pela entrada (abaixo), que tem de chegar ao fim da senha em até 10 s.
- Depois da senha, o app manda `ping` a cada 5 s. O servidor fecha a conexão depois de 15 s sem receber nada; o app faz o mesmo.
- Quando a conexão cai, o servidor solta os botões do mouse que ficaram pressionados por ela.
- Vários celulares podem se conectar ao mesmo tempo.

## Entrada

1. App → `{"t":"hello","v":2,"name":"Galaxy S23","id":"<identificador>"}`. O `id` é um UUID criado na instalação do app e nunca muda.
2. Servidor → `{"t":"auth","salt":"<base64>","iterations":100000,"nonce":"<base64>"}`.
3. App → `{"t":"auth","proof":"<base64>"}`, em que:
   - `chave = PBKDF2-HMAC-SHA256(senha em UTF-8, bytes de salt, iterations, 32 bytes)` (o app recusa `iterations` fora de 10000 a 1000000)
   - `proof = HMAC-SHA256(chave, bytes de nonce seguidos do id em UTF-8)`
   - O app guarda a `chave` identificada pelo `salt`, nunca a senha. Um `salt` desconhecido quer dizer PC novo ou senha trocada, e o app pede a senha. Sem senha para usar, o app fecha a conexão, pergunta e conecta de novo.
4. Servidor responde:
   - `{"t":"welcome",…}`: celular já aprovado, pode usar.
   - `{"t":"pending"}`: senha certa, mas alguém precisa clicar em "Permitir" no PC. O app mostra isso e continua mandando `ping`. Depois vem `welcome` ou `denied`.
   - `{"t":"denied","reason":"…"}` e fecha: `password` (senha errada), `refused` (recusado no PC) ou `wait` (5 erros seguidos; tentar de novo em 1 minuto; pode vir já no lugar do `auth` do passo 2). O app não reconecta sozinho depois de um `denied`.

Versões diferentes: um app da versão 1 recebe `error` pedindo para atualizar. Se o servidor responder ao `hello` com `welcome` sem pedir a senha, ele é da versão 1, e o app pede para atualizar o programa do PC.

Exemplo para conferir a conta (os testes dos dois lados usam estes valores), com 100000 iterações, `salt` = `AAECAwQFBgcICQoLDA0ODw==`, `nonce` = `AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=` e `id` = `3f2b8c1e-0d4a-4b7e-9a55-1c2d3e4f5a6b`:

| Senha | chave | proof |
|---|---|---|
| `k7m2xq9p` | `ZCBbmtqL8CTRwRNy5+W3ngpfsxFREBYTWk+EdU7LBCQ=` | `WfX2pjpE+J6dUvZOSGgELu3KIAFKkGs74a2g+zXApGM=` |
| `maçã-2026` | `qv+HpNpTagn0myj9gbh2NwUfxqAc4d2QDn/Z8zqRITk=` | `naljHACr5+walO4eyXa2F/ixNuHNnNO+Y1Mm8jU3MFs=` |

## Descoberta do PC

1. **mDNS / DNS-SD:** serviço `_controlepc._tcp`, nome da instância = nome do PC, porta no registro SRV. O servidor Linux inclui `ip=<IPv4>` no TXT; o app usa esse valor quando a busca não traz um endereço IPv4.
2. **QR code** mostrado na janela do servidor: `controlepc://192.168.0.10:9600?name=PC-SALA&senha=k7m2xq9p` (com URL encoding). `senha` pode faltar.
3. **IP digitado** à mão, `192.168.0.10` ou `192.168.0.10:9600`.

## App → servidor

| Mensagem | Significado |
|---|---|
| `{"t":"move","x":3,"y":-2}` | Move o cursor (inteiros, relativo, em pixels) |
| `{"t":"scroll","x":0,"y":-30}` | Rolagem em unidades de roda (120 = um passo). `y` positivo = para cima, `x` positivo = para a direita |
| `{"t":"click","b":"left","n":1}` | Clique. `b`: `left`, `right`, `middle`. `n`: 1 ou 2 (duplo) |
| `{"t":"down","b":"left"}` / `{"t":"up","b":"left"}` | Segura / solta o botão (arrastar) |
| `{"t":"text","s":"olá"}` | Digita o texto (Unicode; `\n` vira Enter) |
| `{"t":"key","k":["ctrl","c"]}` | Aperta as teclas juntas e solta na ordem inversa |
| `{"t":"run","c":"midia","b":"0.1"}` | Executa o botão `b` do controle `c` |
| `{"t":"ping"}` | Mantém a conexão viva |

## Servidor → app

| Mensagem | Significado |
|---|---|
| `{"t":"welcome","v":2,"name":"PC-SALA","os":"windows","controls":[…]}` | Entrada concluída. `os`: `windows` ou `linux` |
| `{"t":"controls","controls":[…]}` | Os arquivos de controles mudaram; substitui a lista inteira |
| `{"t":"error","m":"texto em português"}` | Uma ação falhou; o app mostra a mensagem. A conexão continua |
| `{"t":"pong"}` | Resposta ao `ping` |

### Formato de `controls`

```json
[
  {
    "id": "midia",
    "name": "Mídia",
    "icon": "music",
    "rows": [
      [
        {"id": "0.0", "icon": "previous", "text": "Anterior"},
        {"id": "0.1", "icon": "play", "text": "Tocar", "w": 2},
        null
      ]
    ]
  }
]
```

- Cada linha divide a largura da tela entre seus botões. `w` é o peso (padrão 1). `null` é um espaço vazio.
- `text` e `icon` são opcionais, mas pelo menos um existe.
- `color` (opcional): `#RRGGBB`, cor de fundo do botão.
- `repeat: true`: enquanto o dedo segura, o app repete o `run` (400 ms de espera, depois a cada 100 ms).
- `confirm: true`: o app pergunta antes de enviar o `run`.
- As ações **não** são enviadas ao app; ficam só no servidor.

## Arquivo de controle (só no servidor)

Um arquivo `.json` por controle na pasta de controles. O `id` do controle é o nome do arquivo sem extensão; o `id` do botão é `linha.coluna`, a partir de zero.

```json
{
  "name": "Mídia",
  "icon": "music",
  "order": 1,
  "rows": [
    [
      {"icon": "previous", "text": "Anterior", "do": [{"key": ["prevtrack"]}]},
      {"icon": "volume_up", "repeat": true, "do": [{"key": ["volumeup"]}]}
    ]
  ]
}
```

Passos de `do`, executados em ordem:

| Passo | Efeito |
|---|---|
| `{"key": ["ctrl","c"]}` | Aperta as teclas juntas |
| `{"text": "olá"}` | Digita o texto |
| `{"open": "notepad.exe", "args": ""}` | Abre programa, arquivo, pasta ou site |
| `{"wait": 200}` | Espera em milissegundos (máximo 10000) |
| `{"system": "lock"}` | `lock`, `sleep`, `hibernate`, `shutdown`, `restart`, `logoff`, `displayoff` |

## Nomes de teclas

Letras `a`–`z`, dígitos `0`–`9`, `f1`–`f24` e:

`ctrl` `shift` `alt` `win` `enter` `esc` `tab` `space` `backspace` `delete` `insert` `home` `end` `pageup` `pagedown` `up` `down` `left` `right` `capslock` `numlock` `printscreen` `pause` `menu` `plus` `minus` `comma` `period` `volumeup` `volumedown` `volumemute` `playpause` `stop` `nexttrack` `prevtrack` `browserback` `browserforward` `browserrefresh` `browserhome`

## Nomes de ícones

`music` `play` `pause` `stop` `next` `previous` `forward` `rewind` `volume_up` `volume_down` `volume_mute` `power` `restart` `sleep` `lock` `logout` `display` `keyboard` `mouse` `up` `down` `left` `right` `home` `back` `refresh` `search` `add` `close` `check` `folder` `file` `web` `slideshow` `fullscreen` `tv` `game` `camera` `mic` `mic_off` `settings` `star` `copy` `paste` `cut` `undo` `redo` `save` `window` `apps`

Ícone desconhecido: o app mostra só o texto; sem texto, mostra o próprio nome do ícone.
