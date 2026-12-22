package com.controlepc.app

import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.asCoroutineDispatcher
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withTimeout
import org.json.JSONObject
import org.junit.After
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.BufferedReader
import java.net.InetAddress
import java.net.ServerSocket
import java.net.Socket
import java.net.SocketTimeoutException
import java.util.Base64
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.Executors

/** A conexão de verdade, por sockets, contra um servidor de mentira na própria máquina. */
class LinkTest {
    private val main = Executors.newSingleThreadExecutor()
    private val scope = CoroutineScope(main.asCoroutineDispatcher())
    private val remembered = mutableListOf<Pc>()
    private val keys = FakeKeys().apply { saveKey(SALT, derive(SALT)) } // já conectou antes, salvo quando o teste limpa
    private val link = Link(scope, { _, _ -> }, "Celular", ID, keys, remembered::add)
    private val server = ServerSocket(0, 5, InetAddress.getByName("127.0.0.1")).apply { soTimeout = 5_000 }
    private val pc = Pc("127.0.0.1", "127.0.0.1", server.localPort)

    @After
    fun close() {
        scope.cancel()
        main.shutdown()
        server.close()
    }

    private fun onMain(action: Link.() -> Unit) = main.submit { link.action() }.get()

    private inline fun <reified T : LinkState> await(): T = runBlocking {
        withTimeout(8_000) { link.state.first { it is T } as T }
    }

    private class Client(val socket: Socket) {
        val input: BufferedReader = socket.apply { soTimeout = 5_000 }.getInputStream().bufferedReader()
        fun send(line: String) = socket.getOutputStream().write("$line\n".toByteArray())
        fun line(): String? = input.readLine()
    }

    private class FakeKeys : PasswordKeys {
        val saved = ConcurrentHashMap<String, ByteArray>()
        override fun key(salt: String) = saved[salt]
        override fun saveKey(salt: String, key: ByteArray) = saved.set(salt, key)
        override fun forgetKey(salt: String) { saved.remove(salt) }
    }

    private fun derive(salt: String) = deriveKey(PASSWORD, Base64.getDecoder().decode(salt), ITERATIONS)

    private fun hello() = Client(server.accept()).also { assertEquals(ClientMessage.hello("Celular", ID), it.line()) }

    private fun askPassword(salt: String = SALT, iterations: Long = ITERATIONS.toLong()) = hello().also {
        it.send("""{"t":"auth","salt":"$salt","iterations":$iterations,"nonce":"$NONCE"}""")
    }

    /** Aceita o app e confere a senha, sem responder ainda. */
    private fun login(salt: String = SALT) = askPassword(salt).also {
        assertEquals(ClientMessage.auth(proof(derive(salt), Base64.getDecoder().decode(NONCE), ID)), it.line())
    }

    private fun Client.welcome(name: String = "PC-SALA", controls: String = "[]", os: String = "windows") =
        send("""{"t":"welcome","v":2,"name":"$name","os":"$os","controls":$controls}""")

    private fun welcome(name: String = "PC-SALA", controls: String = "[]") = login().also { it.welcome(name, controls) }

    /** Conecta e derruba a conexão, para o próximo `accept` ser uma reconexão automática. */
    private fun connectAndDrop() {
        onMain { connect(pc) }
        val first = welcome()
        await<LinkState.Online>()
        first.socket.close()
    }

    @Test
    fun `conecta, envia na ordem e recebe`() {
        onMain { connect(pc) }
        assertTrue(link.state.value is LinkState.Connecting)
        val client = welcome(controls = """[{"id":"midia","name":"Mídia","rows":[]}]""")
        assertEquals(pc.copy(name = "PC-SALA"), await<LinkState.Online>().pc)
        assertEquals(listOf(pc.copy(name = "PC-SALA")), remembered)
        assertEquals("midia", link.controls.value.single().id)

        onMain {
            motion("move", 2, 0)
            motion("move", 3, 1)
            send(ClientMessage.click(LEFT))
        }
        // Os dois movimentos podem sair somados ou separados, mas sempre antes do clique.
        val lines = generateSequence { client.line() }.takeWhile { it != ClientMessage.click(LEFT) }.toList()
        assertEquals(5, lines.sumOf { JSONObject(it).getInt("x") })

        client.send("""{"t":"controls","controls":[]}""")
        runBlocking { withTimeout(5_000) { link.controls.first { it.isEmpty() } } }
        // O protocolo pede um ping a cada 5 s; a leitura do servidor de mentira também espera 5 s.
        client.socket.soTimeout = 7_000
        assertEquals(ClientMessage.PING, client.line())
    }

