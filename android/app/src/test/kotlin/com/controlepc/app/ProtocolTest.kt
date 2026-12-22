package com.controlepc.app

import org.json.JSONArray
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

class ProtocolTest {
    private val document = File("../../PROTOCOLO.md").readText()

    /** Nomes entre crases em uma seção do PROTOCOLO.md. */
    private fun namesIn(section: String): Set<String> {
        val body = document.substringAfter("## $section\n").substringBefore("\n## ")
        return Regex("`([a-z0-9_]+)`").findAll(body).map { it.groupValues[1] }.toSet()
    }

    @Test
    fun `teclas dos botoes existem no protocolo`() {
        val documented = namesIn("Nomes de teclas")
        assertTrue("a seção de teclas mudou de formato", documented.containsAll(listOf("ctrl", "printscreen", "f24")))
        val valid = documented + ('a'..'z').map { it.toString() } + (0..9).map { it.toString() } + (1..24).map { "f$it" }

        val buttons = Os.entries.map(Keys::of).flatMap { it.quick + it.typing + it.panelKeys() }
        val typed = (' '..'~').plus(listOf('\n', '\t')).mapNotNull(::keysFor).flatten()
        val used = buttons.flatMap { it.keys } + Keys.modifierNames + typed + "backspace"
        assertEquals(emptySet<String>(), used.toSet() - valid)
    }

    private fun Keys.panelKeys() = panel.flatMap { it.blocks }.flatMap { it.keys }

    @Test
    fun `atalhos pedidos estao a um toque`() {
        val keys = Keys.of(Os.Windows)
        assertEquals(
            listOf("Esc", "Tab", "Shift+Tab", "Win", "Enter", "Alt+Tab", "Ctrl+C", "Ctrl+V", "Ctrl+Z"),
            keys.quick.map { it.label },
        )
        assertEquals(listOf("shift", "tab"), keys.quick.single { it.label == "Shift+Tab" }.keys)
        assertEquals(listOf("win"), keys.quick.single { it.label == "Win" }.keys)
        assertNotNull(keys.panelKeys().single { it.label == "Alt+F4" }.confirm)
    }

    @Test
    fun `no Linux muda so o que o KDE faz diferente`() {
        val windows = Keys.of(Os.Windows)
        val linux = Keys.of(Os.Linux)
        assertEquals(listOf("Ctrl", "Alt", "Shift", "Win"), windows.modifiers.map { it.second })
        assertEquals(listOf("Ctrl", "Alt", "Shift", "Meta"), linux.modifiers.map { it.second })
        assertEquals(windows.modifiers.map { it.first }, linux.modifiers.map { it.first })
        assertEquals(listOf("win"), linux.quick.single { it.label == "Meta" }.keys)

        fun Keys.combos() = panelKeys().associate { it.hint to (it.label to it.keys) }
        val changed = linux.combos().filter { (hint, combo) -> windows.combos()[hint]?.second != combo.second }
        assertEquals(
            mapOf(
                "Todas as janelas" to ("Meta+W" to listOf("win", "w")),
                "Maximizar" to ("Meta+PgUp" to listOf("win", "pageup")),
                "Minimizar" to ("Meta+PgDn" to listOf("win", "pagedown")),
                "Abrir terminal" to ("Ctrl+Alt+T" to listOf("ctrl", "alt", "t")),
            ),
            changed,
        )
        assertEquals("Meta+Shift+S" to listOf("win", "shift", "s"), linux.combos()["Capturar a tela"])
        assertEquals("Win+Tab" to listOf("win", "tab"), windows.combos()["Todas as janelas"])
        assertEquals("Ctrl+Shift+Esc" to listOf("ctrl", "shift", "esc"), windows.combos()["Gerenciador de Tarefas"])
        assertEquals(emptyList<String>(), linux.panelKeys().map { it.label }.filter { "Win" in it })
        assertEquals(windows.panelKeys().size, linux.panelKeys().size)
    }

    @Test
    fun `todo icone do protocolo tem desenho`() {
        val names = namesIn("Nomes de ícones")
        assertTrue("a seção de ícones mudou de formato", names.size > 40)
        assertEquals(emptyList<String>(), names.filter { protocolIcon(it) == null })
        assertNull(protocolIcon("inexistente"))
    }

