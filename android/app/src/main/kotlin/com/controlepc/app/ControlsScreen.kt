package com.controlepc.app

import androidx.activity.compose.BackHandler
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle

@Composable
fun ControlsScreen(model: AppViewModel, modifier: Modifier = Modifier) {
    val controls by model.link.controls.collectAsStateWithLifecycle()
    val open = controls.find { it.id == model.openControl?.id }
    LaunchedEffect(open) {
        val gone = model.openControl
        if (open == null && gone != null) {
            model.notify("O controle ${gone.name} não existe mais no PC.")
            model.openControl = null
        }
    }
    when {
        open != null -> OpenControl(model, open, modifier)
        controls.isEmpty() -> Box(modifier.fillMaxSize().padding(32.dp), contentAlignment = Alignment.Center) {
            Text(
                "Nenhum controle neste PC. Coloque arquivos .json na pasta de controles do servidor e eles aparecem aqui.",
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                textAlign = TextAlign.Center,
            )
        }
        else -> LazyVerticalGrid(
            GridCells.Adaptive(150.dp),
            modifier.fillMaxSize(),
            contentPadding = PaddingValues(12.dp),
            horizontalArrangement = Arrangement.spacedBy(10.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            items(controls, key = { it.id }) { control ->
                Tile({ model.openControl = control }, Modifier.height(96.dp)) { IconAndText(control.icon, control.name) }
            }
        }
    }
}

@Composable
private fun OpenControl(model: AppViewModel, control: Control, modifier: Modifier) {
    BackHandler { model.openControl = null }
    // Se o controle mudar no PC com a pergunta aberta, a pergunta some: o botão pode não ser mais o mesmo.
    var asking by remember(control) { mutableStateOf<ControlButton?>(null) }
    Column(modifier.fillMaxSize()) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            IconButton({ model.openControl = null }, Modifier.size(48.dp)) {
                Icon(Icons.AutoMirrored.Rounded.ArrowBack, "Voltar para a lista")
            }
            Text(control.name, style = MaterialTheme.typography.titleLarge, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
        BoxWithConstraints(Modifier.weight(1f)) {
            // Encostado embaixo quando sobra espaço, ao alcance do polegar.
            Column(
                Modifier
                    .verticalScroll(rememberScrollState())
                    .heightIn(min = maxHeight)
                    .padding(12.dp),
                verticalArrangement = Arrangement.spacedBy(8.dp, Alignment.Bottom),
            ) {
                control.rows.forEach { row ->
                    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        row.forEach { button ->
                            if (button == null) {
                                Spacer(Modifier.weight(1f))
                            } else {
                                key(button.id) {
                                    ButtonTile(button, Modifier.weight(button.weight)) { first ->
                                        if (first) model.tick()
                                        if (button.confirm) asking = button else model.runControl(control.id, button.id)
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }
    asking?.let { button ->
        val name = button.text ?: button.icon ?: button.id
        ConfirmDialog(
            question = "Executar “$name” no PC?",
            action = "Executar",
            onConfirm = { model.runControl(control.id, button.id) },
            onDismiss = { asking = null },
        )
    }
}

@Composable
private fun ButtonTile(button: ControlButton, modifier: Modifier, onPress: (first: Boolean) -> Unit) {
    val color = button.color?.let(::Color)
    Tile(
        onPress = onPress,
        modifier = modifier.height(76.dp),
        repeat = button.repeat && !button.confirm,
        color = color ?: MaterialTheme.colorScheme.surfaceContainerHigh,
        contentColor = color?.let(::readableOn) ?: MaterialTheme.colorScheme.onSurface,
    ) { IconAndText(button.icon, button.text) }
}

/** Ícone desconhecido: só o texto; sem texto, o nome do ícone. */
@Composable
private fun IconAndText(iconName: String?, text: String?) {
    val icon = protocolIcon(iconName)
    Column(Modifier.padding(4.dp), horizontalAlignment = Alignment.CenterHorizontally) {
        if (icon != null) Icon(icon, contentDescription = iconName.takeIf { text == null }, Modifier.size(28.dp))
        val label = text ?: iconName.takeIf { icon == null }
        if (label != null) {
            Text(
                label,
                style = MaterialTheme.typography.labelLarge,
                textAlign = TextAlign.Center,
                maxLines = if (icon == null) 3 else 2,
                overflow = TextOverflow.Ellipsis,
            )
        }
    }
}
