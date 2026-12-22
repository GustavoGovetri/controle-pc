package com.controlepc.app

import android.content.Context
import android.net.ConnectivityManager
import android.net.Network
import android.net.NetworkCapabilities
import android.net.NetworkRequest
import android.net.nsd.NsdManager
import android.net.nsd.NsdServiceInfo
import android.net.wifi.WifiManager
import android.os.Build
import android.os.Handler
import android.os.Looper
import androidx.annotation.RequiresApi
import kotlinx.coroutines.channels.awaitClose
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.callbackFlow
import kotlinx.coroutines.flow.conflate
import java.io.IOException
import java.net.Inet4Address
import java.net.InetAddress
import java.net.Socket

private const val SERVICE_TYPE = "_controlepc._tcp"

/** Escolhe a rede certa para falar com o PC e procura PCs por mDNS. */
class LocalNetwork(private val context: Context) {
    private val connectivity = context.getSystemService(ConnectivityManager::class.java)

    /** Com o Wi-Fi sem internet, o Android manda o tráfego comum pelos dados móveis; isto prende o socket ao Wi-Fi. */
    fun bind(socket: Socket, address: InetAddress) {
        try {
            networkFor(address)?.bindSocket(socket)
        } catch (_: IOException) {
            // Uma VPN pode proibir isso; segue pela rede padrão.
        }
    }

