using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ControlePC;

namespace Testes;

/// <summary>Anota o que seria feito no PC, sem mexer no mouse nem no teclado de verdade.</summary>
sealed class ComputadorFalso : IComputador
{
    public BlockingCollection<string> Feito { get; } = [];
    public string? Motivo;

    public void Mover(int dx, int dy) => Feito.Add($"mover {dx},{dy}");
    public void Rolar(int x, int y) => Feito.Add($"rolar {x},{y}");
    public void Botao(string botao, bool apertar) => Feito.Add($"{(apertar ? "aperta" : "solta")} {botao}");
    public void Texto(string texto) => Feito.Add($"texto {texto}");
    public void Teclas(IReadOnlyList<string> teclas) => Feito.Add($"teclas {string.Join('+', teclas.Select(t => Nomes.Teclas.Contains(t) ? t : throw new ArgumentException($"Tecla desconhecida: {t}")))}");
    public void Abrir(string alvo, string? argumentos) => throw new InvalidOperationException($"não abriu {alvo}");
    public void Sistema(string acao) => Feito.Add($"sistema {acao}");
    public string? Impedimento() => Motivo;

    public string Proximo() => Feito.TryTake(out var s, 3000) ? s : "(nada)";
}

public sealed class ServidorTestes : IDisposable
{
    readonly string _dados = Directory.CreateTempSubdirectory("controlepc-teste").FullName;
    readonly ComputadorFalso _pc = new();
    readonly PastaDeControles _pasta;
    readonly Configuracao _config;
    readonly Servidor _servidor;
    const string Id = "3f2b8c1e-0d4a-4b7e-9a55-1c2d3e4f5a6b";

    public ServidorTestes()
    {
        _pasta = new(Path.Combine(_dados, "controles"), typeof(ComputadorWindows).Assembly);
        _config = new(Path.Combine(_dados, "config.json"));
        _config.Aprovar(Id, "Celular de teste");
        _servidor = new(_pc, _pasta, _config, "PC-TESTE") { PrazoParaEntrar = TimeSpan.FromSeconds(2), AceitarLoopback = true };
        _servidor.Iniciar(IPAddress.Loopback, 0);
    }

    public void Dispose()
    {
        _servidor.Dispose();
        _pasta.Dispose();
        Directory.Delete(_dados, true);
    }

    sealed class Celular : IDisposable
    {
        readonly TcpClient _tcp = new();
        readonly StreamReader _leitor;

        public Celular(int porta)
        {
            _tcp.Connect(IPAddress.Loopback, porta);
            _tcp.ReceiveTimeout = 4000;
            _leitor = new(_tcp.GetStream(), new UTF8Encoding(false));
        }

        public void Bruto(string s) => _tcp.GetStream().Write(Encoding.UTF8.GetBytes(s));
        public void Enviar(object m) => Bruto(JsonSerializer.Serialize(m) + "\n");
        public JsonElement Receber() => JsonDocument.Parse(_leitor.ReadLine() ?? throw new EndOfStreamException()).RootElement;

        /// <summary>Faz a conta do celular, escrita à parte da do servidor.</summary>
        public JsonElement Entrar(string senha, string id = Id)
        {
            Enviar(new { t = "hello", v = 2, name = "Celular de teste", id });
            var m = Receber();
            if (m.GetProperty("t").GetString() != "auth") return m;
            using var kdf = new HMACSHA256(Rfc2898DeriveBytes.Pbkdf2(senha, m.GetProperty("salt").GetBytesFromBase64(),
                m.GetProperty("iterations").GetInt32(), HashAlgorithmName.SHA256, 32));
            byte[] mensagem = [.. m.GetProperty("nonce").GetBytesFromBase64(), .. Encoding.UTF8.GetBytes(id)];
            Enviar(new { t = "auth", proof = Convert.ToBase64String(kdf.ComputeHash(mensagem)) });
            return Receber();
        }

        public bool FoiFechado()
        {
            try { return _leitor.ReadLine() is null; }
            catch (IOException e) when (e.InnerException is SocketException { SocketErrorCode: SocketError.TimedOut }) { return false; }
            catch (IOException) { return true; }
        }

