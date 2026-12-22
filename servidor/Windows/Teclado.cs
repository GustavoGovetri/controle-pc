namespace ControlePC;

/// <summary>Nomes de teclas do protocolo e seus códigos no Windows.</summary>
static class Teclado
{
    public static readonly Dictionary<string, ushort> Codigos = Montar();

    public static ushort Codigo(string nome) =>
        Codigos.TryGetValue(nome, out var codigo) ? codigo : throw new ArgumentException($"Tecla desconhecida: {nome}");

    static Dictionary<string, ushort> Montar()
    {
        var mapa = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase)
        {
            ["ctrl"] = 0x11, ["shift"] = 0x10, ["alt"] = 0x12, ["win"] = 0x5B,
            ["enter"] = 0x0D, ["esc"] = 0x1B, ["tab"] = 0x09, ["space"] = 0x20, ["backspace"] = 0x08,
            ["delete"] = 0x2E, ["insert"] = 0x2D, ["home"] = 0x24, ["end"] = 0x23, ["pageup"] = 0x21, ["pagedown"] = 0x22,
            ["up"] = 0x26, ["down"] = 0x28, ["left"] = 0x25, ["right"] = 0x27,
            ["capslock"] = 0x14, ["numlock"] = 0x90, ["printscreen"] = 0x2C, ["pause"] = 0x13, ["menu"] = 0x5D,
            ["plus"] = 0xBB, ["minus"] = 0xBD, ["comma"] = 0xBC, ["period"] = 0xBE,
            ["volumeup"] = 0xAF, ["volumedown"] = 0xAE, ["volumemute"] = 0xAD,
            ["playpause"] = 0xB3, ["stop"] = 0xB2, ["nexttrack"] = 0xB0, ["prevtrack"] = 0xB1,
            ["browserback"] = 0xA6, ["browserforward"] = 0xA7, ["browserrefresh"] = 0xA8, ["browserhome"] = 0xAC,
        };
        for (var c = 'a'; c <= 'z'; c++) mapa[c.ToString()] = char.ToUpperInvariant(c);
        for (var c = '0'; c <= '9'; c++) mapa[c.ToString()] = c;
        for (var i = 1; i <= 24; i++) mapa[$"f{i}"] = (ushort)(0x6F + i);
        return mapa;
    }

    // Sem esta marca, as setas e afins viram as teclas do teclado numérico.
    public static bool Estendida(ushort codigo) =>
        codigo is (>= 0x21 and <= 0x28) or 0x2C or 0x2D or 0x2E or 0x5B or 0x5D or 0x90 or (>= 0xA6 and <= 0xB3);
}
