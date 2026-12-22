package com.controlepc.app

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.indication
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.PressInteraction
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.systemGestureExclusion
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Keyboard
import androidx.compose.material.icons.rounded.KeyboardHide
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.material3.ripple
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.onClick
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp

private enum class Panel { None, Typing, Keys }

@Composable
fun PadScreen(model: AppViewModel, keys: Keys, landscape: Boolean, modifier: Modifier = Modifier) {
    var panel by rememberSaveable { mutableStateOf(Panel.None) }
    val toggleTyping = { panel = if (panel == Panel.Typing) Panel.None else Panel.Typing }
    val openKeys = { panel = Panel.Keys }
    val close = { panel = Panel.None }
    val gap = Arrangement.spacedBy(8.dp)

    if (landscape) {
        Row(modifier.fillMaxSize().padding(start = 8.dp, end = 8.dp, bottom = 8.dp), horizontalArrangement = gap) {
            Column(Modifier.weight(1f), verticalArrangement = gap) {
                TouchSurface(model, Modifier.weight(1f).fillMaxWidth())
                when (panel) {
                    Panel.None -> QuickRow(model, keys, openKeys)
                    Panel.Typing -> Row(horizontalArrangement = gap) {
                        TypingField(model, close, Modifier.width(160.dp))
                        TypingRow(model, keys, keys.quick, Modifier.weight(1f))
                    }
                    Panel.Keys -> Unit
                }
            }
            if (panel == Panel.Keys) KeysPanel(model, keys, close, Modifier.weight(1.3f))
            Column(Modifier.width(72.dp), verticalArrangement = gap) {
                HoldTile(model, LEFT, "Esq.", "Botão esquerdo", Modifier.weight(1f).fillMaxWidth())
                if (panel != Panel.Typing) {
                    HoldTile(model, MIDDLE, "Meio", "Botão do meio", Modifier.height(48.dp).fillMaxWidth())
                }
                HoldTile(model, RIGHT, "Dir.", "Botão direito", Modifier.weight(1f).fillMaxWidth())
                if (panel != Panel.Typing) KeyboardTile(false, toggleTyping, Modifier.fillMaxWidth())
            }
        }
    } else {
        Column(modifier.fillMaxSize().padding(start = 12.dp, end = 12.dp, bottom = 8.dp), verticalArrangement = gap) {
            TouchSurface(model, Modifier.weight(1f).fillMaxWidth())
            Row(Modifier.height(if (panel == Panel.None) 64.dp else 48.dp), horizontalArrangement = gap) {
                HoldTile(model, LEFT, "Esquerdo", "Botão esquerdo", Modifier.weight(1f).fillMaxHeight())
                HoldTile(model, MIDDLE, "Meio", "Botão do meio", Modifier.width(56.dp).fillMaxHeight())
                HoldTile(model, RIGHT, "Direito", "Botão direito", Modifier.weight(1f).fillMaxHeight())
                KeyboardTile(panel == Panel.Typing, toggleTyping, Modifier.width(56.dp).fillMaxHeight())
            }
            when (panel) {
                Panel.None -> QuickRow(model, keys, openKeys)
                Panel.Typing -> {
                    TypingField(model, close, Modifier.fillMaxWidth())
                    TypingRow(model, keys, emptyList(), Modifier.fillMaxWidth())
                    QuickRow(model, keys, openKeys)
                }
                Panel.Keys -> KeysPanel(model, keys, close, Modifier.weight(2f))
            }
        }
    }
}

/** Só repassa os dedos para [PadGestures], que decide o que cada gesto significa. */
@Composable
private fun TouchSurface(model: AppViewModel, modifier: Modifier) {
    val density = LocalDensity.current.density
    var touched by rememberSaveable { mutableStateOf(false) }
    Box(
        modifier
            .clip(RoundedCornerShape(20.dp))
            .background(MaterialTheme.colorScheme.surfaceContainer)
            .border(1.dp, MaterialTheme.colorScheme.outlineVariant, RoundedCornerShape(20.dp))
            .systemGestureExclusion() // senão o gesto de voltar do Android rouba o começo do movimento na borda
            .semantics { contentDescription = "Touchpad" }
            .pointerInput(density) {
                awaitPointerEventScope {
                    try {
                        while (true) {
                            val changes = awaitPointerEvent().changes
                            // O Compose avisa um gesto interrompido com um "dedo saiu" já consumido.
                            if (changes.any { it.isConsumed }) {
                                model.pad.cancel()
                                continue
                            }
                            model.pad.onFingers(
                                changes.first().uptimeMillis,
                                changes.filter { it.pressed }
                                    .map { Finger(it.id.value, it.position.x / density, it.position.y / density) },
                            )
                            changes.forEach { it.consume() }
                            touched = true
                        }
                    } finally {
                        model.pad.cancel()
                    }
                }
            },
        contentAlignment = Alignment.Center,
    ) {
        if (!touched) {
            Text(
                "Arraste para mover, toque para clicar\n2 dedos: rolar ou botão direito",
                Modifier.padding(16.dp),
                style = MaterialTheme.typography.bodyMedium,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                textAlign = TextAlign.Center,
            )
        }
    }
}

/** Botão do mouse: fica pressionado no PC enquanto o dedo estiver nele. */
@Composable
private fun HoldTile(model: AppViewModel, button: String, label: String, description: String, modifier: Modifier) {
    val interaction = remember { MutableInteractionSource() }
    Box(
        modifier
            .clip(TileShape)
            .background(MaterialTheme.colorScheme.surfaceContainerHigh)
            .indication(interaction, ripple())
            .pointerInput(button) {
                awaitEachGesture {
                    val down = awaitFirstDown()
                    down.consume()
                    val press = PressInteraction.Press(down.position)
                    interaction.tryEmit(press)
                    model.holdButton(button)
                    try {
                        awaitRelease(down.id)
                    } finally {
                        model.releaseButton(button)
                        interaction.tryEmit(PressInteraction.Release(press))
                    }
                }
            }
            .semantics(mergeDescendants = true) {
                role = Role.Button
                contentDescription = description
                onClick { model.click(button); true }
            },
        contentAlignment = Alignment.Center,
    ) {
        Text(label, style = MaterialTheme.typography.labelMedium, color = MaterialTheme.colorScheme.onSurfaceVariant)
    }
}

@Composable
private fun KeyboardTile(open: Boolean, onClick: () -> Unit, modifier: Modifier) = Tile(
    onPress = { onClick() },
    modifier = modifier,
    color = MaterialTheme.colorScheme.primaryContainer,
    contentColor = MaterialTheme.colorScheme.onPrimaryContainer,
) {
    Icon(
        if (open) Icons.Rounded.KeyboardHide else Icons.Rounded.Keyboard,
        if (open) "Fechar o teclado" else "Abrir o teclado do celular",
    )
}
