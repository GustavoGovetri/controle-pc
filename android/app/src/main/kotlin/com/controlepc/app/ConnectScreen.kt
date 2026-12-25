package com.controlepc.app

import android.app.Activity
import androidx.activity.compose.LocalActivity
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.Monitor
import androidx.compose.material.icons.rounded.QrCodeScanner
import androidx.compose.material.icons.rounded.Visibility
import androidx.compose.material.icons.rounded.VisibilityOff
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.text.input.VisualTransformation
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.google.android.gms.common.ConnectionResult
import com.google.android.gms.common.GoogleApiAvailability
import com.google.mlkit.vision.barcode.common.Barcode
import com.google.mlkit.vision.codescanner.GmsBarcodeScannerOptions
import com.google.mlkit.vision.codescanner.GmsBarcodeScanning

@Composable
fun ConnectScreen(model: AppViewModel, state: LinkState) {
    val known by model.store.pcs.collectAsStateWithLifecycle()
    val found by model.discovered.collectAsStateWithLifecycle()
    var typingIp by rememberSaveable { mutableStateOf(false) }
    val activity = LocalActivity.current

    Box(Modifier.fillMaxWidth(), contentAlignment = Alignment.TopCenter) {
        Column(Modifier.widthIn(max = 560.dp).fillMaxHeight().padding(horizontal = 16.dp)) {
            LazyColumn(
                Modifier.weight(1f),
                contentPadding = PaddingValues(vertical = 16.dp),
                verticalArrangement = Arrangement.spacedBy(8.dp),
            ) {
                item { Text("Conectar ao PC", style = MaterialTheme.typography.headlineMedium) }
                item { StatusCard(model, state) }

                val news = found.filter { pc -> known.none { it.sameAddress(pc) } }
                item { SectionTitle("Encontrados na rede") }
                if (news.isEmpty()) {
                    item {
                        Hint(
                            if (found.isEmpty()) "Procurando PCs com o Controle PC aberto…"
                            else "Nenhum PC novo. Os que já conhece estão abaixo.",
                        )
                    }
                }
                items(news, key = { "novo ${it.name}" }) { pc ->
                    PcRow(pc, nearby = true, onClick = { model.link.connect(pc) })
                }

                if (known.isNotEmpty()) item { SectionTitle("Usados antes") }
                items(known, key = { "usado ${it.host}:${it.port}" }) { pc ->
                    PcRow(
                        pc,
                        nearby = found.any { it.sameAddress(pc) },
                        onClick = { model.link.connect(pc) },
                        onRemove = { model.store.forget(pc) },
                    )
                }
            }
            Row(
                Modifier.fillMaxWidth().padding(vertical = 12.dp),
                horizontalArrangement = Arrangement.spacedBy(12.dp),
            ) {
                OutlinedButton({ typingIp = true }, Modifier.weight(1f).heightIn(min = 56.dp)) { Text("Digitar IP") }
                Button(
                    { activity?.let { scanQrCode(it, model::openPairingLink, model::notify) } },
                    Modifier.weight(1f).heightIn(min = 56.dp),
                ) {
                    Icon(Icons.Rounded.QrCodeScanner, null, Modifier.padding(end = 8.dp))
                    Text("Ler QR code")
                }
            }
        }
    }

    // Com a tela apagada o Android congela o app, e a pergunta some do computador antes de alguém clicar.
    KeepScreenOn(state is LinkState.Pending)

    if (typingIp) {
        IpDialog(
            onDismiss = { typingIp = false },
            onConnect = {
                typingIp = false
                model.link.connect(it)
            },
        )
    }
    if (state is LinkState.NeedsPassword) {
        PasswordDialog(state, model.link::disconnect) { model.link.connect(state.pc, it) }
    }
}

@Composable
private fun StatusCard(model: AppViewModel, state: LinkState) {
    val colors = MaterialTheme.colorScheme
    when (state) {
        is LinkState.Connecting -> WaitingCard("Conectando a ${state.pc.name}…", model.link::disconnect)
        is LinkState.Pending -> WaitingCard(
            "Agora clique em Permitir na tela do computador (${state.pc.name}).",
            model.link::disconnect,
        )
        is LinkState.Failed -> Column(
            Modifier.fillMaxWidth().clip(TileShape).background(colors.errorContainer).padding(16.dp),
        ) {
            Text(
                "Não conectou a ${state.pc.name}",
                style = MaterialTheme.typography.titleMedium,
                color = colors.onErrorContainer,
            )
            Text(state.error, Modifier.padding(top = 4.dp), color = colors.onErrorContainer)
            TextButton({ model.link.connect(state.pc) }, Modifier.align(Alignment.End)) { Text("Tentar de novo") }
        }
        else -> Hint("Abra o Controle PC no computador. O celular e o PC precisam estar na mesma rede ou no mesmo Tailscale.")
    }
}

