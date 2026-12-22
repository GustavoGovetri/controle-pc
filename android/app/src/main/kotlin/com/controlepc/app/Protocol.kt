package com.controlepc.app

import org.json.JSONArray
import org.json.JSONException
import org.json.JSONObject
import java.util.Base64

// Mensagens do PROTOCOLO.md: uma linha JSON por mensagem.

data class ControlButton(
    val id: String,
    val text: String?,
    val icon: String?,
    val weight: Float,
    /** 0xFFRRGGBB, ou nulo para a cor padrão. */
    val color: Int?,
    val repeat: Boolean,
    val confirm: Boolean,
)

/** Um botão nulo é um espaço vazio na linha. */
data class Control(
    val id: String,
    val name: String,
    val icon: String?,
    val rows: List<List<ControlButton?>>,
)

sealed interface ServerMessage {
    /** O pedido da senha. [salt] e [nonce] em base64, como vieram. */
    data class Auth(val salt: String, val iterations: Long, val nonce: String) : ServerMessage {
        /** Iterações demais prenderiam o celular em uma conta sem fim. */
        val valid: Boolean
            get() = iterations in MIN_ITERATIONS..MAX_ITERATIONS && listOf(salt, nonce).all {
                runCatching { Base64.getDecoder().decode(it) }.getOrNull()?.isNotEmpty() == true
            }
    }
    data object Pending : ServerMessage
    data class Denied(val reason: String) : ServerMessage
    data class Welcome(val name: String, val os: Os, val controls: List<Control>) : ServerMessage
    data class Controls(val controls: List<Control>) : ServerMessage
    data class Error(val message: String) : ServerMessage
}

object ClientMessage {
    const val PING = """{"t":"ping"}"""

    fun hello(name: String, id: String) = """{"t":"hello","v":2,"name":${quote(name)},"id":${quote(id)}}"""
    fun auth(proof: String) = """{"t":"auth","proof":${quote(proof)}}"""
    fun motion(type: String, x: Int, y: Int) = """{"t":"$type","x":$x,"y":$y}"""
    fun click(button: String) = """{"t":"click","b":"$button","n":1}"""
    fun down(button: String) = """{"t":"down","b":"$button"}"""
    fun up(button: String) = """{"t":"up","b":"$button"}"""
    fun key(keys: List<String>) = """{"t":"key","k":[${keys.joinToString(",", transform = ::quote)}]}"""
    fun run(control: String, button: String) = """{"t":"run","c":${quote(control)},"b":${quote(button)}}"""

    /** Textos longos (colar) viram várias mensagens, para nenhuma linha passar de 64 KB. */
    fun text(text: String): List<String> = buildList {
        var start = 0
        while (start < text.length) {
            var end = minOf(start + MAX_TEXT, text.length)
            if (end < text.length && text[end - 1].isHighSurrogate()) end--
            add("""{"t":"text","s":${quote(text.substring(start, end))}}""")
            start = end
        }
    }

    private const val MAX_TEXT = 4000

    private fun quote(text: String) = JSONObject.quote(text)
}

/** Devolve nulo para `pong`, tipos desconhecidos e linhas que não são JSON. */
fun parseServerMessage(line: String): ServerMessage? {
    val json = try {
        JSONObject(line)
    } catch (_: JSONException) {
        return null
    }
    return when (json.optString("t")) {
        "auth" -> ServerMessage.Auth(json.optString("salt"), json.optLong("iterations"), json.optString("nonce"))
        "pending" -> ServerMessage.Pending
        "denied" -> ServerMessage.Denied(json.optString("reason"))
        "welcome" -> ServerMessage.Welcome(
            name = json.optString("name"),
            os = if (json.optString("os") == "linux") Os.Linux else Os.Windows,
            controls = parseControls(json.optJSONArray("controls")),
        )
        "controls" -> ServerMessage.Controls(parseControls(json.optJSONArray("controls")))
        "error" -> ServerMessage.Error(json.optString("m"))
        else -> null
    }
}

private fun parseControls(array: JSONArray?): List<Control> = array.items().mapNotNull { item ->
    val json = item as? JSONObject ?: return@mapNotNull null
    val id = json.text("id") ?: return@mapNotNull null
    Control(
        id = id,
        name = json.text("name") ?: id,
        icon = json.text("icon"),
        rows = json.optJSONArray("rows").items().map { row ->
            (row as? JSONArray).items().map { parseButton(it as? JSONObject) }
        },
    )
}

private fun parseButton(json: JSONObject?): ControlButton? {
    val id = json?.text("id") ?: return null
    return ControlButton(
        id = id,
        text = json.text("text"),
        icon = json.text("icon"),
        weight = json.optDouble("w", 1.0).toFloat().takeIf { it > 0f && it.isFinite() } ?: 1f,
        color = json.text("color")?.let(::parseColor),
        repeat = json.optBoolean("repeat"),
        confirm = json.optBoolean("confirm"),
    )
}

private fun parseColor(text: String): Int? =
    if (Regex("#[0-9a-fA-F]{6}").matches(text)) text.drop(1).toInt(16) or (0xFF shl 24) else null

private fun JSONArray?.items(): List<Any?> = if (this == null) emptyList() else List(length()) { opt(it) }

private fun JSONObject.text(key: String): String? =
    if (isNull(key)) null else optString(key).ifBlank { null }
