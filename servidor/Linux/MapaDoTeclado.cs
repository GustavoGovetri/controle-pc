using System.Collections.Frozen;
using System.Runtime.InteropServices;

namespace ControlePC;

/// <summary>Uma tecla física e o que segurar junto.</summary>
readonly record struct Toque(int Codigo, bool Shift = false, bool AltGr = false);

/// <summary>
/// Que teclas apertar para sair cada caractere. O Wayland só recebe teclas, não texto, e a mesma tecla dá letras
/// diferentes em cada idioma de teclado.
/// </summary>
sealed class MapaDoTeclado
{
    /// <summary>O que uma tecla produz com certa combinação de Shift e AltGr.</summary>
    public readonly record struct Nivel(Toque Toque, uint Simbolo, uint Caractere);

    readonly Dictionary<uint, Toque> _simbolos = [], _caracteres = [];
    readonly HashSet<int> _letras = [];

    public MapaDoTeclado(IEnumerable<Nivel> niveis)
    {
        // Fica o jeito mais simples, com menos teclas para segurar. O teclado numérico por último: alguns programas o tratam diferente.
        foreach (var n in niveis.OrderBy(n => (n.Toque.Shift ? 1 : 0) + (n.Toque.AltGr ? 2 : 0) + (Numerico(n.Toque.Codigo) ? 4 : 0)))
        {
            _simbolos.TryAdd(n.Simbolo, n.Toque);
            if (n.Caractere < 0x20) continue;
            _caracteres.TryAdd(n.Caractere, n.Toque);
            if (n.Toque is { Shift: false, AltGr: false } && System.Text.Rune.IsLetter(new(n.Caractere))) _letras.Add(n.Toque.Codigo);
        }
    }

    static bool Numerico(int codigo) => codigo is 55 or (>= 71 and <= 83) or 96 or 98 or 117 or 118 or 121 or 179 or 180;

    /// <summary>Os toques que digitam o texto, ou nulo se algum caractere não existir neste teclado.</summary>
    public List<Toque>? Planejar(string texto)
    {
        var toques = new List<Toque>(texto.Length + 8);
        foreach (var r in texto.EnumerateRunes())
        {
            if (r.Value == '\r') continue;
            if (r.Value == '\n') toques.Add(new(TecladoLinux.Codigos["enter"]));
            else if (r.Value == '\t') toques.Add(new(TecladoLinux.Codigos["tab"]));
            else if (_caracteres.TryGetValue((uint)r.Value, out var direto)) toques.Add(direto);
            else if (Acentuado.TryGetValue(r.Value, out var partes) && _simbolos.TryGetValue(partes.Acento, out var acento)
                     && _caracteres.TryGetValue(partes.Base, out var letra))
            {
                toques.Add(acento);
                toques.Add(letra);
            }
            else return null;
        }
        return toques;
    }

    /// <summary>Código da tecla que dá este caractere sozinha, para atalhos como Ctrl+C em qualquer idioma de teclado.</summary>
    public int? Tecla(char c) => _caracteres.TryGetValue(c, out var t) && t is { Shift: false, AltGr: false } ? t.Codigo : null;

    /// <summary>O Caps Lock só muda as teclas de letra, inclusive o ç.</summary>
    public bool Letra(int codigo) => _letras.Contains(codigo);

    // Teclas mortas (dead_acute etc.): aperta o acento e depois a letra.
    static readonly FrozenDictionary<int, (uint Acento, uint Base)> Acentuado = new (uint Acento, string Letras, string Bases)[]
    {
        (0xFE50, "àèìòùÀÈÌÒÙ`", "aeiouAEIOU "),
        (0xFE51, "áéíóúýńśźÁÉÍÓÚÝŃŚŹ", "aeiouynszAEIOUYNSZ"), // sem o ć: em português, acento agudo e c dão ç
        (0xFE52, "âêîôûÂÊÎÔÛ^", "aeiouAEIOU "),
        (0xFE53, "ãõñÃÕÑ~", "aonAON "),
        (0xFE57, "äëïöüÿÄËÏÖÜ\"", "aeiouyAEIOU "),
        (0xFE5B, "çÇ", "cC"),
    }.SelectMany(a => a.Letras.Zip(a.Bases, (letra, b) => KeyValuePair.Create((int)letra, (a.Acento, (uint)b)))).ToFrozenDictionary();

    /// <summary>Lê o mapa que o compositor usa. <paramref name="grupo"/> é o idioma ativo, quando há mais de um.</summary>
    public static MapaDoTeclado Ler(string mapa, uint grupo)
    {
        var contexto = xkb_context_new(0);
        if (contexto == 0) throw new IOException("O xkbcommon não iniciou.");
        var keymap = xkb_keymap_new_from_string(contexto, mapa, 1, 0);
        try
        {
            if (keymap == 0) throw new IOException("O mapa do teclado não foi entendido.");
            return new(Niveis(keymap, grupo));
        }
        finally
        {
            if (keymap != 0) xkb_keymap_unref(keymap);
            xkb_context_unref(contexto);
        }
    }

