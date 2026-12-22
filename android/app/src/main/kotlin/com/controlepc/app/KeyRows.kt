package com.controlepc.app

import androidx.compose.foundation.background
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.IntrinsicSize
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.automirrored.rounded.ArrowForward
import androidx.compose.material.icons.rounded.ArrowDownward
import androidx.compose.material.icons.rounded.ArrowUpward
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.text.TextRange
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.input.OffsetMapping
import androidx.compose.ui.text.input.TextFieldValue
import androidx.compose.ui.text.input.TransformedText
import androidx.compose.ui.text.input.VisualTransformation
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.delay

private val Gap = Arrangement.spacedBy(6.dp)

/** As setas vão como ícone: os caracteres saem miúdos na fonte do Android. */
private val arrowIcons = mapOf(
    "left" to (Icons.AutoMirrored.Rounded.ArrowBack to "Seta para a esquerda"),
    "up" to (Icons.Rounded.ArrowUpward to "Seta para cima"),
    "down" to (Icons.Rounded.ArrowDownward to "Seta para baixo"),
    "right" to (Icons.AutoMirrored.Rounded.ArrowForward to "Seta para a direita"),
)

@Composable
private fun KeyTile(model: AppViewModel, action: KeyAction, modifier: Modifier = Modifier, showHint: Boolean = false) {
    // Os modificadores presos valem durante toda a repetição: Shift e depois segurar a seta seleciona o texto.
    var held by remember { mutableStateOf(emptyList<String>()) }
    var asking by remember { mutableStateOf(false) }
    Tile(
        onPress = { first ->
            if (first) {
                model.tick()
                if (action.confirm != null) asking = true else held = model.takeModifiers()
            }
            if (action.confirm == null) model.press(held + action.keys)
        },
        modifier = modifier,
        repeat = action.repeat,
    ) {
        val arrow = arrowIcons[action.keys.singleOrNull()]
        if (arrow != null) {
            Icon(arrow.first, arrow.second)
        } else {
            TileLabel(action.label, action.hint.takeIf { showHint })
        }
    }
    if (asking && action.confirm != null) {
        ConfirmDialog(
            question = action.confirm,
            action = "Enviar ${action.label}",
            onConfirm = { model.press(model.takeModifiers() + action.keys) },
            onDismiss = { asking = false },
        )
    }
}

/** Modificador preso. O "+" separa do botão Win comum, que abre o menu Iniciar. */
@Composable
private fun ModifierTile(model: AppViewModel, name: String, label: String, modifier: Modifier = Modifier) {
    val colors = MaterialTheme.colorScheme
    val state = model.modifiers[name]
    Tile(
        onPress = { model.toggleModifier(name) },
        modifier = modifier.semantics {
            stateDescription = when (state) {
                null -> "Solto"
                Sticky.Once -> "Vale para a próxima tecla"
                Sticky.Locked -> "Travado"
            }
        },
        color = when (state) {
            null -> colors.secondaryContainer
            Sticky.Once -> colors.primaryContainer
            Sticky.Locked -> colors.primary
        },
        contentColor = when (state) {
            null -> colors.onSecondaryContainer
            Sticky.Once -> colors.onPrimaryContainer
            Sticky.Locked -> colors.onPrimary
        },
    ) { TileLabel(if (state == Sticky.Locked) "$label ●" else "$label +") }
}

/** Teclas mais comuns, sempre à vista, e o botão que abre todas as outras. */
@Composable
fun QuickRow(model: AppViewModel, keys: Keys, onMore: () -> Unit) = Row(horizontalArrangement = Gap) {
    Row(Modifier.weight(1f).clip(TileShape).horizontalScroll(rememberScrollState()), horizontalArrangement = Gap) {
        keys.quick.forEach { KeyTile(model, it) }
    }
    Tile(
        onPress = { onMore() },
        modifier = Modifier.semantics { contentDescription = "Todas as teclas e atalhos" },
        color = MaterialTheme.colorScheme.primaryContainer,
        contentColor = MaterialTheme.colorScheme.onPrimaryContainer,
    ) { TileLabel("Mais") }
}

/** Acompanha o teclado do celular: modificadores, setas, navegação e F1 a F12. */
@Composable
fun TypingRow(model: AppViewModel, keys: Keys, extra: List<KeyAction>, modifier: Modifier) =
    Row(modifier.clip(TileShape).horizontalScroll(rememberScrollState()), horizontalArrangement = Gap) {
        keys.modifiers.forEach { (name, label) -> ModifierTile(model, name, label) }
        (extra + keys.typing).forEach { KeyTile(model, it) }
    }