        public void Dispose() => _tcp.Dispose();
    }

    Celular Conectar(out JsonElement boasVindas)
    {
        var c = new Celular(_servidor.Porta);
        boasVindas = c.Entrar(_config.Senha);
        return c;
    }

    [Fact]
    public void Hello_recebe_nome_e_controles_sem_as_acoes()
    {
        using var c = Conectar(out var m);
        Assert.Equal("welcome", m.GetProperty("t").GetString());
        Assert.Equal("PC-TESTE", m.GetProperty("name").GetString());
        var midia = m.GetProperty("controls")[0];
        Assert.Equal("midia", midia.GetProperty("id").GetString());
        Assert.Equal("0.1", midia.GetProperty("rows")[0][1].GetProperty("id").GetString());
        Assert.Equal(1.5, midia.GetProperty("rows")[0][1].GetProperty("w").GetDouble());
        Assert.DoesNotContain("\"do\"", m.GetRawText());
    }

    [Fact]
    public void Entradas_chegam_em_ordem_mesmo_picadas_ou_juntas()
    {
        using var c = Conectar(out _);
        c.Bruto("{\"t\":\"move\",\"x\":3,\"y\":-2}\n{\"t\":\"scroll\",\"x\":0,\"y\":-30}\n{\"t\":\"cli");
        Thread.Sleep(50);
        c.Bruto("ck\",\"b\":\"left\",\"n\":2}\n");
        c.Enviar(new { t = "text", s = "olá 👍" });
        c.Enviar(new { t = "key", k = new[] { "ctrl", "c" } });
        string[] esperado = ["mover 3,-2", "rolar 0,-30", "aperta left", "solta left", "aperta left", "solta left", "texto olá 👍", "teclas ctrl+c"];
        foreach (var e in esperado) Assert.Equal(e, _pc.Proximo());
    }

    [Fact]
    public void Queda_da_conexao_solta_o_botao_do_mouse()
    {
        var c = Conectar(out _);
        c.Enviar(new { t = "down", b = "left" });
        Assert.Equal("aperta left", _pc.Proximo());
        c.Dispose();
        Assert.Equal("solta left", _pc.Proximo());
    }

    [Fact]
    public void Run_executa_os_passos_em_ordem_sem_travar_o_mouse()
    {
        File.WriteAllText(Path.Combine(_dados, "controles", "macro.json"),
            """{"name":"Macro","rows":[[null,{"text":"x","do":[{"text":"a"},{"wait":600},{"key":["enter"]}]}]]}""");
        using var c = Conectar(out _);
        while (!_pasta.Controles.Any(x => x.Id == "macro")) Thread.Sleep(20);
        c.Enviar(new { t = "run", c = "macro", b = "0.1" });
        Assert.Equal("texto a", _pc.Proximo());
        c.Enviar(new { t = "move", x = 1, y = 1 });
        Assert.Equal("mover 1,1", _pc.Proximo());
        Assert.Equal("teclas enter", _pc.Proximo());
    }

    [Theory]
    [InlineData("midia", "9.9")]
    [InlineData("midia", "x")]
    [InlineData("nao-existe", "0.0")]
    public void Run_de_botao_inexistente_devolve_erro(string controle, string botao)
    {
        using var c = Conectar(out _);
        c.Enviar(new { t = "run", c = controle, b = botao });
        Assert.Equal("error", c.Receber().GetProperty("t").GetString());
    }

    [Fact]
    public void Falha_ao_abrir_programa_e_tecla_desconhecida_avisam_e_mantem_a_conexao()
    {
        using var c = Conectar(out _);
        c.Enviar(new { t = "run", c = "programas", b = "0.0" });
        Assert.Contains("explorer.exe", c.Receber().GetProperty("m").GetString());
        c.Enviar(new { t = "key", k = new[] { "xyz" } });
        Assert.Contains("xyz", c.Receber().GetProperty("m").GetString());
        c.Enviar(new { t = "ping" });
        Assert.Equal("pong", c.Receber().GetProperty("t").GetString());
    }

