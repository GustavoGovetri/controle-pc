using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ControlePC;

/// <summary>Atende os celulares por TCP. O formato das mensagens está em PROTOCOLO.md.</summary>
sealed class Servidor(IComputador pc, PastaDeControles pasta, Configuracao config, string nome) : IDisposable
{
    const int TamanhoMaximo = 64 * 1024, Versao = 2, MaximoDeErros = 5;
    static readonly TimeSpan PrazoSemSinal = TimeSpan.FromSeconds(15), Castigo = TimeSpan.FromMinutes(1);
    static readonly JsonSerializerOptions Opcoes = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    readonly ConcurrentDictionary<Cliente, byte> _clientes = new();
    readonly CancellationTokenSource _fim = new();
    readonly SemaphoreSlim _umaAcaoPorVez = new(1), _umaPerguntaPorVez = new(1);
    readonly ConcurrentDictionary<IPAddress, (int Erros, DateTime Ate)> _errosDeSenha = new();
    TcpListener? _escuta;

    /// <summary>Do começo da conexão até o fim da senha.</summary>
    public TimeSpan PrazoParaEntrar { get; init; } = TimeSpan.FromSeconds(10);
    /// <summary>Atende programas deste mesmo PC. Só para o modo de teste (--local).</summary>
    public bool AceitarLoopback { get; init; }
    public IEnumerable<string> Conectados => _clientes.Keys.Select(c => c.Nome).Order();
    public int Porta => ((IPEndPoint)_escuta!.LocalEndpoint).Port;
    public event Action? Mudou;

    /// <summary>Pergunta na tela do PC se o celular pode entrar. O cancelamento avisa que o celular desistiu.</summary>
    public Func<string, CancellationToken, Task<bool>> PedirAprovacao { get; set; } = (_, _) => Task.FromResult(false);

    public void Iniciar(IPAddress endereco, int porta)
    {
        _escuta = new(endereco, porta);
        _escuta.Start();
        pasta.Mudou += EnviarControles;
        _ = Aceitar();
    }

    async Task Aceitar()
    {
        while (!_fim.IsCancellationRequested)
        {
            try
            {
                _ = Atender(await _escuta!.AcceptTcpClientAsync(_fim.Token));
            }
            catch (SocketException) { /* o celular desistiu antes de conectar */ }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { return; }
        }
    }

