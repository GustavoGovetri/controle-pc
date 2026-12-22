using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ControlePC;

/// <summary>Porta, senha e celulares aprovados, guardados em config.json.</summary>
sealed class Configuracao
{
    public const int Iteracoes = 100_000, SenhaMinima = 6;
    // Sem 0/o, 1/l/i: a senha é lida na tela e digitada no celular.
    const string Letras = "abcdefghjkmnpqrstuvwxyz23456789";
    static readonly JsonSerializerOptions Opcoes = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    sealed record Aparelho(string Id, string Nome);
    sealed record Dados(int Porta = 9600, string? Senha = null, string? Sal = null, List<Aparelho>? Aparelhos = null);

    readonly string _arquivo;
    readonly Lock _trava = new();
    Dados _dados;
    byte[]? _chave;

    public Configuracao(string arquivo)
    {
        _arquivo = arquivo;
        try
        {
            _dados = File.Exists(arquivo) ? JsonSerializer.Deserialize<Dados>(File.ReadAllText(arquivo), Opcoes) ?? new() : new();
            if (_dados.Sal is not null) Convert.FromBase64String(_dados.Sal);
        }
        catch (Exception e) when (e is JsonException or FormatException) { throw Erro(e.Message); }
        if (_dados.Porta is < 1 or > 65535) throw Erro("a porta vai de 1 a 65535");
        if (_dados.Senha is not { Length: >= SenhaMinima } || _dados.Sal is null)
            TrocarSenha(_dados.Senha is { Length: >= SenhaMinima } s ? s : RandomNumberGenerator.GetString(Letras, 8));
    }

    InvalidOperationException Erro(string motivo) =>
        new($"O arquivo {_arquivo} tem um erro: {motivo}\n\nCorrija ou apague o arquivo e abra de novo.");

    public int Porta => _dados.Porta;
    public string Senha => _dados.Senha!;
    public string Sal => _dados.Sal!;
    public int QuantosAprovados => _dados.Aparelhos?.Count ?? 0;

    /// <summary>Os celulares já aprovados continuam aprovados, mas pedem a senha nova.</summary>
    public void TrocarSenha(string senha)
    {
        if (senha.Length < SenhaMinima) throw new ArgumentException($"A senha precisa ter pelo menos {SenhaMinima} caracteres.");
        lock (_trava)
        {
            _chave = null;
            Salvar(_dados with { Senha = senha, Sal = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)) });
        }
    }

    public bool Aprovado(string id)
    {
        lock (_trava) return _dados.Aparelhos?.Any(a => a.Id == id) == true;
    }

    public void Aprovar(string id, string nome)
    {
        lock (_trava) Salvar(_dados with { Aparelhos = [.. (_dados.Aparelhos ?? []).Where(a => a.Id != id), new(id, nome)] });
    }

    public void EsquecerAparelhos()
    {
        lock (_trava) Salvar(_dados with { Aparelhos = null });
    }

    public static byte[] Chave(string senha, string sal) =>
        Rfc2898DeriveBytes.Pbkdf2(senha, Convert.FromBase64String(sal), Iteracoes, HashAlgorithmName.SHA256, 32);

    /// <summary>Confere a resposta do celular ao desafio; a senha em si nunca passa pela rede.</summary>
    public bool Confere(byte[] desafio, string id, string? prova)
    {
        byte[] chave;
        lock (_trava) chave = _chave ??= Chave(Senha, Sal);
        byte[] mensagem = [.. desafio, .. Encoding.UTF8.GetBytes(id)], recebida = new byte[32];
        return prova is not null && Convert.TryFromBase64String(prova, recebida, out var n) && n == 32
            && CryptographicOperations.FixedTimeEquals(recebida, HMACSHA256.HashData(chave, mensagem));
    }

    void Salvar(Dados dados)
    {
        _dados = dados;
        var novo = _arquivo + ".novo";
        var opcoes = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_arquivo)!, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            opcoes.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite; // tem a senha dentro
        }
        else Directory.CreateDirectory(Path.GetDirectoryName(_arquivo)!);
        using (var f = new FileStream(novo, opcoes)) JsonSerializer.Serialize(f, dados, Opcoes);
        File.Move(novo, _arquivo, overwrite: true); // nunca deixa o arquivo pela metade
    }
}
