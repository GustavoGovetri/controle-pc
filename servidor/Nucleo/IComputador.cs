using System.Collections.Frozen;

namespace ControlePC;

/// <summary>Tudo o que o celular consegue fazer no PC. Cada sistema tem a sua versão; os testes usam uma falsa.</summary>
interface IComputador
{
    void Mover(int dx, int dy);
    void Rolar(int x, int y);
    void Botao(string botao, bool apertar);
    void Texto(string texto);
    void Teclas(IReadOnlyList<string> teclas);
    /// <summary>Abre programa, arquivo, pasta ou site. Lança <see cref="InvalidOperationException"/> se não conseguir.</summary>
    void Abrir(string alvo, string? argumentos);
    void Sistema(string acao);
    /// <summary>Explica por que o sistema está ignorando os comandos agora; nulo quando está tudo certo.</summary>
    string? Impedimento();
}

/// <summary>Nomes que o protocolo aceita (PROTOCOLO.md).</summary>
static class Nomes
{
    public static readonly string[] AcoesDeSistema =
        ["lock", "sleep", "hibernate", "shutdown", "restart", "logoff", "displayoff"];

    public static readonly FrozenSet<string> Teclas = new[]
    {
        "ctrl", "shift", "alt", "win", "enter", "esc", "tab", "space", "backspace", "delete", "insert", "home", "end",
        "pageup", "pagedown", "up", "down", "left", "right", "capslock", "numlock", "printscreen", "pause", "menu",
        "plus", "minus", "comma", "period", "volumeup", "volumedown", "volumemute", "playpause", "stop", "nexttrack",
        "prevtrack", "browserback", "browserforward", "browserrefresh", "browserhome",
    }
    .Concat(Enumerable.Range('a', 26).Concat(Enumerable.Range('0', 10)).Select(c => ((char)c).ToString()))
    .Concat(Enumerable.Range(1, 24).Select(i => $"f{i}"))
    .ToFrozenSet(StringComparer.OrdinalIgnoreCase);
}