    async Task Atender(TcpClient tcp)
    {
        using var _ = tcp;
        if (!Rede.Aceita(tcp.Client.LocalEndPoint as IPEndPoint, tcp.Client.RemoteEndPoint as IPEndPoint,
            Rede.TodosOsEnderecos(), Rede.EnderecosNoTailscale(), AceitarLoopback)) return;
        tcp.NoDelay = true;
        using var prazo = CancellationTokenSource.CreateLinkedTokenSource(_fim.Token);
        using var cliente = new Cliente(tcp.GetStream(), ((IPEndPoint)tcp.Client.RemoteEndPoint!).Address, prazo);
        prazo.CancelAfter(PrazoParaEntrar);

        var dados = new byte[TamanhoMaximo];
        var usados = 0;
        try
        {
            while (true)
            {
                var lidos = await cliente.Rede.ReadAsync(dados.AsMemory(usados), prazo.Token);
                if (lidos == 0) return;
                usados += lidos;

                var inicio = 0;
                for (int fim; (fim = dados.AsSpan(inicio, usados - inicio).IndexOf((byte)'\n')) >= 0; inicio += fim + 1)
                    if (!await Tratar(cliente, dados.AsMemory(inicio, fim))) return;

                usados -= inicio;
                dados.AsSpan(inicio, usados).CopyTo(dados);
                if (usados == TamanhoMaximo) return;
                if (cliente.Fase >= Fase.Aprovacao) prazo.CancelAfter(PrazoSemSinal);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or SocketException) { }
        finally
        {
            prazo.Cancel(); // fecha a pergunta de aprovação, se ainda estiver na tela
            foreach (var botao in cliente.Pressionados) pc.Botao(botao, false);
            if (_clientes.TryRemove(cliente, out byte _)) Mudou?.Invoke();
        }
    }

    /// <summary>Devolve falso quando a conexão deve ser fechada.</summary>
    async Task<bool> Tratar(Cliente cliente, ReadOnlyMemory<byte> linha)
    {
        JsonElement m;
        try
        {
            using var doc = JsonDocument.Parse(linha);
            m = doc.RootElement.Clone();
        }
        catch (JsonException) { return cliente.Fase == Fase.Pronto; }
        if (m.ValueKind != JsonValueKind.Object) return cliente.Fase == Fase.Pronto;

        var tipo = Str(m, "t");
        return cliente.Fase switch
        {
            Fase.Hello => tipo == "hello" && await Apresentar(cliente, m),
            Fase.Senha => tipo == "auth" && await ConferirSenha(cliente, Str(m, "proof")),
            _ when tipo == "ping" => await Responder(cliente, new { t = "pong" }),
            Fase.Pronto => await Comando(cliente, tipo, m),
            _ => true, // esperando a aprovação: só o ping vale
        };
    }

    static async Task<bool> Responder(Cliente cliente, object mensagem, bool continuar = true)
    {
        await cliente.Enviar(mensagem);
        return continuar;
    }

    async Task<bool> Apresentar(Cliente cliente, JsonElement m)
    {
        if (Int(m, "v") < Versao)
            return await Responder(cliente, new { t = "error", m = "Atualize o app Controle PC neste celular." }, continuar: false);
        if (Str(m, "id") is not { Length: >= 16 and <= 64 } id) return false;
        if (DeCastigo(cliente.Ip)) return await Responder(cliente, new { t = "denied", reason = "wait" }, continuar: false);

        cliente.Id = id;
        cliente.Nome = Str(m, "name") is { Length: > 0 } n ? n[..Math.Min(n.Length, 60)] : "Celular";
        cliente.Fase = Fase.Senha;
        return await Responder(cliente, new { t = "auth", salt = config.Sal, iterations = Configuracao.Iteracoes, nonce = Convert.ToBase64String(cliente.Desafio) });
    }

    bool DeCastigo(IPAddress ip) => _errosDeSenha.TryGetValue(ip, out var e) && e.Erros >= MaximoDeErros && DateTime.UtcNow < e.Ate;

    async Task<bool> ConferirSenha(Cliente cliente, string? prova)
    {
        // De novo aqui, para não adiantar abrir muitas conexões antes de começar a errar.
        if (DeCastigo(cliente.Ip)) return await Responder(cliente, new { t = "denied", reason = "wait" }, continuar: false);
        if (!config.Confere(cliente.Desafio, cliente.Id, prova))
        {
            _errosDeSenha.AddOrUpdate(cliente.Ip, _ => (1, DateTime.UtcNow + Castigo),
                (_, e) => (DateTime.UtcNow < e.Ate ? e.Erros + 1 : 1, DateTime.UtcNow + Castigo));
            return await Responder(cliente, new { t = "denied", reason = "password" }, continuar: false);
        }
        _errosDeSenha.TryRemove(cliente.Ip, out _);
        cliente.Fase = Fase.Aprovacao;
        if (config.Aprovado(cliente.Id)) await Entrar(cliente);
        else
        {
            await cliente.Enviar(new { t = "pending" });
            _ = Perguntar(cliente);
        }
        return true;
    }

    async Task Perguntar(Cliente cliente)
    {
        try
        {
            await _umaPerguntaPorVez.WaitAsync(cliente.Fim);
            bool sim;
            try { sim = config.Aprovado(cliente.Id) || await PedirAprovacao(cliente.Nome, cliente.Fim); }
            finally { _umaPerguntaPorVez.Release(); }
            if (cliente.Fim.IsCancellationRequested) return;
            if (sim)
            {
                config.Aprovar(cliente.Id, cliente.Nome);
                await Entrar(cliente);
                return;
            }
            await cliente.Enviar(new { t = "denied", reason = "refused" });
            cliente.Encerrar();
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
    }

    async Task Entrar(Cliente cliente)
    {
        cliente.Fase = Fase.Pronto; // antes do welcome: o celular pode mandar comandos assim que o receber
        await cliente.Enviar(new
        {
            t = "welcome", v = Versao, name = nome,
            os = OperatingSystem.IsWindows() ? "windows" : "linux",
            controls = ParaOApp(),
        });
        _clientes[cliente] = 0;
        Mudou?.Invoke();
    }

    /// <summary>Derruba todos; quem ainda estiver aprovado volta sozinho.</summary>
    public void Desconectar()
    {
        foreach (var cliente in _clientes.Keys) cliente.Encerrar();
    }

    async Task<bool> Comando(Cliente cliente, string? tipo, JsonElement m)
    {
        try
        {
            switch (tipo)
            {
                case "move": pc.Mover(Int(m, "x"), Int(m, "y")); break;
                case "scroll": pc.Rolar(Int(m, "x"), Int(m, "y")); break;
                case "click":
                    for (var i = Math.Clamp(Int(m, "n"), 1, 3); i > 0; i--)
                    {
                        pc.Botao(Str(m, "b") ?? "left", true);
                        pc.Botao(Str(m, "b") ?? "left", false);
                    }
                    break;
                case "down":
                    pc.Botao(Str(m, "b") ?? "left", true);
                    cliente.Pressionados.Add(Str(m, "b") ?? "left");
                    break;
                case "up":
                    pc.Botao(Str(m, "b") ?? "left", false);
                    cliente.Pressionados.Remove(Str(m, "b") ?? "left");
                    break;
                case "text": pc.Texto(Str(m, "s") ?? ""); break;
                case "key" when m.TryGetProperty("k", out var k) && k.ValueKind == JsonValueKind.Array:
                    pc.Teclas([.. k.EnumerateArray().Select(e => e.ToString())]);
                    break;
                case "run": _ = Executar(cliente, Str(m, "c"), Str(m, "b")); break;
            }
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { await cliente.Enviar(new { t = "error", m = e.Message }); }

        if (tipo is "click" or "down" or "text" or "key" && cliente.PodeAvisar && pc.Impedimento() is { } motivo)
        {
            cliente.Avisado();
            await cliente.Enviar(new { t = "error", m = motivo });
        }
        return true;
    }

    // Fora do laço de leitura, para um passo "wait" não travar o mouse.
    async Task Executar(Cliente cliente, string? controleId, string? botaoId)
    {
        try
        {
            var botao = pasta.Controles.FirstOrDefault(c => c.Id == controleId)?.Achar(botaoId ?? "");
            if (botao is null)
            {
                await cliente.Enviar(new { t = "error", m = "Este botão não existe mais no PC." });
                return;
            }
            await _umaAcaoPorVez.WaitAsync(_fim.Token);
            try
            {
                foreach (var p in botao.Do!)
                {
                    if (p.Key is not null) pc.Teclas(p.Key);
                    else if (p.Text is not null) pc.Texto(p.Text);
                    else if (p.Open is not null) pc.Abrir(p.Open, p.Args);
                    else if (p.System is not null) pc.Sistema(p.System);
                    else await Task.Delay(p.Wait ?? 0, _fim.Token);
                }
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException)
            {
                await cliente.Enviar(new { t = "error", m = e.Message });
            }
            finally { _umaAcaoPorVez.Release(); }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
    }

    void EnviarControles()
    {
        var mensagem = new { t = "controls", controls = ParaOApp() };
        foreach (var cliente in _clientes.Keys) _ = Tentar(cliente);
        Mudou?.Invoke();

        async Task Tentar(Cliente cliente)
        {
            try { await cliente.Enviar(mensagem); }
            catch (Exception e) when (e is IOException or ObjectDisposedException) { }
        }
    }

    /// <summary>Só o que o app precisa para desenhar; as ações ficam no PC.</summary>
    object ParaOApp() => pasta.Controles.Select(c => new
    {
        c.Id,
        c.Name,
        c.Icon,
        rows = c.Rows!.Select((linha, l) => linha.Select((b, i) => b is null ? null : new
        {
            id = $"{l}.{i}", b.Text, b.Icon, b.Color, b.W, b.Repeat, b.Confirm,
        })),
    }).ToArray();

    static string? Str(JsonElement m, string campo) =>
        m.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static int Int(JsonElement m, string campo) =>
        m.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.Number ? (int)Math.Clamp(v.GetDouble(), -10_000, 10_000) : 0;

    public void Dispose()
    {
        pasta.Mudou -= EnviarControles;
        _fim.Cancel();
        _escuta?.Dispose();
    }

    enum Fase { Hello, Senha, Aprovacao, Pronto }

    sealed class Cliente(NetworkStream rede, IPAddress ip, CancellationTokenSource prazo) : IDisposable
    {
        readonly SemaphoreSlim _envio = new(1);
        long _ultimoAviso = -10_000;

        public NetworkStream Rede => rede;
        public IPAddress Ip => ip;
        public CancellationToken Fim { get; } = prazo.Token;
        public byte[] Desafio { get; } = RandomNumberGenerator.GetBytes(32);
        public string Id { get; set; } = "";
        public string Nome { get; set; } = "";
        public volatile Fase Fase;
        public HashSet<string> Pressionados { get; } = [];

        public async Task Enviar(object mensagem)
        {
            byte[] dados = [.. JsonSerializer.SerializeToUtf8Bytes(mensagem, Opcoes), (byte)'\n'];
            await _envio.WaitAsync();
            try { await rede.WriteAsync(dados); }
            finally { _envio.Release(); }
        }

        public void Encerrar()
        {
            try { prazo.Cancel(); }
            catch (ObjectDisposedException) { /* já tinha caído */ }
        }

        public bool PodeAvisar => Environment.TickCount64 - _ultimoAviso >= 10_000;
        public void Avisado() => _ultimoAviso = Environment.TickCount64;

        public void Dispose() => _envio.Dispose();
    }
}