    @Test
    fun `reconecta sozinho quando a conexao cai, sem repetir o que ficou para tras`() {
        onMain { connect(pc) }
        val first = welcome()
        await<LinkState.Online>()
        first.socket.close()
        await<LinkState.Retrying>()
        onMain { send(ClientMessage.click(LEFT)) } // perdido de propósito
        val second = welcome()
        await<LinkState.Online>()
        onMain { send(ClientMessage.click(RIGHT)) }
        assertEquals(ClientMessage.click(RIGHT), second.line())
    }

    @Test
    fun `primeira tentativa que falha para e explica`() {
        server.close()
        onMain { connect(pc) }
        assertTrue(await<LinkState.Failed>().error.isNotBlank())
        assertTrue(remembered.isEmpty())
    }

    @Test
    fun `outro servico na porta e reconhecido`() {
        onMain { connect(pc) }
        Client(server.accept()).apply {
            line()
            send("HTTP/1.1 400 Bad Request")
            socket.close()
        }
        assertTrue(await<LinkState.Failed>().error.contains("não é o Controle PC"))
    }

    @Test
    fun `senha certa de celular aprovado entra e guarda a chave`() {
        keys.saved.clear()
        onMain { connect(pc, PASSWORD) }
        login().welcome(os = "linux")
        assertEquals(pc.copy(name = "PC-SALA", os = Os.Linux), await<LinkState.Online>().pc)
        assertArrayEquals(derive(SALT), keys.saved[SALT])
    }

    @Test
    fun `sem chave nem senha fecha a conexao e pergunta`() {
        keys.saved.clear()
        onMain { connect(pc) }
        val client = askPassword()
        assertEquals(LinkState.NeedsPassword(pc), await<LinkState.NeedsPassword>())
        assertNull(client.line())
        assertNoConnection()

        onMain { connect(pc, PASSWORD) }
        welcome()
        await<LinkState.Online>()
    }

    @Test
    fun `pending espera pingando ate o welcome`() {
        onMain { connect(pc) }
        val client = login()
        client.send("""{"t":"pending"}""")
        await<LinkState.Pending>()
        onMain { send(ClientMessage.click(LEFT)) } // ainda não pode mandar nada
        client.socket.soTimeout = 7_000
        repeat(2) {
            assertEquals(ClientMessage.PING, client.line())
            client.send("""{"t":"pong"}""")
        }
        assertTrue(link.state.value is LinkState.Pending)
        client.welcome()
        await<LinkState.Online>()
        onMain { send(ClientMessage.click(RIGHT)) }
        assertEquals(ClientMessage.click(RIGHT), client.line())
    }

    @Test
    fun `senha errada apaga a chave e pergunta de novo`() {
        keys.saved.clear()
        onMain { connect(pc, PASSWORD) }
        login().send("""{"t":"denied","reason":"password"}""")
        assertTrue(await<LinkState.NeedsPassword>().note!!.contains("errada"))
        assertTrue(keys.saved.isEmpty())
        assertNoConnection()
        assertTrue(remembered.isEmpty())
    }

    @Test
    fun `senha recusada em uma reconexao tambem para`() {
        connectAndDrop()
        login().send("""{"t":"denied","reason":"password"}""")
        await<LinkState.NeedsPassword>()
        assertTrue(keys.saved.isEmpty())
        assertNoConnection()
    }

    @Test
    fun `salt trocado em uma reconexao pede a senha e guarda as duas chaves`() {
        connectAndDrop()
        assertNull(askPassword(OTHER_SALT).line())
        assertNotNull(await<LinkState.NeedsPassword>().note)
        assertNoConnection()

        onMain { connect(pc, PASSWORD) }
        login(OTHER_SALT).welcome()
        await<LinkState.Online>()
        assertEquals(setOf(SALT, OTHER_SALT), keys.saved.keys.toSet())
    }

    @Test
    fun `senha digitada antes nao e tentada em um salt novo`() {
        keys.saved.clear()
        onMain { connect(pc, PASSWORD) }
        val first = welcome()
        await<LinkState.Online>()
        first.socket.close()
        assertNull(askPassword(OTHER_SALT).line())
        await<LinkState.NeedsPassword>()
    }

    @Test
    fun `aprovacao perdida em uma reconexao sai da tela de controle`() {
        connectAndDrop()
        val client = login()
        client.send("""{"t":"pending"}""")
        await<LinkState.Pending>()
        client.socket.close()
        assertTrue(await<LinkState.Failed>().error.contains("Permitir"))
        assertNoConnection()
    }

    @Test
    fun `recusado no computador nao tenta de novo`() {
        connectAndDrop()
        login().apply {
            send("""{"t":"pending"}""")
            send("""{"t":"denied","reason":"refused"}""")
        }
        val failed = await<LinkState.Failed>()
        assertEquals("O acesso foi recusado no computador.", failed.error)
        assertTrue(failed.answered)
        assertNoConnection()
    }