    [Fact]
    public void Mensagens_estranhas_depois_do_hello_sao_ignoradas()
    {
        using var c = Conectar(out _);
        c.Bruto("lixo\n[1,2]\n{}\n{\"t\":\"novidade\"}\n{\"t\":\"move\",\"x\":\"a\"}\n{\"t\":\"key\"}\n{\"t\":\"ping\"}\n");
        Assert.Equal("pong", c.Receber().GetProperty("t").GetString());
    }

    [Theory]
    [InlineData("POST / HTTP/1.1\r\n")]
    [InlineData("{\"t\":\"move\",\"x\":1,\"y\":1}\n")]
    public void Sem_hello_a_conexao_e_fechada(string primeira)
    {
        using var c = new Celular(_servidor.Porta);
        c.Bruto(primeira);
        Assert.True(c.FoiFechado());
        Assert.Empty(_pc.Feito);
    }

    [Fact]
    public void Linha_grande_demais_fecha_a_conexao()
    {
        using var c = Conectar(out _);
        try { c.Bruto(new string('a', 70_000)); } catch (IOException) { }
        Assert.True(c.FoiFechado());
    }

    [Fact]
    public void Mudanca_na_pasta_chega_ao_celular_e_arquivo_com_erro_nao_derruba_os_outros()
    {
        using var c = Conectar(out var antes);
        File.WriteAllText(Path.Combine(_dados, "controles", "ruim.json"), "{ \"name\": \"Ruim\" }");
        var m = c.Receber();
        Assert.Equal("controls", m.GetProperty("t").GetString());
        Assert.Equal(antes.GetProperty("controls").GetArrayLength(), m.GetProperty("controls").GetArrayLength());
        Assert.Contains("ruim.json", Assert.Single(_pasta.Erros));
    }

    static string? Tipo(JsonElement m) => m.GetProperty("t").GetString();
    static string? Razao(JsonElement m) => m.GetProperty("reason").GetString();

    [Fact]
    public void Senha_errada_fecha_e_cinco_erros_pedem_para_esperar()
    {
        for (var i = 0; i < 5; i++)
        {
            using var c = new Celular(_servidor.Porta);
            var m = c.Entrar("senha-errada");
            Assert.Equal(("denied", "password"), (Tipo(m), Razao(m)));
            Assert.True(c.FoiFechado());
        }
        using var certo = new Celular(_servidor.Porta);
        Assert.Equal("wait", Razao(certo.Entrar(_config.Senha)));
        Assert.Empty(_pc.Feito);
    }

    [Fact]
    public void Celular_novo_espera_a_aprovacao_e_depois_entra_direto()
    {
        const string novo = "11111111-2222-3333-4444-555555555555";
        var decisao = new TaskCompletionSource<bool>();
        _servidor.PedirAprovacao = (nome, _) => { Assert.Equal("Celular de teste", nome); return decisao.Task; };
        using (var c = new Celular(_servidor.Porta))
        {
            Assert.Equal("pending", Tipo(c.Entrar(_config.Senha, novo)));
            c.Enviar(new { t = "text", s = "antes da hora" });
            c.Enviar(new { t = "ping" });
            Assert.Equal("pong", Tipo(c.Receber()));
            Assert.Empty(_pc.Feito);
            decisao.SetResult(true);
            Assert.Equal("welcome", Tipo(c.Receber()));
            c.Enviar(new { t = "text", s = "agora sim" });
            Assert.Equal("texto agora sim", _pc.Proximo());
        }
        _servidor.PedirAprovacao = (_, _) => throw new InvalidOperationException("não devia perguntar de novo");
        using var outra = new Celular(_servidor.Porta);
        Assert.Equal("welcome", Tipo(outra.Entrar(_config.Senha, novo)));
        Assert.True(new Configuracao(Path.Combine(_dados, "config.json")).Aprovado(novo));
    }

    [Fact]
    public void Celular_recusado_e_desconectado_e_nao_fica_aprovado()
    {
        const string novo = "11111111-2222-3333-4444-555555555555";
        using var c = new Celular(_servidor.Porta);
        Assert.Equal("pending", Tipo(c.Entrar(_config.Senha, novo)));
        Assert.Equal("refused", Razao(c.Receber()));
        Assert.True(c.FoiFechado());
        Assert.False(_config.Aprovado(novo));
    }