    @Test
    fun `mensagens do app sao o JSON do protocolo`() {
        fun fields(json: String) = JSONObject(json).let { o -> o.keys().asSequence().associateWith { "${o[it]}" } }
        fun same(expected: String, actual: String) = assertEquals(fields(expected), fields(actual))
        same("""{"t":"hello","v":2,"name":"Galaxy \"S23\"","id":"3f2b"}""", ClientMessage.hello("Galaxy \"S23\"", "3f2b"))
        same("""{"t":"auth","proof":"WfX2+/M="}""", ClientMessage.auth("WfX2+/M="))
        same("""{"t":"move","x":3,"y":-2}""", ClientMessage.motion("move", 3, -2))
        same("""{"t":"scroll","x":0,"y":-30}""", ClientMessage.motion("scroll", 0, -30))
        same("""{"t":"click","b":"left","n":1}""", ClientMessage.click("left"))
        same("""{"t":"down","b":"left"}""", ClientMessage.down("left"))
        same("""{"t":"up","b":"left"}""", ClientMessage.up("left"))
        same("""{"t":"key","k":["ctrl","c"]}""", ClientMessage.key(listOf("ctrl", "c")))
        same("""{"t":"run","c":"midia","b":"0.1"}""", ClientMessage.run("midia", "0.1"))
        same("""{"t":"ping"}""", ClientMessage.PING)
        same("""{"t":"text","s":"olá\n😀"}""", ClientMessage.text("olá\n😀").single())
    }

    @Test
    fun `texto longo e dividido sem quebrar emoji nem passar de 64 KB`() {
        val text = "a" + "😀".repeat(9000)
        val lines = ClientMessage.text(text)
        assertTrue(lines.size > 1)
        assertTrue(lines.all { it.toByteArray().size < 64 * 1024 && '\n' !in it })
        assertEquals(text, lines.joinToString("") { JSONObject(it).getString("s") })
        assertEquals(emptyList<String>(), ClientMessage.text(""))
    }

    @Test
    fun `le os controles do servidor`() {
        val welcome = parseServerMessage(
            """{"t":"welcome","v":2,"name":"PC-SALA","novo":1,"controls":[{"id":"midia","name":"Mídia","icon":"music","rows":[
               [{"id":"0.0","icon":"previous","text":"Anterior"},{"id":"0.1","icon":"play","w":2,"color":"#1a2B3c","repeat":true},null],
               [{"id":"1.0","text":"Desligar","confirm":true,"color":"azul","w":0}]]}]}""",
        ) as ServerMessage.Welcome
        assertEquals("PC-SALA", welcome.name)
        val control = welcome.controls.single()
        assertEquals("Mídia", control.name)
        val (first, second, empty) = control.rows[0]
        assertEquals(ControlButton("0.0", "Anterior", "previous", 1f, null, repeat = false, confirm = false), first)
        assertEquals(ControlButton("0.1", null, "play", 2f, 0xFF1A2B3C.toInt(), repeat = true, confirm = false), second)
        assertNull(empty)
        assertEquals(ControlButton("1.0", "Desligar", null, 1f, null, repeat = false, confirm = true), control.rows[1][0])
    }

    @Test
    fun `le as mensagens da entrada`() {
        assertEquals(
            ServerMessage.Auth("AAEC+/==", 100_000, "AwQF"),
            parseServerMessage("""{"t":"auth","salt":"AAEC+/==","iterations":100000,"nonce":"AwQF"}"""),
        )
        assertTrue(ServerMessage.Auth("AAEC", 10_000, "AwQF").valid)
        assertFalse(ServerMessage.Auth("AAEC", 9_999, "AwQF").valid)
        assertTrue(ServerMessage.Auth("AAEC", 1_000_000, "AwQF").valid)
        assertFalse(ServerMessage.Auth("AAEC", 1_000_001, "AwQF").valid)
        assertFalse(ServerMessage.Auth("", 100_000, "AwQF").valid)
        assertFalse(ServerMessage.Auth("AAEC", 100_000, "!").valid)
        assertEquals(ServerMessage.Pending, parseServerMessage("""{"t":"pending"}"""))
        assertEquals(ServerMessage.Denied("password"), parseServerMessage("""{"t":"denied","reason":"password"}"""))
        fun os(field: String) = (parseServerMessage("""{"t":"welcome","name":"PC"$field}""") as ServerMessage.Welcome).os
        assertEquals(Os.Linux, os(""","os":"linux""""))
        assertEquals(Os.Windows, os(""","os":"windows""""))
        assertEquals(Os.Windows, os(""))
    }

    @Test
    fun `mensagens estranhas nao derrubam o app`() {
        assertEquals(ServerMessage.Error("Falhou"), parseServerMessage("""{"t":"error","m":"Falhou"}"""))
        assertEquals(ServerMessage.Controls(emptyList()), parseServerMessage("""{"t":"controls","controls":[]}"""))
        assertEquals(ServerMessage.Controls(emptyList()), parseServerMessage("""{"t":"controls","controls":[1,null,{}]}"""))
        for (line in listOf("", "oi", "[]", """{"t":"pong"}""", """{"t":"futuro"}""", """{"x":1}""", JSONArray().toString())) {
            assertNull(line, parseServerMessage(line))
        }
    }
}