    /** A rede Wi-Fi ou cabeada em que o endereço está ligado diretamente, sem passar por um gateway. */
    @Suppress("DEPRECATION") // A alternativa por callback não responde na hora, e aqui a resposta é para já.
    private fun networkFor(address: InetAddress): Network? = connectivity.allNetworks.find { network ->
        val capabilities = connectivity.getNetworkCapabilities(network) ?: return@find false
        val local = capabilities.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) ||
            capabilities.hasTransport(NetworkCapabilities.TRANSPORT_ETHERNET)
        local && capabilities.hasCapability(NetworkCapabilities.NET_CAPABILITY_NOT_VPN) &&
            connectivity.getLinkProperties(network)?.routes.orEmpty().any { !it.isDefaultRoute && it.matches(address) }
    }

    /** [ip] em números, como os que [discover] devolve; um nome faria uma consulta DNS aqui. */
    fun isOnLocalNetwork(ip: String) = networkFor(InetAddress.getByName(ip)) != null

    /** Avisa quando o celular entra em uma rede Wi-Fi ou cabeada. */
    fun onAvailable(action: () -> Unit): AutoCloseable {
        val request = NetworkRequest.Builder()
            .addTransportType(NetworkCapabilities.TRANSPORT_WIFI)
            .addTransportType(NetworkCapabilities.TRANSPORT_ETHERNET)
            .build()
        val callback = object : ConnectivityManager.NetworkCallback() {
            override fun onAvailable(network: Network) = action()
        }
        connectivity.registerNetworkCallback(request, callback)
        return AutoCloseable { connectivity.unregisterNetworkCallback(callback) }
    }

    /** Procura enquanto alguém coleta o fluxo. Tudo roda na thread principal, então o mapa não precisa de trava. */
    fun discover(): Flow<List<Pc>> = callbackFlow {
        val nsd = context.getSystemService(NsdManager::class.java)
        val lock = context.getSystemService(WifiManager::class.java).createMulticastLock("controlepc")
        lock.setReferenceCounted(false)
        lock.acquire()

        val main = Handler(Looper.getMainLooper())
        val found = sortedMapOf<String, Pc>()
        val set = { name: String, pc: Pc? ->
            if (pc == null) found.remove(name) else found[name] = pc
            trySend(found.values.toList())
            Unit
        }

        val resolver: Resolver =
            if (Build.VERSION.SDK_INT >= 34) WatchResolver(nsd, set) else QueueResolver(nsd, main, set)
        val listener = object : NsdManager.DiscoveryListener {
            override fun onServiceFound(service: NsdServiceInfo) {
                main.post { resolver.found(service) }
            }

            override fun onServiceLost(service: NsdServiceInfo) {
                main.post {
                    resolver.lost(service)
                    set(service.serviceName, null)
                }
            }

            override fun onDiscoveryStarted(type: String) = Unit
            override fun onDiscoveryStopped(type: String) = Unit
            override fun onStopDiscoveryFailed(type: String, error: Int) = Unit
            override fun onStartDiscoveryFailed(type: String, error: Int) {
                close() // a lista fica vazia; QR code e IP continuam funcionando
            }
        }
        nsd.discoverServices(SERVICE_TYPE, NsdManager.PROTOCOL_DNS_SD, listener)

        awaitClose {
            try {
                nsd.stopServiceDiscovery(listener)
            } catch (_: IllegalArgumentException) {
                // a busca nem tinha começado
            }
            resolver.close()
            lock.release()
        }
    }.conflate()

    /** Prefere IPv4 na mesma rede do celular: um PC também anuncia endereços do WSL e de máquinas virtuais. */
    private fun toPc(service: NsdServiceInfo, addresses: List<InetAddress>): Pc? {
        val usable = addresses.filterNot { it.isLoopbackAddress }
        val best = usable.find { it is Inet4Address && networkFor(it) != null } ?: usable.find { it is Inet4Address }
        val host = best?.hostAddress
            ?: service.attributes["ip"]?.let { parseAddress(it.decodeToString())?.host } // antes do Android 14 pode vir só o IPv6
            ?: usable.firstOrNull()?.hostAddress
        return host?.let { Pc(service.serviceName, it, service.port) }
    }

    private interface Resolver {
        fun found(service: NsdServiceInfo)
        fun lost(service: NsdServiceInfo)
        fun close()
    }

    @RequiresApi(34)
    private inner class WatchResolver(val nsd: NsdManager, val set: (String, Pc?) -> Unit) : Resolver {
        private val watching = HashMap<String, NsdManager.ServiceInfoCallback>()

        override fun found(service: NsdServiceInfo) {
            val name = service.serviceName
            if (name in watching) return
            val callback = object : NsdManager.ServiceInfoCallback {
                override fun onServiceUpdated(info: NsdServiceInfo) {
                    if (name in watching) set(name, toPc(info, info.hostAddresses))
                }

                override fun onServiceLost() = set(name, null)
                override fun onServiceInfoCallbackUnregistered() = Unit
                override fun onServiceInfoCallbackRegistrationFailed(error: Int) {
                    watching.remove(name)
                }
            }
            watching[name] = callback
            nsd.registerServiceInfoCallback(service, context.mainExecutor, callback)
        }

        override fun lost(service: NsdServiceInfo) {
            watching.remove(service.serviceName)?.let(::unregister)
        }

        override fun close() {
            watching.values.forEach(::unregister)
            watching.clear()
        }

        private fun unregister(callback: NsdManager.ServiceInfoCallback) {
            try {
                nsd.unregisterServiceInfoCallback(callback)
            } catch (_: IllegalArgumentException) {
                // o registro tinha falhado
            }
        }
    }

    /** Antes do Android 14 só dá para resolver um serviço por vez. */
    private inner class QueueResolver(
        val nsd: NsdManager,
        val main: Handler,
        val set: (String, Pc?) -> Unit,
    ) : Resolver {
        private val queue = ArrayDeque<NsdServiceInfo>()
        private var busy = false
        private var closed = false

        override fun found(service: NsdServiceInfo) {
            queue.addLast(service)
            resolveNext()
        }

        override fun lost(service: NsdServiceInfo) {
            queue.removeAll { it.serviceName == service.serviceName }
        }

        override fun close() {
            closed = true
            queue.clear()
        }

        @Suppress("DEPRECATION")
        private fun resolveNext() {
            if (busy || closed) return
            val service = queue.removeFirstOrNull() ?: return
            busy = true
            nsd.resolveService(service, object : NsdManager.ResolveListener {
                override fun onServiceResolved(info: NsdServiceInfo) {
                    main.post { done { set(service.serviceName, toPc(info, listOfNotNull(info.host))) } }
                }

                override fun onResolveFailed(info: NsdServiceInfo, error: Int) {
                    // Outro app pode estar usando o resolvedor; tenta de novo em seguida.
                    main.postDelayed({ done { if (error == NsdManager.FAILURE_ALREADY_ACTIVE) queue.addLast(service) } }, 500)
                }
            })
        }

        private fun done(action: () -> Unit) {
            busy = false
            if (closed) return
            action()
            resolveNext()
        }
    }
}