    [Fact]
    public async Task Celular_que_desiste_fecha_a_pergunta()
    {
        var fechou = new TaskCompletionSource();
        _servidor.PedirAprovacao = (_, desistiu) =>
        {
            var r = new TaskCompletionSource<bool>();
            desistiu.Register(() => { r.TrySetResult(false); fechou.TrySetResult(); });
            return r.Task;
        };
        var c = new Celular(_servidor.Porta);
        Assert.Equal("pending", Tipo(c.Entrar(_config.Senha, "11111111-2222-3333-4444-555555555555")));
        c.Dispose();
        await fechou.Task.WaitAsync(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void Trocar_a_senha_recusa_a_antiga_e_sobrevive_a_reabrir()
    {
        var antiga = _config.Senha;
        _config.TrocarSenha("maçã-2026");
        using (var c = new Celular(_servidor.Porta)) Assert.Equal("password", Razao(c.Entrar(antiga)));
        using (var c = new Celular(_servidor.Porta)) Assert.Equal("welcome", Tipo(c.Entrar("maçã-2026")));
        Assert.Equal("maçã-2026", new Configuracao(Path.Combine(_dados, "config.json")).Senha);
    }

    [Fact]
    public void App_antigo_recebe_aviso_para_atualizar()
    {
        using var c = new Celular(_servidor.Porta);
        c.Enviar(new { t = "hello", v = 1, name = "Antigo" });
        Assert.Contains("Atualize", c.Receber().GetProperty("m").GetString());
        Assert.True(c.FoiFechado());
    }

    [Fact]
    public void Quem_nao_termina_a_entrada_e_desconectado()
    {
        using var c = new Celular(_servidor.Porta);
        c.Enviar(new { t = "hello", v = 2, name = "Lento", id = Id });
        Assert.Equal("auth", Tipo(c.Receber()));
        Assert.True(c.FoiFechado());
    }

    [Fact]
    public void Programa_deste_PC_e_recusado_fora_do_modo_de_teste()
    {
        using var normal = new Servidor(_pc, _pasta, _config, "PC-TESTE");
        normal.Iniciar(IPAddress.Loopback, 0);
        using var c = new Celular(normal.Porta);
        try { c.Enviar(new { t = "hello", v = 2, name = "Impostor", id = Id }); }
        catch (IOException) { /* fechado antes de escrever */ }
        Assert.True(c.FoiFechado());
    }

    [Fact]
    public void Janela_de_administrador_gera_um_aviso_so()
    {
        using var c = Conectar(out _);
        _pc.Motivo = "janela de administrador";
        c.Enviar(new { t = "click", b = "left", n = 1 });
        c.Enviar(new { t = "click", b = "left", n = 1 });
        c.Enviar(new { t = "ping" });
        Assert.Contains("administrador", c.Receber().GetProperty("m").GetString());
        Assert.Equal("pong", c.Receber().GetProperty("t").GetString());
    }
}

public sealed partial class ControlesTestes
{
    static readonly string Protocolo = File.ReadAllText(Achar("PROTOCOLO.md"));

    static string Achar(string nome)
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, nome))) return Path.Combine(d.FullName, nome);
        throw new FileNotFoundException(nome);
    }

    static HashSet<string> NomesDe(string titulo) =>
        [.. EntreCrases().Matches(Protocolo.Split($"## {titulo}")[1].Split("\n## ")[0]).Select(m => m.Groups[1].Value)];

    [Fact]
    public void Teclas_do_programa_sao_as_do_protocolo()
    {
        var nomes = NomesDe("Nomes de teclas");
        nomes.ExceptWith(["a", "z", "0", "9", "f1", "f24"]);
        var especiais = Teclado.Codigos.Keys.Where(k => k.Length > 1 && !Funcao().IsMatch(k));
        Assert.Equal(nomes.Order(), especiais.Order());
        Assert.Equal(26 + 10 + 24, Teclado.Codigos.Count - nomes.Count);
        Assert.Equal(Nomes.Teclas.Order(), Teclado.Codigos.Keys.Order());
    }

    [Fact]
    public void Controles_padrao_sao_validos_e_usam_icones_do_protocolo()
    {
        var dados = Directory.CreateTempSubdirectory("controlepc-teste").FullName;
        try
        {
            using var pasta = new PastaDeControles(Path.Combine(dados, "controles"), typeof(ComputadorWindows).Assembly);
            Assert.Empty(pasta.Erros);
            Assert.Equal(["midia", "video", "apresentacao", "navegador", "janelas", "programas", "energia"], pasta.Controles.Select(c => c.Id));
            var icones = NomesDe("Nomes de ícones");
            Assert.All(pasta.Controles, c => Assert.Contains(c.Icon!, icones));
            Assert.All(pasta.Controles.SelectMany(c => c.Rows!).SelectMany(l => l).Where(b => b?.Icon is not null), b => Assert.Contains(b!.Icon!, icones));
        }
        finally { Directory.Delete(dados, true); }
    }

    [Theory]
    [InlineData("""{"rows":[[{"text":"a","do":[{"wait":1}]}]]}""", "name")]
    [InlineData("""{"name":"X"}""", "rows")]
    [InlineData("""{"name":"X","rows":[[{"do":[{"wait":1}]}]]}""", "linha 1, botão 1")]
    [InlineData("""{"name":"X","rows":[[{"text":"a"}]]}""", "do")]
    [InlineData("""{"name":"X","rows":[[{"text":"a","do":[{}]}]]}""", "uma ação")]
    [InlineData("""{"name":"X","rows":[[{"text":"a","do":[{"key":["a"],"wait":1}]}]]}""", "uma ação")]
    [InlineData("""{"name":"X","rows":[[{"text":"a","do":[{"key":["foo"]}]}]]}""", "foo")]
    [InlineData("""{"name":"X","rows":[[{"text":"a","do":[{"system":"explodir"}]}]]}""", "explodir")]
    [InlineData("""{"name":"X","rows":[[{"text":"a","color":"azul","do":[{"wait":1}]}]]}""", "azul")]
    [InlineData("""{"name":"X","rows":[[{"text":"a","do":[{"wait":99999}]}]]}""", "10000")]
    public void Erro_no_arquivo_diz_o_que_corrigir(string json, string trecho) =>
        Assert.Contains(trecho, Assert.Throws<FormatException>(() => PastaDeControles.Ler("x", json)).Message);

    [Theory]
    [InlineData("192.168.0.2", true)]
    [InlineData("10.0.0.5", true)]
    [InlineData("172.20.1.1", true)]
    [InlineData("172.32.1.1", false)]
    [InlineData("26.10.20.30", false)] // Radmin VPN
    public void Reconhece_endereco_de_rede_local(string ip, bool local) =>
        Assert.Equal(local, Rede.RedeLocal(System.Net.IPAddress.Parse(ip)));

    [Fact]
    public void Conta_da_senha_bate_com_os_exemplos_do_protocolo()
    {
        var linhas = ExemploDeSenha().Matches(Protocolo);
        Assert.Equal(2, linhas.Count);
        var (sal, desafio) = (Convert.ToBase64String([.. Enumerable.Range(0, 16).Select(i => (byte)i)]), Enumerable.Range(0, 32).Select(i => (byte)i).ToArray());
        foreach (Match l in linhas)
        {
            var arquivo = Path.GetTempFileName();
            try
            {
                File.WriteAllText(arquivo, JsonSerializer.Serialize(new { porta = 9600, senha = l.Groups[1].Value, sal }));
                Assert.True(new Configuracao(arquivo).Confere(desafio, "3f2b8c1e-0d4a-4b7e-9a55-1c2d3e4f5a6b", l.Groups[2].Value));
            }
            finally { File.Delete(arquivo); }
        }
    }

    [Theory]
    [InlineData("192.168.0.2", "192.168.0.40", true)]
    [InlineData("127.0.0.1", "127.0.0.1", false)]
    [InlineData("192.168.0.2", "127.0.0.5", false)]
    [InlineData("192.168.0.2", "192.168.0.2", false)]   // este PC, pelo próprio endereço
    [InlineData("192.168.0.2", "10.0.0.7", false)]      // este PC, pelo endereço de outra placa
    [InlineData("192.168.0.2", "8.8.8.8", false)]       // porta aberta no roteador
    [InlineData("26.10.20.30", "26.1.2.3", false)]      // Radmin VPN
    [InlineData("100.100.1.2", "100.64.0.1", true)]     // Tailscale
    [InlineData("100.100.1.2", "100.127.255.254", true)]
    [InlineData("100.100.1.2", "100.63.0.1", false)]    // fora da faixa do Tailscale
    [InlineData("100.100.1.2", "100.128.0.1", false)]
    [InlineData("100.100.1.2", "8.8.8.8", false)]
    [InlineData("100.100.1.2", "100.100.1.2", false)]   // este PC, pelo Tailscale
    [InlineData("100.70.0.9", "100.64.0.1", false)]     // mesma faixa, mas da operadora: a placa não é do Tailscale
    [InlineData("192.168.0.2", "100.64.0.1", false)]
    public void So_aceita_outro_aparelho_da_rede_local_ou_do_Tailscale(string daqui, string deLa, bool aceita) =>
        Assert.Equal(aceita, Rede.Aceita(new(IPAddress.Parse(daqui), 9600), new(IPAddress.Parse(deLa), 50000),
            [IPAddress.Parse("192.168.0.2"), IPAddress.Parse("10.0.0.7"), IPAddress.Parse("100.100.1.2")], [IPAddress.Parse("100.100.1.2")]));

    [Theory]
    [InlineData("Tailscale", "Tailscale Tunnel", true)]
    [InlineData("Rede 2", "Tailscale Tunnel", true)]    // placa renomeada
    [InlineData("tailscale0", "tailscale0", true)]      // Linux
    [InlineData("Ethernet", "Realtek PCIe GbE", false)]
    [InlineData("Radmin VPN", "Famatech Radmin VPN Ethernet Adapter", false)]
    public void Reconhece_a_placa_do_Tailscale(string nome, string descricao, bool tailscale) =>
        Assert.Equal(tailscale, Rede.PlacaDoTailscale(nome, descricao));

    [Fact]
    public void Modo_de_teste_aceita_loopback_e_mais_nada_de_diferente()
    {
        static bool Aceita(string daqui, string deLa) => Rede.Aceita(new(IPAddress.Parse(daqui), 9600), new(IPAddress.Parse(deLa), 50000), [], [], aceitarLoopback: true);
        Assert.True(Aceita("127.0.0.1", "127.0.0.1"));
        Assert.False(Aceita("192.168.0.2", "8.8.8.8"));
    }

    [Fact]
    public void Lista_de_enderecos_deste_PC_inclui_todos_os_que_o_programa_mostra()
    {
        var todos = Rede.TodosOsEnderecos().ToList();
        Assert.Contains(IPAddress.Loopback, todos);
        Assert.All(Rede.Enderecos(), e => Assert.Contains(e.Ip, todos));
    }

    [Fact]
    public void Config_antiga_ganha_senha_e_mantem_a_porta()
    {
        var arquivo = Path.GetTempFileName();
        try
        {
            File.WriteAllText(arquivo, "{\n  \"porta\": 9700\n}\n");
            var senha = new Configuracao(arquivo).Senha;
            Assert.Equal(8, senha.Length);
            var deNovo = new Configuracao(arquivo);
            Assert.Equal((9700, senha), (deNovo.Porta, deNovo.Senha));
        }
        finally { File.Delete(arquivo); }
    }

    [Fact]
    public void Arquivo_aceita_comentario_e_virgula_sobrando() =>
        Assert.Equal("X", PastaDeControles.Ler("x", """{"name":"X", /* oi */ "rows":[[{"text":"a","do":[{"wait":1},]},]],}""").Name);

    [GeneratedRegex(@"^\| `([^`]+)` \| `[A-Za-z0-9+/]{43}=` \| `([A-Za-z0-9+/]{43}=)` \|", RegexOptions.Multiline)] private static partial Regex ExemploDeSenha();
    [GeneratedRegex("`([^`]+)`")] private static partial Regex EntreCrases();
    [GeneratedRegex(@"^f\d+$")] private static partial Regex Funcao();
}
