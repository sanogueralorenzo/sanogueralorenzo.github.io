package com.sanogueralorenzo.voice.overlay

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.displayCutout
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.ime
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.isImeVisible
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.automirrored.rounded.KeyboardArrowLeft
import androidx.compose.material.icons.automirrored.rounded.KeyboardArrowRight
import androidx.compose.material.icons.rounded.Add
import androidx.compose.material.icons.rounded.KeyboardArrowDown
import androidx.compose.material.icons.rounded.KeyboardArrowUp
import androidx.compose.material.icons.rounded.Remove
import androidx.compose.material3.ElevatedCard
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilledTonalIconButton
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TextField
import androidx.compose.material3.TopAppBar
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.platform.LocalWindowInfo
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.compose.currentStateAsState
import com.airbnb.mvrx.compose.collectAsStateWithLifecycle
import com.airbnb.mvrx.compose.mavericksViewModel
import com.sanogueralorenzo.voice.R

@Composable
@OptIn(ExperimentalLayoutApi::class, ExperimentalMaterial3Api::class)
fun OverlayPositionScreen(
    onBack: () -> Unit
) {
    val viewModel = mavericksViewModel<OverlayPositionViewModel, OverlayPositionState>()
    val state by viewModel.collectAsStateWithLifecycle()
    var message by rememberSaveable { mutableStateOf("") }
    val inputFocusRequester = remember { FocusRequester() }
    val keyboardController = LocalSoftwareKeyboardController.current
    val lifecycle by LocalLifecycleOwner.current.lifecycle.currentStateAsState()
    val density = LocalDensity.current
    val size = LocalWindowInfo.current.containerSize
    val imeHeight = WindowInsets.ime.getBottom(density)
    val cutoutRight = WindowInsets.displayCutout.getRight(density, LocalLayoutDirection.current)
    val layout = OverlayLayout(size.width, size.height, size.height - imeHeight, density.density, cutoutRight)
    val config = state.positions?.let(layout::config)
    val keyboardVisible = WindowInsets.isImeVisible
    val compact = layout.landscape && keyboardVisible
    fun update(change: (OverlayConfig) -> OverlayConfig) = viewModel.update(layout.landscape, change)

    if (lifecycle == Lifecycle.State.RESUMED) {
        DisposableEffect(viewModel) {
            viewModel.setPositioning(true)
            onDispose { viewModel.setPositioning(false) }
        }
        LaunchedEffect(Unit) {
            inputFocusRequester.requestFocus()
            keyboardController?.show()
        }
        if (config != null && keyboardVisible) {
            OverlayPositionPreview(config, layout) { position ->
                update { it.copy(position = position) }
            }
        }
    }

    val controls: @Composable () -> Unit = {
        if (config != null) {
            PositionControls(
                sizeDp = config.sizeDp,
                compact = compact,
                onResize = { delta -> update { layout.resize(it, delta) } },
                onNudge = { x, y -> update { layout.nudge(it, x, y) } }
            )
        }
    }

    Scaffold(
        topBar = {
            TopAppBar(
                title = { Text(stringResource(R.string.product_mic_position_title), maxLines = 1) },
                navigationIcon = {
                    IconButton(onClick = onBack) {
                        Icon(Icons.AutoMirrored.Rounded.ArrowBack, stringResource(R.string.main_back))
                    }
                },
                actions = {
                    if (compact) controls()
                    TextButton(onClick = {
                        keyboardController?.hide()
                        onBack()
                    }) { Text(stringResource(R.string.main_done)) }
                }
            )
        }
    ) { innerPadding ->
        Column(
            modifier = Modifier
                .fillMaxSize()
                .padding(innerPadding)
                .consumeWindowInsets(innerPadding)
                .imePadding()
                .padding(horizontal = 20.dp)
        ) {
            Column(
                modifier = Modifier
                    .weight(1f)
                    .verticalScroll(rememberScrollState())
                    .padding(top = 12.dp),
                verticalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                if (!compact) {
                    PositionInstructions()
                    if (keyboardVisible) controls()
                }

                if (!state.accessibilityServiceEnabled) {
                    Text(
                        text = stringResource(R.string.overlay_position_enable_accessibility_note),
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.error
                    )
                }
            }

            TextField(
                value = message,
                onValueChange = { value -> message = value },
                placeholder = {
                    Text(text = stringResource(R.string.overlay_position_message_placeholder))
                },
                modifier = Modifier
                    .fillMaxWidth()
                    .focusRequester(inputFocusRequester)
                    .padding(vertical = if (compact) 0.dp else 12.dp),
                singleLine = true
            )
        }
    }
}

@Composable
private fun PositionInstructions() {
    Column(
        modifier = Modifier.padding(horizontal = 4.dp, vertical = 2.dp),
        verticalArrangement = Arrangement.spacedBy(2.dp)
    ) {
        Text(
            text = stringResource(R.string.overlay_position_instructions_body),
            style = MaterialTheme.typography.titleMedium
        )
        Text(
            text = stringResource(R.string.overlay_position_mic_indicator_note),
            style = MaterialTheme.typography.bodyMedium,
            color = MaterialTheme.colorScheme.onSurfaceVariant
        )
    }
}

@Composable
private fun PositionControls(
    sizeDp: Int,
    compact: Boolean,
    onResize: (Int) -> Unit,
    onNudge: (Int, Int) -> Unit
) {
    val resize: @Composable () -> Unit = {
        ControlButton(Icons.Rounded.Remove, R.string.overlay_position_size_decrease) { onResize(-1) }
        ControlButton(Icons.Rounded.Add, R.string.overlay_position_size_increase) { onResize(1) }
    }
    val arrows: @Composable () -> Unit = {
        ControlButton(Icons.AutoMirrored.Rounded.KeyboardArrowLeft, R.string.overlay_position_nudge_left) { onNudge(-1, 0) }
        ControlButton(Icons.Rounded.KeyboardArrowUp, R.string.overlay_position_nudge_up) { onNudge(0, -1) }
        ControlButton(Icons.Rounded.KeyboardArrowDown, R.string.overlay_position_nudge_down) { onNudge(0, 1) }
        ControlButton(Icons.AutoMirrored.Rounded.KeyboardArrowRight, R.string.overlay_position_nudge_right) { onNudge(1, 0) }
    }
    val size = stringResource(R.string.overlay_position_size_label, sizeDp)
    if (compact) {
        Row(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalAlignment = Alignment.CenterVertically) {
            Text(size, style = MaterialTheme.typography.bodyMedium)
            resize()
            arrows()
        }
    } else {
        ElevatedCard(Modifier.fillMaxWidth()) {
            Column(Modifier.padding(horizontal = 16.dp, vertical = 10.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                ControlRow(size, resize)
                HorizontalDivider()
                ControlRow(stringResource(R.string.overlay_position_nudge_label), arrows)
            }
        }
    }
}

@Composable
private fun ControlRow(label: String, controls: @Composable () -> Unit) {
    Row(
        Modifier.fillMaxWidth(),
        horizontalArrangement = Arrangement.spacedBy(6.dp),
        verticalAlignment = Alignment.CenterVertically
    ) {
        Text(label, Modifier.weight(1f), style = MaterialTheme.typography.bodyMedium)
        controls()
    }
}

@Composable
private fun ControlButton(icon: ImageVector, description: Int, onClick: () -> Unit) {
    FilledTonalIconButton(modifier = Modifier.size(40.dp), onClick = onClick) {
        Icon(icon, stringResource(description))
    }
}
