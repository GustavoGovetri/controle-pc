package com.controlepc.app

/** Um botão de tecla ou atalho. [hint] é a explicação curta mostrada embaixo da combinação. */
data class KeyAction(
    val label: String,
    val keys: List<String>,
    val hint: String? = null,
    val repeat: Boolean = false,
    val confirm: String? = null,
)

/** Botões do mesmo tamanho; [minWidth] em dp decide quantos cabem por linha. */
data class KeyBlock(val minWidth: Int, val keys: List<KeyAction>)

data class KeyGroup(val title: String, val blocks: List<KeyBlock>)

private fun key(label: String, name: String, hint: String? = null, repeat: Boolean = false) =
    KeyAction(label, listOf(name), hint, repeat)

private fun combo(label: String, hint: String, vararg keys: String, repeat: Boolean = false, confirm: String? = null) =
    KeyAction(label, keys.toList(), hint, repeat, confirm)

/**
 * As teclas e os atalhos de cada sistema. No Linux são os atalhos padrão do KDE Plasma 6, onde a tecla Windows se
 * chama Meta.
 */
class Keys private constructor(linux: Boolean) {
    private val meta = if (linux) "Meta" else "Win"

    /** Ficam presas até a próxima tecla. */
    val modifiers = modifierNames.zip(listOf("Ctrl", "Alt", "Shift", meta))

    private val esc = key("Esc", "esc")
    private val tab = key("Tab", "tab", repeat = true)
    private val shiftTab = KeyAction("Shift+Tab", listOf("shift", "tab"), repeat = true)
    private val win = key(meta, "win", "Iniciar")
    private val enter = key("Enter", "enter")
    private val altTab = combo("Alt+Tab", "Trocar janela", "alt", "tab")
    private val copy = combo("Ctrl+C", "Copiar", "ctrl", "c")
    private val paste = combo("Ctrl+V", "Colar", "ctrl", "v")
    private val undo = combo("Ctrl+Z", "Desfazer", "ctrl", "z")
    private val delete = key("Delete", "delete", repeat = true)
    private val navigation = listOf(key("Home", "home"), key("End", "end"), key("PgUp", "pageup"), key("PgDn", "pagedown"))
    private val arrows = listOf(
        key("←", "left", repeat = true),
        key("↑", "up", repeat = true),
        key("↓", "down", repeat = true),
        key("→", "right", repeat = true),
    )
    private val functions = (1..12).map { key("F$it", "f$it") }

    /** Sempre à vista embaixo do touchpad. */
    val quick = listOf(esc, tab, shiftTab, win, enter, altTab, copy, paste, undo)

    /** Acima do teclado do celular, que já tem letras, Enter e Backspace. */
    val typing = arrows + navigation + delete + functions

    val panel = listOf(
        KeyGroup(
            "Teclas",
            listOf(
                KeyBlock(
                    76,
                    listOf(
                        esc, tab, shiftTab, win, enter,
                        key("Espaço", "space"),
                        key("Backspace", "backspace", repeat = true),
                        delete,
                        key("Insert", "insert"),
                    ) + navigation + listOf(
                        key("PrtSc", "printscreen"),
                        key("Caps Lock", "capslock"),
                        key("Menu", "menu"),
                    ),
                ),
                KeyBlock(64, arrows),
                KeyBlock(48, functions),
            ),
        ),
        KeyGroup(
            "Edição",
            listOf(
                KeyBlock(
                    100,
                    listOf(
                        copy, paste,
                        combo("Ctrl+X", "Recortar", "ctrl", "x"),
                        undo,
                        combo("Ctrl+Y", "Refazer", "ctrl", "y"),
                        combo("Ctrl+A", "Selecionar tudo", "ctrl", "a"),
                        combo("Ctrl+S", "Salvar", "ctrl", "s"),
                        combo("Ctrl+F", "Localizar", "ctrl", "f"),
                        combo("Ctrl+P", "Imprimir", "ctrl", "p"),
                    ),
                ),
            ),
        ),
        KeyGroup(
            "Janelas",
            listOf(
                KeyBlock(
                    100,
                    listOf(
                        altTab,
                        combo("Alt+F4", "Fechar janela", "alt", "f4", confirm = "Fechar a janela que está na frente no PC?"),
                        combo("$meta+D", "Ver a área de trabalho", "win", "d"),
                        if (linux) combo("Meta+W", "Todas as janelas", "win", "w")
                        else combo("Win+Tab", "Todas as janelas", "win", "tab"),
                        combo("$meta+E", "Abrir arquivos", "win", "e"),
                        combo("$meta+Shift+S", "Capturar a tela", "win", "shift", "s"),
                        combo("$meta+←", "Metade esquerda", "win", "left"),
                        combo("$meta+→", "Metade direita", "win", "right"),
                        if (linux) combo("Meta+PgUp", "Maximizar", "win", "pageup")
                        else combo("Win+↑", "Maximizar", "win", "up"),
                        if (linux) combo("Meta+PgDn", "Minimizar", "win", "pagedown")
                        else combo("Win+↓", "Minimizar", "win", "down"),
                        if (linux) combo("Ctrl+Alt+T", "Abrir terminal", "ctrl", "alt", "t")
                        else combo("Ctrl+Shift+Esc", "Gerenciador de Tarefas", "ctrl", "shift", "esc"),
                    ),
                ),
            ),
        ),
        KeyGroup(
            "Navegador",
            listOf(
                KeyBlock(
                    100,
                    listOf(
                        combo("Ctrl+T", "Nova aba", "ctrl", "t"),
                        combo("Ctrl+W", "Fechar aba", "ctrl", "w"),
                        combo("Ctrl+Shift+T", "Reabrir aba", "ctrl", "shift", "t"),
                        combo("Ctrl+Tab", "Próxima aba", "ctrl", "tab"),
                        combo("Ctrl+Shift+Tab", "Aba anterior", "ctrl", "shift", "tab"),
                        combo("F5", "Atualizar", "f5"),
                    ),
                ),
            ),
        ),
    )

    companion object {
        /** Na ordem de apertar. */
        val modifierNames = listOf("ctrl", "alt", "shift", "win")

        private val windows = Keys(linux = false)
        private val linux = Keys(linux = true)

        fun of(os: Os) = if (os == Os.Linux) linux else windows
    }
}
