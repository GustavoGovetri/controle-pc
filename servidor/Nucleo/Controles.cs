using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ControlePC;

sealed record Controle(string? Name, string? Icon, int? Order, List<List<Botao?>>? Rows)
{
    public string Id { get; init; } = "";

    public Botao? Achar(string id) =>
        id.Split('.') is [var l, var c] && int.TryParse(l, out var linha) && int.TryParse(c, out var coluna)
            ? Rows!.ElementAtOrDefault(linha)?.ElementAtOrDefault(coluna)
            : null;
}

sealed record Botao(string? Text, string? Icon, string? Color, bool? Repeat, bool? Confirm, double? W, List<Passo>? Do);

sealed record Passo(string[]? Key, string? Text, string? Open, string? Args, int? Wait, string? System);

/// <summary>Lê os controles da pasta e avisa quando os arquivos mudam.</summary>
sealed partial class PastaDeControles : IDisposable
{
    static readonly JsonSerializerOptions Opcoes = new(JsonSerializerDefaults.Web)
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    readonly FileSystemWatcher _vigia;
    readonly System.Threading.Timer _espera;

    public string Caminho { get; }
    public IReadOnlyList<Controle> Controles { get; private set; } = [];
    public IReadOnlyList<string> Erros { get; private set; } = [];
    public event Action? Mudou;

    /// <param name="programa">De onde vêm os controles próprios do sistema (janelas e programas).</param>
    public PastaDeControles(string caminho, Assembly programa)
    {
        Caminho = caminho;
        if (!Directory.Exists(caminho)) CriarPadrao(caminho, [Assembly.GetExecutingAssembly(), programa]);
        Carregar();

        // Editores gravam o arquivo em várias etapas; espera assentar antes de reler.
        _espera = new(_ => { Carregar(); Mudou?.Invoke(); });
        _vigia = new(caminho, "*.json");
        _vigia.Changed += Agendar;
        _vigia.Created += Agendar;
        _vigia.Deleted += Agendar;
        _vigia.Renamed += Agendar;
        _vigia.EnableRaisingEvents = true;
    }

    void Agendar(object sender, FileSystemEventArgs e) => _espera.Change(300, Timeout.Infinite);

    static void CriarPadrao(string caminho, Assembly[] origens)
    {
        Directory.CreateDirectory(caminho);
        foreach (var origem in origens)
            foreach (var recurso in origem.GetManifestResourceNames().Where(n => n.StartsWith("controles/")))
            {
                using var conteudo = origem.GetManifestResourceStream(recurso)!;
                using var destino = File.Create(Path.Combine(caminho, recurso["controles/".Length..]));
                conteudo.CopyTo(destino);
            }
    }

    void Carregar()
    {
        var controles = new List<Controle>();
        var erros = new List<string>();
        foreach (var arquivo in Directory.EnumerateFiles(Caminho, "*.json"))
        {
            try
            {
                controles.Add(Ler(Path.GetFileNameWithoutExtension(arquivo), File.ReadAllText(arquivo)));
            }
            catch (Exception e) when (e is JsonException or FormatException or IOException or UnauthorizedAccessException)
            {
                erros.Add($"{Path.GetFileName(arquivo)}: {e.Message}");
            }
        }
        Controles = [.. controles.OrderBy(c => c.Order ?? int.MaxValue).ThenBy(c => c.Name, StringComparer.CurrentCulture)];
        Erros = erros;
    }

    /// <summary>Lê e confere um controle. Lança <see cref="FormatException"/> dizendo onde está o erro.</summary>
    public static Controle Ler(string id, string json)
    {
        var controle = JsonSerializer.Deserialize<Controle>(json, Opcoes) ?? throw new FormatException("o arquivo está vazio");
        if (string.IsNullOrWhiteSpace(controle.Name)) throw new FormatException("falta o campo \"name\"");
        if (controle.Rows is not { Count: > 0 }) throw new FormatException("falta o campo \"rows\"");

        for (var l = 0; l < controle.Rows.Count; l++)
        {
            var linha = controle.Rows[l] ?? throw new FormatException($"a linha {l + 1} está vazia");
            for (var c = 0; c < linha.Count; c++)
                if (linha[c] is { } botao && Problema(botao) is { } problema)
                    throw new FormatException($"linha {l + 1}, botão {c + 1}: {problema}");
        }
        return controle with { Id = id };
    }

    static string? Problema(Botao b)
    {
        if (string.IsNullOrEmpty(b.Text) && string.IsNullOrEmpty(b.Icon)) return "precisa de \"text\" ou \"icon\"";
        if (b.W is <= 0) return "\"w\" precisa ser maior que zero";
        if (b.Color is not null && !Cor().IsMatch(b.Color)) return $"cor inválida \"{b.Color}\" (use #RRGGBB)";
        if (b.Do is not { Count: > 0 }) return "falta o campo \"do\"";
        foreach (var p in b.Do)
        {
            if (p is null) return "há um passo vazio em \"do\"";
            var acoes = new object?[] { p.Key, p.Text, p.Open, p.Wait, p.System }.Count(a => a is not null);
            if (acoes != 1) return "cada passo de \"do\" precisa ter uma ação: key, text, open, wait ou system";
            if (p.Key is { Length: 0 }) return "\"key\" está vazio";
            if (p.Key?.FirstOrDefault(k => k is null || !Nomes.Teclas.Contains(k)) is { } tecla) return $"tecla desconhecida \"{tecla}\"";
            if (p.Wait is < 0 or > 10_000) return "\"wait\" vai de 0 a 10000";
            if (p.System is not null && !Nomes.AcoesDeSistema.Contains(p.System)) return $"ação de sistema desconhecida \"{p.System}\"";
        }
        return null;
    }

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex Cor();

    public void Dispose()
    {
        _vigia.Dispose();
        _espera.Dispose();
    }
}
