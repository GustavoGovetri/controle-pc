package com.controlepc.app

import java.net.URLDecoder

const val DEFAULT_PORT = 9600
private const val SCHEME = "controlepc://"

enum class Os { Windows, Linux }

/** [os] só é conhecido depois do `welcome`, e não é guardado: o mesmo PC pode ligar com outro sistema. */
data class Pc(val name: String, val host: String, val port: Int = DEFAULT_PORT, val os: Os = Os.Windows) {
    val address: String get() = if (port == DEFAULT_PORT) host else "$host:$port"

    /** O endereço só vale com o Tailscale ligado, e aí funciona de qualquer lugar. 100.64.0.0/10 é a faixa dele. */
    val viaTailscale: Boolean
        get() {
            if (host.endsWith(".ts.net", ignoreCase = true)) return true
            val numbers = host.split('.').map { it.toIntOrNull() }
            return numbers.size == 4 && numbers[0] == 100 && numbers[1] in 64..127
        }

    fun sameAddress(other: Pc) = host == other.host && port == other.port

    /** O mesmo PC pode ficar guardado duas vezes: pela rede de casa e pelo Tailscale. */
    private fun sameEntry(other: Pc) = name == other.name && viaTailscale == other.viaTailscale

    /** Põe este PC no começo da lista de usados, no lugar do que havia dele. */
    fun rememberedIn(pcs: List<Pc>) = listOf(this) + pcs.filterNot { it.sameAddress(this) || sameEntry(it) }

    /** A entrada deste PC que ficou com um IP antigo; nulo se não há. */
    fun outdatedIn(pcs: List<Pc>) = pcs.find { sameEntry(it) && !it.sameAddress(this) }

    /** O PC trocou de IP: atualiza o endereço sem mudar a ordem. */
    fun updatedIn(pcs: List<Pc>) = pcs.map { if (sameEntry(it)) this else it }
}

/** Aceita `192.168.0.10`, `PC-SALA` ou `pc.local`, com `:porta` opcional. */
fun parseAddress(text: String): Pc? {
    val host = text.trim().substringBefore(':')
    val port = text.trim().substringAfter(':', "$DEFAULT_PORT").toIntOrNull() ?: return null
    if (port !in 1..65535) return null

    val parts = host.split('.')
    if (parts.all { part -> part.isNotEmpty() && part.all { it in '0'..'9' } }) {
        val numbers = parts.map { it.toIntOrNull() ?: return null }
        if (numbers.size != 4 || numbers.any { it > 255 }) return null
        val ip = numbers.joinToString(".")
        return Pc(ip, ip, port)
    }
    return if (HOST_NAME.matches(host)) Pc(host, host, port) else null
}

private val HOST_NAME = Regex("[A-Za-z0-9]([A-Za-z0-9_-]*[A-Za-z0-9])?(\\.[A-Za-z0-9]([A-Za-z0-9_-]*[A-Za-z0-9])?)*")

/** O que veio no QR code. Não é data class para a senha não sair em um toString. */
class Pairing(val pc: Pc, val password: String?)

/** Lê o conteúdo do QR code: `controlepc://192.168.0.10:9600?name=PC-SALA&senha=k7m2xq9p`. */
fun parsePairingLink(text: String): Pairing? {
    val link = text.trim()
    if (!link.startsWith(SCHEME, ignoreCase = true)) return null
    val rest = link.drop(SCHEME.length)
    val pc = parseAddress(rest.substringBefore('?').trimEnd('/')) ?: return null
    val query = rest.substringAfter('?', "").substringBefore('#').split('&')
    fun parameter(name: String) = query.firstOrNull { it.startsWith("$name=") }?.removePrefix("$name=")
        ?.let { runCatching { URLDecoder.decode(it, "UTF-8") }.getOrDefault(it) }
        ?.ifBlank { null }
    return Pairing(parameter("name")?.let { pc.copy(name = it) } ?: pc, parameter("senha"))
}