@Composable
private fun WaitingCard(text: String, onCancel: () -> Unit) {
    val colors = MaterialTheme.colorScheme
    Row(
        Modifier.fillMaxWidth().clip(TileShape).background(colors.secondaryContainer).padding(16.dp),
        horizontalArrangement = Arrangement.spacedBy(16.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        CircularProgressIndicator(Modifier.size(24.dp), strokeWidth = 3.dp)
        Text(
            text,
            Modifier.weight(1f).semantics { liveRegion = LiveRegionMode.Polite },
            color = colors.onSecondaryContainer,
        )
        TextButton(onCancel) { Text("Cancelar") }
    }
}

@Composable
private fun PcRow(pc: Pc, nearby: Boolean, onClick: () -> Unit, onRemove: (() -> Unit)? = null) {
    val colors = MaterialTheme.colorScheme
    Row(
        Modifier
            .fillMaxWidth()
            .clip(TileShape)
            .background(colors.surfaceContainerHigh)
            .clickable(onClick = onClick)
            .heightIn(min = 64.dp)
            .padding(start = 16.dp, end = 4.dp),
        horizontalArrangement = Arrangement.spacedBy(16.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Icon(Icons.Rounded.Monitor, null, tint = if (nearby) colors.primary else colors.onSurfaceVariant)
        Column(Modifier.weight(1f).padding(vertical = 8.dp)) {
            Text(pc.name, style = MaterialTheme.typography.titleMedium, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Text(
                when {
                    nearby -> "${pc.address} · na rede agora"
                    pc.viaTailscale -> "${pc.address} · Tailscale"
                    else -> pc.address
                },
                style = MaterialTheme.typography.bodySmall,
                color = colors.onSurfaceVariant,
            )
        }
        if (onRemove != null) {
            IconButton(onRemove, Modifier.size(48.dp)) { Icon(Icons.Rounded.Close, "Remover ${pc.name} da lista") }
        }
    }
}

@Composable
private fun IpDialog(onDismiss: () -> Unit, onConnect: (Pc) -> Unit) {
    var text by rememberSaveable { mutableStateOf("") }
    var invalid by rememberSaveable { mutableStateOf(false) }
    val focus = remember { FocusRequester() }
    fun submit() {
        val pc = parseAddress(text)
        if (pc != null) onConnect(pc) else invalid = true
    }
    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text("IP do PC") },
        text = {
            LaunchedEffect(Unit) { focus.requestFocus() } // aqui dentro, onde o campo já existe
            OutlinedTextField(
                value = text,
                onValueChange = {
                    text = it
                    invalid = false
                },
                modifier = Modifier.fillMaxWidth().focusRequester(focus),
                placeholder = { Text("192.168.0.10") },
                supportingText = {
                    Text(
                        if (invalid) "Confira o endereço. Exemplos: 192.168.0.10 ou 192.168.0.10:9600"
                        else "Aparece na janela do servidor. A porta é opcional.",
                    )
                },
                isError = invalid,
                singleLine = true,
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Uri, imeAction = ImeAction.Go),
                keyboardActions = KeyboardActions(onGo = { submit() }),
            )
        },
        confirmButton = { TextButton(::submit) { Text("Conectar") } },
        dismissButton = { TextButton(onDismiss) { Text("Cancelar") } },
    )
}

@Composable
private fun PasswordDialog(state: LinkState.NeedsPassword, onDismiss: () -> Unit, onConnect: (String) -> Unit) {
    // Sem rememberSaveable: o Android guardaria a senha no estado salvo da tela.
    var text by remember { mutableStateOf("") }
    var visible by remember { mutableStateOf(false) }
    val focus = remember { FocusRequester() }
    val password = text.trim()
    val valid = password.length >= MIN_PASSWORD
    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text("Senha de ${state.pc.name}") },
        text = {
            LaunchedEffect(Unit) { focus.requestFocus() }
            Column(Modifier.verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                state.note?.let { Text(it, color = MaterialTheme.colorScheme.error) }
                Text("A senha aparece na janela do Controle PC, no computador.")
                OutlinedTextField(
                    value = text,
                    onValueChange = { text = it },
                    modifier = Modifier.fillMaxWidth().focusRequester(focus),
                    label = { Text("Senha") },
                    trailingIcon = {
                        IconButton({ visible = !visible }) {
                            Icon(
                                if (visible) Icons.Rounded.VisibilityOff else Icons.Rounded.Visibility,
                                if (visible) "Ocultar a senha" else "Mostrar a senha",
                            )
                        }
                    },
                    visualTransformation = if (visible) VisualTransformation.None else PasswordVisualTransformation(),
                    singleLine = true,
                    keyboardOptions = KeyboardOptions(
                        capitalization = KeyboardCapitalization.None,
                        autoCorrectEnabled = false,
                        keyboardType = KeyboardType.Password,
                        imeAction = ImeAction.Go,
                    ),
                    keyboardActions = KeyboardActions(onGo = { if (valid) onConnect(password) }),
                )
            }
        },
        confirmButton = { TextButton({ onConnect(password) }, enabled = valid) { Text("Conectar") } },
        dismissButton = { TextButton(onDismiss) { Text("Cancelar") } },
    )
}

@Composable
fun SectionTitle(text: String, modifier: Modifier = Modifier) = Text(
    text,
    modifier.padding(top = 12.dp),
    style = MaterialTheme.typography.titleSmall,
    color = MaterialTheme.colorScheme.primary,
)

@Composable
private fun Hint(text: String) = Text(text, color = MaterialTheme.colorScheme.onSurfaceVariant)

@Composable
fun StatusDot(color: Color) = Box(Modifier.size(10.dp).clip(CircleShape).background(color))

/** O leitor é uma tela do Google Play Services; por isso o app não precisa da permissão da câmera. */
private fun scanQrCode(activity: Activity, onResult: (String) -> Unit, onError: (String) -> Unit) {
    if (GoogleApiAvailability.getInstance().isGooglePlayServicesAvailable(activity) != ConnectionResult.SUCCESS) {
        onError("Este celular não tem o Google Play Services em dia, usado para ler o QR code. Use Digitar IP.")
        return
    }
    val options = GmsBarcodeScannerOptions.Builder().setBarcodeFormats(Barcode.FORMAT_QR_CODE).enableAutoZoom().build()
    GmsBarcodeScanning.getClient(activity, options).startScan()
        .addOnSuccessListener { onResult(it.rawValue.orEmpty()) }
        .addOnFailureListener {
            onError("O leitor de QR code não abriu. No primeiro uso ele é baixado da internet: tente de novo em um minuto.")
        }
}
