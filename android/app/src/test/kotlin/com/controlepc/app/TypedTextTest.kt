package com.controlepc.app

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class TypedTextTest {
    @Test
    fun `digitar e apagar`() {
        assertEquals(Edit(0, "o"), textEdit("", "o"))
        assertEquals(Edit(0, "á"), textEdit("ol", "olá"))
        assertEquals(Edit(1, ""), textEdit("olá", "ol"))
        assertEquals(Edit(0, ""), textEdit("olá", "olá"))
    }

    @Test
    fun `corretor troca a palavra`() {
        assertEquals(Edit(2, "ão "), textEdit("nao", "não "))
        assertEquals(Edit(1, "ocê "), textEdit("vc", "você "))
        assertEquals(Edit(10, "allo mundo"), textEdit("hello mundo", "hallo mundo")) // mudança no meio da linha
    }

    @Test
    fun `emoji some com um Backspace so`() {
        assertEquals(Edit(1, ""), textEdit("oi 😀", "oi "))
        assertEquals(Edit(1, "😁"), textEdit("😀", "😁")) // os dois começam com a mesma metade UTF-16
        assertEquals(Edit(1, ""), textEdit("👨‍👩‍👧", ""))
        assertEquals(Edit(1, "👍"), textEdit("👍🏽", "👍"))
        assertEquals(Edit(1, "a"), textEdit("a\u0301", "a"))
    }

    /** Aplica no campo e em um "PC" de mentira, que só entende Backspace e texto no fim. */
    private class Fake {
        val field = TypedText()
        var pc = "antes "
        fun set(visible: String) = apply(field.change(field.raw.take(field.guard) + visible))
        fun backspaceOnEmpty() = apply(field.change(field.raw.dropLast(1)))
        fun apply(edit: Edit) {
            pc = pc.dropLast(edit.backspaces) + edit.text
        }
    }

    @Test
    fun `o PC acompanha o campo`() {
        val fake = Fake()
        for (step in listOf("v", "vc", "você", "você ", "você eh", "você é ", "você é", "vocês é", "")) {
            fake.set(step)
            assertEquals("antes $step", fake.pc)
        }
    }

    @Test
    fun `Backspace com o campo vazio continua apagando no PC`() {
        val fake = Fake()
        repeat(3) { fake.backspaceOnEmpty() }
        assertEquals("ant", fake.pc)
        assertFalse(fake.field.exhausted)
        fake.set("x")
        assertEquals("antx", fake.pc)
    }

    @Test
    fun `apagar tudo de uma vez nao come o texto anterior`() {
        val fake = Fake()
        fake.set("abc")
        fake.apply(fake.field.change(""))
        assertEquals("antes ", fake.pc)
        assertTrue(fake.field.exhausted)
        // Com o campo vazio, um apagar em bloco vale por um Backspace só.
        fake.field.reset()
        fake.apply(fake.field.change(""))
        assertEquals("antes", fake.pc)
    }

    @Test
    fun `espacos digitados nao se confundem com a guarda`() {
        val fake = Fake()
        fake.set("  a")
        assertEquals("antes   a", fake.pc)
        fake.set("  ")
        fake.set(" ")
        assertEquals("antes  ", fake.pc)
    }

    @Test
    fun `letra logo depois de atalho ou Enter nao se perde`() {
        for (last in listOf("c", "oi\n")) {
            val field = TypedText()
            field.change(field.raw + last)
            field.hide()
            assertEquals("", field.visible)
            assertTrue(field.shouldReset(composing = true))
            assertEquals(Edit(0, "v"), field.change(field.raw + "v"))
            assertEquals(Edit(1, ""), field.change(field.raw.dropLast(1)))
            assertEquals(Edit(1, ""), field.change(field.raw.dropLast(1))) // já dentro da parte escondida
        }
    }

    @Test
    fun `corretor que mexe na parte escondida so altera o que esta visivel`() {
        val field = TypedText()
        val guard = field.raw
        field.change("${guard}c")
        field.hide()
        field.change("${guard}cv")
        assertEquals(Edit(1, "V "), field.change("${guard}CV "))
    }

    @Test
    fun `campo recomeca quando fica longo`() {
        val field = TypedText()
        val guard = field.raw
        field.change("${guard}oi")
        assertFalse(field.shouldReset(composing = false))
        field.change(guard + "palavra ".repeat(50))
        assertTrue(field.shouldReset(composing = false))
        assertFalse(field.shouldReset(composing = true))
    }

    @Test
    fun `letra vira tecla para combinar com Ctrl`() {
        assertEquals(listOf("c"), keysFor('c'))
        assertEquals(listOf("shift", "c"), keysFor('C'))
        assertEquals(listOf("enter"), keysFor('\n'))
        assertEquals(null, keysFor('é'))
    }
}
