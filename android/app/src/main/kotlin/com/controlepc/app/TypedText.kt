package com.controlepc.app

import java.text.BreakIterator

/** O que fazer no PC para acompanhar uma mudança no campo de texto do celular. */
data class Edit(val backspaces: Int, val text: String)

/**
 * O cursor do PC fica sempre no fim do que foi digitado. Por isso qualquer mudança (corretor, sugestão, ditado)
 * vira: apagar até o começo da parte que mudou e digitar o resto de novo.
 */
fun textEdit(old: String, new: String): Edit {
    var same = 0
    while (same < minOf(old.length, new.length) && old[same] == new[same]) same++

    // Não corta um emoji ou um acento combinado ao meio.
    val oldBreaks = BreakIterator.getCharacterInstance().apply { setText(old) }
    val newBreaks = BreakIterator.getCharacterInstance().apply { setText(new) }
    while (same > 0 && !(oldBreaks.isBoundary(same) && newBreaks.isBoundary(same))) same--

    return Edit(countCharacters(old.substring(same)), new.substring(same))
}

/** Conta o que a pessoa vê como um caractere; um emoji composto some com um só Backspace. */
private fun countCharacters(text: String): Int {
    val breaks = BreakIterator.getCharacterInstance().apply { setText(text) }
    var count = 0
    while (breaks.next() != BreakIterator.DONE) count++
    return count
}

/**
 * Conteúdo do campo de texto. O começo, a "guarda", fica escondido. Ela nasce com espaços: com o campo vazio, o
 * teclado do Android não avisa que o Backspace foi apertado, e com a guarda ele apaga um dos espaços.
 */
class TypedText {
    var guard = GUARD
        private set
    var raw = " ".repeat(GUARD)
        private set
    val visible get() = raw.drop(guard)

    fun reset() {
        guard = GUARD
        raw = " ".repeat(GUARD)
    }

    fun change(new: String): Edit {
        val before = visible
        val ateGuard = new.length < guard
        guard = minOf(guard, new.length)
        raw = new
        val edit = textEdit(before, visible)
        return if (ateGuard && before.isEmpty()) edit.copy(backspaces = 1) else edit
    }

    /**
     * Esconde o que já foi digitado, sem mexer no campo. Trocar o texto do campo reinicia o teclado do Android,
     * que nesse instante perde a letra seguinte; por isso [reset] espera uma pausa na digitação.
     */
    fun hide() {
        guard = raw.length
    }

    /** A guarda está acabando: sem recomeçar já, o Backspace para de funcionar. */
    val exhausted get() = guard < GUARD / 4

    /** Vale a pena recomeçar o campo na próxima pausa. */
    fun shouldReset(composing: Boolean) =
        guard != GUARD || (visible.length > 300 && !composing && raw.last().isWhitespace())

    private companion object {
        const val GUARD = 32
    }
}

/** Tecla que produz o caractere, para combinar com Ctrl, Alt, Shift ou Win. Nulo se não houver no protocolo. */
fun keysFor(char: Char): List<String>? = when (char) {
    in 'a'..'z', in '0'..'9' -> listOf(char.toString())
    in 'A'..'Z' -> listOf("shift", char.lowercase())
    ' ' -> listOf("space")
    '\n' -> listOf("enter")
    '\t' -> listOf("tab")
    '+' -> listOf("plus")
    '-' -> listOf("minus")
    ',' -> listOf("comma")
    '.' -> listOf("period")
    else -> null
}