@Composable
fun KeysPanel(model: AppViewModel, keys: Keys, onClose: () -> Unit, modifier: Modifier) = Column(
    modifier.clip(TileShape).background(MaterialTheme.colorScheme.surfaceContainerLow).padding(horizontal = 8.dp),
) {
    Row(verticalAlignment = Alignment.CenterVertically) {
        Text("Teclas e atalhos", Modifier.weight(1f).padding(start = 4.dp), style = MaterialTheme.typography.titleMedium)
        IconButton(onClose, Modifier.size(48.dp)) { Icon(Icons.Rounded.Close, "Fechar teclas e atalhos") }
    }
    Row(horizontalArrangement = Gap) {
        keys.modifiers.forEach { (name, label) -> ModifierTile(model, name, label, Modifier.weight(1f)) }
    }
    BoxWithConstraints(Modifier.weight(1f)) {
        val width = maxWidth.value
        LazyColumn(contentPadding = PaddingValues(vertical = 8.dp), verticalArrangement = Gap) {
            item {
                Text(
                    "Os botões com + valem para a próxima tecla. Toque duas vezes para travar.",
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
            }
            keys.panel.forEach { group ->
                item { SectionTitle(group.title) }
                group.blocks.forEach { block ->
                    val columns = ((width + 6) / (block.minWidth + 6)).toInt().coerceIn(1, block.keys.size)
                    items(block.keys.chunked(columns)) { row -> KeyGridRow(model, row, columns) }
                }
            }
        }
    }
}

@Composable
private fun KeyGridRow(model: AppViewModel, keys: List<KeyAction>, columns: Int) =
    Row(Modifier.fillMaxWidth().height(IntrinsicSize.Max), horizontalArrangement = Gap) {
        keys.forEach { KeyTile(model, it, Modifier.weight(1f).fillMaxHeight(), showHint = true) }
        repeat(columns - keys.size) { Spacer(Modifier.weight(1f)) }
    }

/**
 * Campo ligado ao teclado do celular. Mostra o que foi digitado, e [TypedText] traduz cada mudança em
 * Backspaces e texto para o PC.
 */
@Composable
fun TypingField(model: AppViewModel, onClose: () -> Unit, modifier: Modifier) {
    val typed = remember { TypedText() }
    fun fresh() = TextFieldValue(typed.raw, TextRange(typed.raw.length))
    var value by remember { mutableStateOf(fresh()) }

    val focus = remember { FocusRequester() }
    val keyboard = LocalSoftwareKeyboardController.current
    LaunchedEffect(Unit) {
        focus.requestFocus()
        keyboard?.show()
    }
    // Quem fecha o teclado pelo botão do Android também quer sair do modo de digitação.
    val visible = isKeyboardVisible()
    var opened by remember { mutableStateOf(false) }
    LaunchedEffect(visible) {
        if (visible) opened = true else if (opened) onClose()
    }

    LaunchedEffect(value) {
        delay(1500)
        if (typed.shouldReset(composing = value.composition != null)) {
            typed.reset()
            value = fresh()
        }
    }

    val colors = MaterialTheme.colorScheme
    BasicTextField(
        value = value,
        onValueChange = { new ->
            val becameShortcut = model.type(typed.change(new.text))
            if (becameShortcut || '\n' in typed.visible) typed.hide()
            value = if (typed.exhausted) {
                typed.reset()
                fresh()
            } else {
                // O cursor nunca entra na guarda, para nada ser digitado no meio dela.
                val from = typed.guard
                new.copy(selection = TextRange(new.selection.start.coerceAtLeast(from), new.selection.end.coerceAtLeast(from)))
            }
        },
        modifier = modifier.height(48.dp).focusRequester(focus).semantics { contentDescription = "Texto para o PC" },
        textStyle = MaterialTheme.typography.bodyLarge.copy(color = colors.onSurface),
        cursorBrush = SolidColor(colors.primary),
        keyboardOptions = KeyboardOptions(KeyboardCapitalization.None, autoCorrectEnabled = true),
        maxLines = 1,
        visualTransformation = HideGuard(typed.guard),
        decorationBox = { field ->
            Box(
                Modifier.clip(TileShape).background(colors.surfaceContainerHighest).padding(horizontal = 14.dp),
                contentAlignment = Alignment.CenterStart,
            ) {
                if (value.text.length <= typed.guard) {
                    Text("O que digitar vai para o PC", color = colors.onSurfaceVariant, maxLines = 1)
                }
                field()
            }
        },
    )
}

private data class HideGuard(val guard: Int) : VisualTransformation {
    override fun filter(text: AnnotatedString) = TransformedText(
        AnnotatedString(text.text.drop(guard)),
        object : OffsetMapping {
            override fun originalToTransformed(offset: Int) = (offset - guard).coerceAtLeast(0)
            override fun transformedToOriginal(offset: Int) = (offset + guard).coerceAtMost(text.length)
        },
    )
}