    static List<Nivel> Niveis(nint keymap, uint grupo)
    {
        uint Mascara(string nome) => xkb_keymap_mod_get_index(keymap, nome) is < 32 and var i ? 1u << (int)i : 0;
        uint shift = Mascara("Shift"), altGr = Mascara("Mod5") | Mascara("LevelThree");
        var niveis = new List<Nivel>();
        var mascaras = new uint[16];
        for (var codigo = 1; codigo <= TecladoLinux.UltimaTecla; codigo++)
        {
            var tecla = (uint)codigo + 8; // o xkb conta a partir de 8
            var quantos = xkb_keymap_num_levels_for_key(keymap, tecla, grupo);
            for (uint nivel = 0; nivel < quantos; nivel++)
            {
                if (xkb_keymap_key_get_syms_by_level(keymap, tecla, grupo, nivel, out var simbolos) != 1) continue;
                var n = (int)xkb_keymap_key_get_mods_for_level(keymap, tecla, grupo, nivel, mascaras, (nuint)mascaras.Length);
                // Só serve o que sai com Shift e AltGr; Caps Lock e Num Lock dependem do estado do teclado.
                var i = Array.FindIndex(mascaras, 0, n, m => (m & ~(shift | altGr)) == 0);
                if (i < 0) continue;
                var simbolo = (uint)Marshal.ReadInt32(simbolos);
                niveis.Add(new(new(codigo, (mascaras[i] & shift) != 0, (mascaras[i] & altGr) != 0), simbolo, xkb_keysym_to_utf32(simbolo)));
            }
        }
        return niveis;
    }

    public static uint QuantosIdiomas(string mapa)
    {
        var contexto = xkb_context_new(0);
        var keymap = contexto == 0 ? 0 : xkb_keymap_new_from_string(contexto, mapa, 1, 0);
        var n = keymap == 0 ? 1 : xkb_keymap_num_layouts(keymap);
        if (keymap != 0) xkb_keymap_unref(keymap);
        if (contexto != 0) xkb_context_unref(contexto);
        return n;
    }

    const string Xkb = "libxkbcommon.so.0";
    [DllImport(Xkb)] static extern nint xkb_context_new(int opcoes);
    [DllImport(Xkb)] static extern void xkb_context_unref(nint contexto);
    [DllImport(Xkb)] static extern nint xkb_keymap_new_from_string(nint contexto, [MarshalAs(UnmanagedType.LPUTF8Str)] string mapa, int formato, int opcoes);
    [DllImport(Xkb)] static extern void xkb_keymap_unref(nint keymap);
    [DllImport(Xkb)] static extern uint xkb_keymap_mod_get_index(nint keymap, [MarshalAs(UnmanagedType.LPUTF8Str)] string nome);
    [DllImport(Xkb)] static extern uint xkb_keymap_num_layouts(nint keymap);
    [DllImport(Xkb)] static extern uint xkb_keymap_num_levels_for_key(nint keymap, uint tecla, uint grupo);
    [DllImport(Xkb)] static extern int xkb_keymap_key_get_syms_by_level(nint keymap, uint tecla, uint grupo, uint nivel, out nint simbolos);
    [DllImport(Xkb)] static extern nuint xkb_keymap_key_get_mods_for_level(nint keymap, uint tecla, uint grupo, uint nivel, [Out] uint[] mascaras, nuint tamanho);
    [DllImport(Xkb)] static extern uint xkb_keysym_to_utf32(uint simbolo);
}

/// <summary>Nomes de teclas do protocolo e seus códigos em linux/input-event-codes.h.</summary>
static class TecladoLinux
{
    public const int UltimaTecla = 194; // F24
    public static readonly FrozenDictionary<string, int> Codigos = Montar();

    static FrozenDictionary<string, int> Montar()
    {
        var mapa = new Dictionary<string, int>
        {
            ["ctrl"] = 29, ["shift"] = 42, ["alt"] = 56, ["win"] = 125,
            ["enter"] = 28, ["esc"] = 1, ["tab"] = 15, ["space"] = 57, ["backspace"] = 14,
            ["delete"] = 111, ["insert"] = 110, ["home"] = 102, ["end"] = 107, ["pageup"] = 104, ["pagedown"] = 109,
            ["up"] = 103, ["down"] = 108, ["left"] = 105, ["right"] = 106,
            ["capslock"] = 58, ["numlock"] = 69, ["printscreen"] = 99, ["pause"] = 119, ["menu"] = 127,
            ["plus"] = 13, ["minus"] = 12, ["comma"] = 51, ["period"] = 52,
            ["volumeup"] = 115, ["volumedown"] = 114, ["volumemute"] = 113,
            ["playpause"] = 164, ["stop"] = 166, ["nexttrack"] = 163, ["prevtrack"] = 165,
            ["browserback"] = 158, ["browserforward"] = 159, ["browserrefresh"] = 173, ["browserhome"] = 172,
        };
        // As posições de um teclado americano; MapaDoTeclado corrige as letras para os outros.
        foreach (var (primeiro, letras) in new[] { (2, "1234567890"), (16, "qwertyuiop"), (30, "asdfghjkl"), (44, "zxcvbnm") })
            for (var i = 0; i < letras.Length; i++) mapa[letras[i].ToString()] = primeiro + i;
        for (var i = 1; i <= 24; i++) mapa[$"f{i}"] = i switch { <= 10 => 58 + i, <= 12 => 76 + i, _ => 170 + i };
        return mapa.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }
}