    @Test
    fun `de castigo antes mesmo de pedir a senha`() {
        onMain { connect(pc) }
        hello().send("""{"t":"denied","reason":"wait"}""")
        assertTrue(await<LinkState.Failed>().error.contains("1 minuto"))
        assertEquals(setOf(SALT), keys.saved.keys.toSet())
        assertNoConnection()
    }

    @Test
    fun `erro na entrada mostra a mensagem do servidor`() {
        connectAndDrop()
        hello().send("""{"t":"error","m":"Atualize o app Controle PC neste celular."}""")
        assertEquals("Atualize o app Controle PC neste celular.", await<LinkState.Failed>().error)
        assertNoConnection()
    }

    @Test
    fun `servidor da versao 1 precisa ser atualizado`() {
        onMain { connect(pc) }
        hello().send("""{"t":"welcome","v":1,"name":"PC-SALA","controls":[]}""")
        assertEquals("Atualize o Controle PC no computador.", await<LinkState.Failed>().error)
        assertTrue(remembered.isEmpty())
    }

    @Test
    fun `pedido de senha estranho e recusado`() {
        for (iterations in listOf(0, -1, 9_999, 1_000_001, 4_294_967_297)) {
            onMain { connect(pc) }
            assertNull("$iterations", askPassword(iterations = iterations).line())
            assertTrue(await<LinkState.Failed>().answered)
        }
        onMain { connect(pc, PASSWORD) }
        assertNull(askPassword(salt = "não é base64").line())
        assertTrue(await<LinkState.Failed>().answered)
    }

    @Test
    fun `senha ainda nao conferida nao vira chave guardada`() {
        keys.saved.clear()
        onMain { connect(pc, PASSWORD) }
        login().send("""{"t":"denied","reason":"wait"}""")
        assertTrue(await<LinkState.Failed>().answered)
        assertTrue(keys.saved.isEmpty())
    }

    @Test
    fun `cancelar enquanto espera a aprovacao fecha a conexao`() {
        onMain { connect(pc) }
        val client = login()
        client.send("""{"t":"pending"}""")
        await<LinkState.Pending>()
        onMain { disconnect() }
        assertNull(client.line())
        assertStaysIdle()
    }

    @Test
    fun `cancelar no meio da conexao fecha o socket`() {
        onMain { connect(pc) }
        val client = Client(server.accept())
        client.line()
        onMain { disconnect() }
        assertEquals(LinkState.Idle, link.state.value)
        assertNull(client.line()) // o app fechou
        assertStaysIdle()
    }

    @Test
    fun `desconectar nao vira reconexao`() {
        onMain { connect(pc) }
        val client = welcome()
        await<LinkState.Online>()
        onMain { disconnect() }
        assertNull(client.line())
        assertStaysIdle()
        assertNoConnection()
    }

    /** Fechar o socket gera um erro de leitura, que não pode ser confundido com uma queda. */
    private fun assertStaysIdle() = repeat(20) {
        Thread.sleep(10)
        assertEquals(LinkState.Idle, link.state.value)
    }

    @Test
    fun `trocar de PC derruba a conexao anterior`() {
        onMain { connect(pc) }
        val first = welcome("PC-A")
        await<LinkState.Online>()
        onMain { connect(pc) }
        assertNull(first.line())
        welcome("PC-B")
        runBlocking { withTimeout(5_000) { link.state.first { (it as? LinkState.Online)?.pc?.name == "PC-B" } } }
    }

    @Test
    fun `em segundo plano desconecta e na volta reconecta`() {
        onMain { connect(pc) }
        val first = welcome()
        await<LinkState.Online>()
        onMain {
            onBackground()
            suspendInBackground()
        }
        await<LinkState.Retrying>()
        assertNull(first.line())
        assertNoConnection()
        onMain { onForeground() }
        welcome()
        await<LinkState.Online>()
    }

    @Test
    fun `queda em segundo plano so reconecta na volta`() {
        onMain { connect(pc) }
        val first = welcome()
        await<LinkState.Online>()
        onMain { onBackground() }
        first.socket.close()
        await<LinkState.Retrying>()
        assertNoConnection()
        onMain { onForeground() }
        welcome()
        await<LinkState.Online>()
    }

    private fun assertNoConnection() {
        server.soTimeout = 1_000
        try {
            server.accept()
            throw AssertionError("reconectou sozinho")
        } catch (_: SocketTimeoutException) {
            server.soTimeout = 5_000
        }
    }

    private companion object {
        const val ID = "3f2b8c1e-0d4a-4b7e-9a55-1c2d3e4f5a6b"
        const val PASSWORD = "k7m2xq9p"
        const val SALT = "AAECAwQFBgcICQoLDA0ODw=="
        const val OTHER_SALT = "Dw4NDAsKCQgHBgUEAwIBAA=="
        const val NONCE = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8="
        const val ITERATIONS = 10_000
    }
}
