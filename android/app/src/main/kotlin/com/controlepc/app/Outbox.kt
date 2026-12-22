package com.controlepc.app

/**
 * Fila de saída. Movimentos seguidos são somados em um só enquanto esperam: com a rede travada, o cursor dá um único
 * salto depois, em vez de repetir devagar tudo que ficou para trás. A ordem entre movimentos e cliques é mantida.
 */
class Outbox(private val motionIntervalNs: Long = 8_000_000) {
    sealed interface Next {
        data class Send(val line: String) : Next
        data class Wait(val nanos: Long) : Next
        data object Empty : Next
    }

    private class Motion(val type: String, var x: Int, var y: Int)

    private val queue = ArrayDeque<Any>() // String pronta ou Motion
    private var lastMotionAt: Long? = null

    @Synchronized
    fun put(line: String) {
        queue.addLast(line)
    }

    @Synchronized
    fun motion(type: String, x: Int, y: Int) {
        val last = queue.lastOrNull() as? Motion
        if (last?.type == type) {
            last.x += x
            last.y += y
        } else {
            queue.addLast(Motion(type, x, y))
        }
    }

    @Synchronized
    fun clear() = queue.clear()

    @Synchronized
    fun next(now: Long): Next {
        while (true) {
            val head = queue.firstOrNull() ?: return Next.Empty
            if (head is Motion) {
                val wait = lastMotionAt?.let { it + motionIntervalNs - now } ?: 0
                // Só espera se não houver nada atrás; um clique nunca fica preso por causa do limite de movimentos.
                if (wait > 0 && queue.size == 1) return Next.Wait(wait)
                queue.removeFirst()
                if (head.x == 0 && head.y == 0) continue
                lastMotionAt = now
                return Next.Send(ClientMessage.motion(head.type, head.x, head.y))
            }
            queue.removeFirst()
            return Next.Send(head as String)
        }
    }
}
